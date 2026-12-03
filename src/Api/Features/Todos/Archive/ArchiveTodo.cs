using Api.Common.Http;

using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Scheduling;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.Archive;

public sealed record ArchiveResponse(Guid Id, TodoStatus Status, DateTimeOffset? ArchivedAt, DateTimeOffset UpdatedAt, uint Version);

public static class ArchiveTodo
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/archive", async (
                Guid id,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IActivityWriter activity,
                IReminderScheduler reminders,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (accessResult.Membership?.WorkspaceStatus == WorkspaceStatus.Archived)
                    return Results.Json(Error.Conflict("workspace_archived", "The workspace is archived.").ToProblemDetails(http), statusCode: 409);
                if (todo.ArchivedAt is not null)
                    return Results.Ok(Respond(todo));
                if (accessResult.Edit != AccessDecision.Allowed)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot archive this todo.").ToProblemDetails(http), statusCode: 403);

                bool changed = todo.Archive(timeProvider.GetUtcNow());
                if (changed)
                {
                    activity.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoArchived);
                    await reminders.SkipForTodoAsync(todo.Id, "archived", cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.Ok(Respond(todo));
            }).RequireAuthorization();
        }
    }

    internal static ArchiveResponse Respond(TodoItem todo) =>
        new(todo.Id, todo.Status, todo.ArchivedAt, todo.UpdatedAt, todo.Version);
}

public static class UnarchiveTodo
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/unarchive", async (
                Guid id,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IActivityWriter activity,
                IReminderScheduler reminders,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (todo.ArchivedAt is null)
                    return Results.Ok(ArchiveTodo.Respond(todo));
                if (accessResult.Delete != AccessDecision.Allowed)
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot unarchive this todo.").ToProblemDetails(http), statusCode: 403);

                bool changed = todo.Unarchive(timeProvider.GetUtcNow());
                if (changed)
                {
                    activity.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoUnarchived);
                    await reminders.ReinstateForTodoAsync(todo.Id, cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                }

                return Results.Ok(ArchiveTodo.Respond(todo));
            }).RequireAuthorization();
        }
    }
}
