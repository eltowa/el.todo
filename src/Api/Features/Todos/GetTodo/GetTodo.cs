using Api.Common.Http;

using Api.Domain.Todos;
using Api.Infrastructure.Persistence;
using Api.Services;

using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.GetTodo;

public static class GetTodo
{
    public sealed record Response(
        Guid Id,
        string Title,
        string? Description,
        TodoPriority Priority,
        TodoStatus Status,
        DateTimeOffset? DueAt,
        Guid? WorkspaceId,
        Guid? CategoryId,
        Guid? ProjectId,
        Guid? MilestoneId,
        Guid? CycleId,
        int? Estimate,
        DateTimeOffset? ArchivedAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        uint Version);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/todos/{id:guid}", async (
                Guid id,
                Handler handler,
                HttpContext http) =>
            {
                ErrorOr<Response> result = await handler.Handle(id, http.RequestAborted);
                if (result.IsError)
                    return Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());

                Response response = result.Value;
                http.Response.Headers.ETag = $@"W/""{response.Version}""";
                return Results.Ok(response);
            }).RequireAuthorization();
        }
    }

    public sealed class Handler(AppDbContext db, ICurrentUser currentUser, ITodoAccess access)
    {
        public async Task<ErrorOr<Response>> Handle(Guid id, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));

            TodoItem? todo = await db.TodoItems.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (todo is null)
                return Hidden();

            TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
            if (accessResult.View != AccessDecision.Allowed)
                return Hidden();

            return (new Response(
                todo.Id, todo.Title, todo.Description, todo.Priority, todo.Status,
                todo.DueAt, todo.WorkspaceId, todo.CategoryId,
                todo.ProjectId, todo.MilestoneId, todo.CycleId, todo.Estimate,
                todo.ArchivedAt, todo.CreatedAt, todo.UpdatedAt, todo.Version));
        }

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested todo was not found."));
    }
}
