using Api.Common.Http;

using Api.Domain.Planning;
using Api.Domain.Workspaces;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.Cycles;

public sealed record CycleResponse(
    Guid Id,
    Guid WorkspaceId,
    string Name,
    DateOnly StartsOn,
    DateOnly EndsOn,
    int TodoCount,
    int CompletedCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);

internal static class CycleSupport
{
    public static async Task<CycleResponse> ToResponseAsync(AppDbContext db, Cycle cycle, CancellationToken ct)
    {
        var counts = await db.TodoItems.AsNoTracking()
            .Where(todo => todo.CycleId == cycle.Id)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Total = group.Count(),
                Completed = group.Count(todo => todo.Status == Api.Domain.Todos.TodoStatus.Completed)
            })
            .FirstOrDefaultAsync(ct);

        return new CycleResponse(
            cycle.Id, cycle.WorkspaceId, cycle.Name, cycle.StartsOn, cycle.EndsOn,
            counts?.Total ?? 0, counts?.Completed ?? 0,
            cycle.CreatedAt, cycle.UpdatedAt, cycle.Version);
    }
}

public static class CreateCycle
{
    public sealed record Request(string Name, DateOnly StartsOn, DateOnly EndsOn);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/workspaces/{id:guid}/cycles", async (
                Guid id,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoCreate))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot create cycles.").ToProblemDetails(http), statusCode: 403);
                }

                ErrorOr<Cycle> created = Cycle.Create(id, request.Name, request.StartsOn, request.EndsOn, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.Cycles.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/workspaces/{id}/cycles/{created.Value.Id}", await CycleSupport.ToResponseAsync(db, created.Value, cancellationToken));
            }).RequireAuthorization();
        }
    }
}

public static class ListCycles
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/workspaces/{id:guid}/cycles", async (
                Guid id,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                Membership? membership = await access.GetMembershipAsync(id, userId, http.RequestAborted);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoView))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot view cycles.").ToProblemDetails(http), statusCode: 403);
                }

                Cycle[] cycles = await db.Cycles.AsNoTracking()
                    .Where(cycle => cycle.WorkspaceId == id)
                    .OrderByDescending(cycle => cycle.StartsOn)
                    .ToArrayAsync(http.RequestAborted);

                var items = new List<CycleResponse>(cycles.Length);
                foreach (Cycle cycle in cycles)
                {
                    items.Add(await CycleSupport.ToResponseAsync(db, cycle, http.RequestAborted));
                }

                return Results.Ok(items);
            }).RequireAuthorization();
        }
    }
}

public static class UpdateCycle
{
    public sealed record Request(string Name, DateOnly StartsOn, DateOnly EndsOn);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/workspaces/{id:guid}/cycles/{cycleId:guid}", async (
                Guid id,
                Guid cycleId,
                Request request,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoUpdate))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot update cycles.").ToProblemDetails(http), statusCode: 403);
                }

                Cycle? cycle = await db.Cycles.FirstOrDefaultAsync(
                    row => row.Id == cycleId && row.WorkspaceId == id, cancellationToken);
                if (cycle is null) return Results.NotFound();

                try
                {
                    cycle.Update(request.Name, request.StartsOn, request.EndsOn, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation(exception.Message, "The cycle update is invalid.").ToProblemDetails(http), statusCode: 400);
                }

                await db.SaveChangesAsync(cancellationToken);
                http.Response.Headers.ETag = $@"W/""{cycle.Version}""";
                return Results.Ok(await CycleSupport.ToResponseAsync(db, cycle, cancellationToken));
            }).RequireAuthorization();
        }
    }
}

public static class DeleteCycle
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/workspaces/{id:guid}/cycles/{cycleId:guid}", async (
                Guid id,
                Guid cycleId,
                AppDbContext db,
                IWorkspaceAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Membership? membership = await access.GetMembershipAsync(id, userId, cancellationToken);
                if (membership is null) return Results.NotFound();
                if (!access.Has(membership, WorkspacePermission.TodoDelete))
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot delete cycles.").ToProblemDetails(http), statusCode: 403);
                }

                Cycle? cycle = await db.Cycles.FirstOrDefaultAsync(
                    row => row.Id == cycleId && row.WorkspaceId == id, cancellationToken);
                if (cycle is null) return Results.NotFound();

                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
                db.Cycles.Remove(cycle);
                await db.TodoItems
                    .Where(todo => todo.CycleId == cycleId)
                    .ExecuteUpdateAsync(setter => setter.SetProperty(todo => todo.CycleId, (Guid?)null), cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
