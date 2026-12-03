using Api.Common.Http;

using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Scheduling;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.RestoreTodo;

public static class RestoreTodo
{
    public sealed record Response(Guid Id, TodoStatus Status, DateTimeOffset? DeletedAt, DateTimeOffset UpdatedAt, uint Version);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/restore", async (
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

            TodoItem? todo = await db.TodoItems.IgnoreQueryFilters()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (todo is null)
                return Hidden();

            TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
            if (accessResult.Delete != AccessDecision.Allowed)
                return Hidden();
            if (todo.DeletedAt is null)
                return (Error.Conflict("restore_not_deleted", "The todo is not deleted."));

            try
            {
                todo.Restore(timeProvider.GetUtcNow());
                activityWriter.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoRestored);
                await reminderScheduler.ReinstateForTodoAsync(todo.Id, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                return (new Response(todo.Id, todo.Status, todo.DeletedAt, todo.UpdatedAt, todo.Version));
            }
            catch (DbUpdateConcurrencyException)
            {
                return (Error.Conflict("concurrency_conflict", "The todo has changed."));
            }
            catch (InvalidOperationException ex) when (ex.Message == "retention_expired")
            {
                return (Error.Custom(410, "retention_expired", "The todo retention period has expired."));
            }
        }

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested todo was not found."));
    }
}
