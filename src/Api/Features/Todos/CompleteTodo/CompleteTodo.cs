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

namespace Api.Features.Todos.CompleteTodo;

public static class CompleteTodo
{
    public sealed record Response(Guid Id, TodoStatus Status, DateTimeOffset? CompletedAt, Guid? CompletedByUserId, DateTimeOffset UpdatedAt, uint Version);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/complete", async (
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

                ErrorOr<Response> result = await handler.Handle(id, http.RequestAborted);
                if (result.IsError)
                    return Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
                Response response = result.Value;
                http.Response.Headers.ETag = $@"W/""{response.Version}""";
                return Results.Ok(response);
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
        public async Task<ErrorOr<Response>> Handle(Guid id, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (todo is null)
                return Hidden();

            TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
            if (accessResult.View != AccessDecision.Allowed)
                return Hidden();
            if (accessResult.Membership?.WorkspaceStatus == WorkspaceStatus.Archived)
                return (Error.Conflict("workspace_archived", "The workspace is archived."));
            if (todo.ArchivedAt is not null)
                return (Error.Conflict("todo_archived", "The todo is archived."));
            if (accessResult.Edit != AccessDecision.Allowed)
                return (Error.Forbidden("permission_denied", "You cannot complete this todo."));

            try
            {
                bool changed = todo.Complete(userId, timeProvider.GetUtcNow());
                if (!changed)
                    return Ok(todo);

                activityWriter.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoCompleted);
                await reminderScheduler.SkipForTodoAsync(todo.Id, "completed", cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                return Ok(todo);
            }
            catch (DbUpdateConcurrencyException)
            {
                return (Error.Conflict("concurrency_conflict", "The todo has changed."));
            }
            catch (InvalidOperationException ex)
            {
                return (Error.Conflict("invalid_state_transition", ex.Message));
            }
        }

        private static ErrorOr<Response> Ok(TodoItem todo) =>
            (new Response(todo.Id, todo.Status, todo.CompletedAt, todo.CompletedByUserId, todo.UpdatedAt, todo.Version));

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested todo was not found."));
    }
}
