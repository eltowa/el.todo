using Api.Common.Http;

using Api.Domain.Organization;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Organization;

public static class TodoTags
{
    public sealed class AssignEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPut("/api/v1/todos/{id:guid}/tags/{tagId:guid}", async (
                Guid id,
                Guid tagId,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (todo.ArchivedAt is not null)
                    return Results.Json(Error.Conflict("todo_archived", "The todo is archived.").ToProblemDetails(http), statusCode: 409);
                if (accessResult.Edit != AccessDecision.Allowed)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

                Tag? tag = await db.Tags.AsNoTracking().FirstOrDefaultAsync(row => row.Id == tagId && row.DeletedAt == null, cancellationToken);
                if (tag is null) return Results.NotFound();

                bool scopeMatches = todo.WorkspaceId is Guid workspaceId
                    ? tag.Scope == OrganizationScope.Workspace && tag.WorkspaceId == workspaceId
                    : tag.Scope == OrganizationScope.Personal && tag.OwnerUserId == userId;
                if (!scopeMatches)
                    return Results.Json(Error.Conflict("tag_scope_mismatch", "The tag scope does not match the todo.").ToProblemDetails(http), statusCode: 409);

                bool exists = await db.TodoTags.AnyAsync(row => row.TodoId == id && row.TagId == tagId, cancellationToken);
                if (exists) return Results.NoContent();

                int count = await db.TodoTags.AsNoTracking().CountAsync(row => row.TodoId == id, cancellationToken);
                if (count >= 20)
                    return Results.Json(Error.Conflict("too_many_tags", "The todo already has the maximum number of tags.").ToProblemDetails(http), statusCode: 409);

                db.TodoTags.Add(TodoTag.Create(id, tagId, userId, timeProvider.GetUtcNow()));
                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }

    public sealed class RemoveEndpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}/tags/{tagId:guid}", async (
                Guid id,
                Guid tagId,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IAntiforgery antiforgery,
                HttpContext http,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await WorkspaceAntiforgeryBridge.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (accessResult.Edit != AccessDecision.Allowed)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot edit this todo.").ToProblemDetails(http), statusCode: 403);

                TodoTag? link = await db.TodoTags.FirstOrDefaultAsync(row => row.TodoId == id && row.TagId == tagId, cancellationToken);
                if (link is not null)
                {
                    db.TodoTags.Remove(link);
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}
