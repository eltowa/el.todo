using Api.Common.Http;

using Api.Domain.Planning;
using Api.Domain.Todos;
using Api.Features.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Planning.Relations;

public sealed record RelationResponse(
    Guid Id,
    Guid SourceTodoId,
    Guid TargetTodoId,
    string Type,
    string Direction,
    DateTimeOffset CreatedAt);

public static class AddTodoRelation
{
    public sealed record Request(Guid TargetTodoId, string Type);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/relations", async (
                Guid id,
                Request request,
                AppDbContext db,
                ITodoAccess todoAccess,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                if (!Enum.TryParse(request.Type, ignoreCase: true, out TodoRelationType relationType))
                {
                    return Results.Json(Error.Validation("relation_type_invalid", "Unknown relation type.").ToProblemDetails(http), statusCode: 400);
                }

                TodoItem? source = await db.TodoItems.FirstOrDefaultAsync(todo => todo.Id == id, cancellationToken);
                if (source is null) return Results.NotFound();
                TodoAccessResult sourceAccess = await todoAccess.GetAsync(source, userId, cancellationToken);
                if (sourceAccess.View == AccessDecision.Hidden) return Results.NotFound();
                if (sourceAccess.Edit != AccessDecision.Allowed)
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);
                }

                TodoItem? target = await db.TodoItems.FirstOrDefaultAsync(todo => todo.Id == request.TargetTodoId, cancellationToken);
                if (target is null) return Results.NotFound();
                TodoAccessResult targetAccess = await todoAccess.GetAsync(target, userId, cancellationToken);
                if (targetAccess.View == AccessDecision.Hidden) return Results.NotFound();

                if (source.WorkspaceId != target.WorkspaceId)
                {
                    return Results.Json(Error.Validation("relation_cross_workspace", "Todos must belong to the same workspace.").ToProblemDetails(http), statusCode: 400);
                }

                bool exists = await db.TodoRelations.AnyAsync(
                    relation => relation.SourceTodoId == id && relation.TargetTodoId == target.Id && relation.RelationType == relationType,
                    cancellationToken);
                if (exists)
                {
                    return Results.Json(Error.Conflict("relation_exists", "That relation already exists.").ToProblemDetails(http), statusCode: 409);
                }

                ErrorOr<TodoRelation> created = TodoRelation.Create(id, target.Id, relationType, userId, timeProvider.GetUtcNow());
                if (created.IsError)
                {
                    return Results.Json(created.Errors.ToProblemDetails(http), statusCode: created.FirstError.ToStatusCode());
                }

                db.TodoRelations.Add(created.Value);
                await db.SaveChangesAsync(cancellationToken);
                TodoRelation relation = created.Value;
                return Results.Created(
                    $"/api/v1/todos/{id}/relations/{relation.Id}",
                    new RelationResponse(relation.Id, relation.SourceTodoId, relation.TargetTodoId, relation.RelationType.ToString(), "outgoing", relation.CreatedAt));
            }).RequireAuthorization();
        }
    }
}

public static class ListTodoRelations
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/todos/{id:guid}/relations", async (
                Guid id,
                AppDbContext db,
                ITodoAccess todoAccess,
                ICurrentUser current,
                HttpContext http) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, http.RequestAborted);
                if (todo is null) return Results.NotFound();
                TodoAccessResult access = await todoAccess.GetAsync(todo, userId, http.RequestAborted);
                if (access.View == AccessDecision.Hidden) return Results.NotFound();

                RelationResponse[] items = await db.TodoRelations.AsNoTracking()
                    .Where(relation => relation.SourceTodoId == id || relation.TargetTodoId == id)
                    .OrderBy(relation => relation.CreatedAt)
                    .Select(relation => new RelationResponse(
                        relation.Id,
                        relation.SourceTodoId,
                        relation.TargetTodoId,
                        relation.RelationType.ToString(),
                        relation.SourceTodoId == id ? "outgoing" : "incoming",
                        relation.CreatedAt))
                    .ToArrayAsync(http.RequestAborted);

                return Results.Ok(items);
            }).RequireAuthorization();
        }
    }
}

public static class RemoveTodoRelation
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}/relations/{relationId:guid}", async (
                Guid id,
                Guid relationId,
                AppDbContext db,
                ITodoAccess todoAccess,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult access = await todoAccess.GetAsync(todo, userId, cancellationToken);
                if (access.View == AccessDecision.Hidden) return Results.NotFound();
                if (access.Edit != AccessDecision.Allowed)
                {
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);
                }

                TodoRelation? relation = await db.TodoRelations.FirstOrDefaultAsync(
                    row => row.Id == relationId && (row.SourceTodoId == id || row.TargetTodoId == id), cancellationToken);
                if (relation is null) return Results.NotFound();

                db.TodoRelations.Remove(relation);
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
