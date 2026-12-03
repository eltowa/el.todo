using System.Text.Json;

using Api.Common.Http;

using Api.Domain.Planning;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.SavedViews;

public sealed record SavedViewResponse(
    Guid Id,
    Guid? WorkspaceId,
    string Name,
    JsonElement Filter,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    uint Version);

internal static class SavedViewSupport
{
    public static SavedViewResponse ToResponse(SavedView view) => new(
        view.Id,
        view.WorkspaceId,
        view.Name,
        ParseFilter(view.Filter),
        view.CreatedAt,
        view.UpdatedAt,
        view.Version);

    private static JsonElement ParseFilter(string filter)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(filter);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return JsonDocument.Parse("{}").RootElement.Clone();
        }
    }
}

public static class ListSavedViews
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/saved-views", async (
                AppDbContext db,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                SavedView[] views = await db.SavedViews.AsNoTracking()
                    .Where(view => view.OwnerUserId == userId)
                    .OrderBy(view => view.Name)
                    .ToArrayAsync(http.RequestAborted);
                return Results.Ok(views.Select(SavedViewSupport.ToResponse).ToArray());
            }).RequireAuthorization();
        }
    }
}

public static class CreateSavedView
{
    public sealed record Request(string Name, JsonElement? Filter, Guid? WorkspaceId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/saved-views", async (
                Request request,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                string filter = request.Filter?.GetRawText() ?? "{}";
                ErrorOr<SavedView> created = SavedView.Create(userId, request.WorkspaceId, request.Name, filter, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.SavedViews.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/saved-views/{created.Value.Id}", SavedViewSupport.ToResponse(created.Value));
            }).RequireAuthorization();
        }
    }
}

public static class UpdateSavedView
{
    public sealed record Request(string Name, JsonElement? Filter, Guid? WorkspaceId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPatch("/api/v1/saved-views/{id:guid}", async (
                Guid id,
                Request request,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                SavedView? view = await db.SavedViews.FirstOrDefaultAsync(
                    row => row.Id == id && row.OwnerUserId == userId, cancellationToken);
                if (view is null) return Results.NotFound();

                string filter = request.Filter?.GetRawText() ?? view.Filter;
                try
                {
                    view.Update(request.Name, filter, request.WorkspaceId, timeProvider.GetUtcNow());
                }
                catch (InvalidOperationException exception)
                {
                    return Results.Json(Error.Validation(exception.Message, "The saved view update is invalid.").ToProblemDetails(http), statusCode: 400);
                }

                await db.SaveChangesAsync(cancellationToken);
                http.Response.Headers.ETag = $@"W/""{view.Version}""";
                return Results.Ok(SavedViewSupport.ToResponse(view));
            }).RequireAuthorization();
        }
    }
}

public static class DeleteSavedView
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/saved-views/{id:guid}", async (
                Guid id,
                AppDbContext db,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                SavedView? view = await db.SavedViews.FirstOrDefaultAsync(
                    row => row.Id == id && row.OwnerUserId == userId, cancellationToken);
                if (view is null) return Results.NotFound();

                db.SavedViews.Remove(view);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
