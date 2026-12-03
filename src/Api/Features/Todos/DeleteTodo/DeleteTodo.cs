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

namespace Api.Features.Todos.DeleteTodo;

public static class DeleteTodo
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}", async (
                Guid id,
                Handler handler,
                IAntiforgery antiforgery,
                HttpContext http) =>
            {
                try { await antiforgery.ValidateRequestAsync(http); }
                catch (AntiforgeryValidationException)
                {
                    var error = Error.Validation("antiforgery_invalid", "The antiforgery token is missing or invalid.");
                    return Results.Json(error.ToProblemDetails(http), statusCode: 400);
                }

                ErrorOr<bool> result = await handler.Handle(id, http.RequestAborted);
                if (result.IsError)
                    return Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }

    public sealed class Handler(
        AppDbContext db,
        ICurrentUser currentUser,
        ITodoAccess access,
        IActivityWriter activityWriter,
        IReminderScheduler reminderScheduler,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<bool>> Handle(Guid id, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoItem? todo = await db.TodoItems.IgnoreQueryFilters()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (todo is null)
                return Hidden();

            TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
            if (todo.DeletedAt is not null)
                return accessResult.Delete == AccessDecision.Allowed ? (true) : Hidden();
            if (accessResult.View != AccessDecision.Allowed)
                return Hidden();
            if (accessResult.Membership?.WorkspaceStatus == WorkspaceStatus.Archived)
                return (Error.Conflict("workspace_archived", "The workspace is archived."));
            if (accessResult.Delete != AccessDecision.Allowed)
                return (Error.Forbidden("permission_denied", "You cannot delete this todo."));

            try
            {
                bool changed = todo.SoftDelete(userId, timeProvider.GetUtcNow());
                if (changed)
                {
                    activityWriter.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoDeleted);
                    await reminderScheduler.SkipForTodoAsync(todo.Id, "deleted", cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                }
                return (true);
            }
            catch (DbUpdateConcurrencyException)
            {
                return (Error.Conflict("concurrency_conflict", "The todo has changed."));
            }
        }

        private static ErrorOr<bool> Hidden() =>
            (Error.NotFound("not_found", "The requested todo was not found."));
    }
}
