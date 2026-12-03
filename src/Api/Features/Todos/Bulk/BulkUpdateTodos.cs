using Api.Common.Http;

using Api.Domain.Collaboration;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.Bulk;

public static class BulkUpdateTodos
{
    public sealed class Patch
    {
        private string? _priority;
        private string? _status;
        private DateTimeOffset? _dueAt;
        private Guid? _categoryId;

        public string? Priority { get => _priority; set { _priority = value; PrioritySet = true; } }
        public string? Status { get => _status; set { _status = value; StatusSet = true; } }
        public DateTimeOffset? DueAt { get => _dueAt; set { _dueAt = value; DueAtSet = true; } }
        public Guid? CategoryId { get => _categoryId; set { _categoryId = value; CategoryIdSet = true; } }

        [System.Text.Json.Serialization.JsonIgnore] public bool PrioritySet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool StatusSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool DueAtSet { get; private set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool CategoryIdSet { get; private set; }
    }

    public sealed record Request(Guid[]? Ids, Patch? Patch);

    public sealed record Response(int Updated, int Skipped);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/bulk", async (
                Request request,
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                IActivityWriter activity,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid userId) return Results.Unauthorized();

                Guid[] ids = (request.Ids ?? []).Distinct().ToArray();
                if (ids.Length is < 1 or > 100)
                    return Results.Json(Error.Validation("validation_failed", "Ids must contain 1 to 100 distinct values.").ToProblemDetails(http), statusCode: 400);
                if (request.Patch is null)
                    return Results.Json(Error.Validation("validation_failed", "A patch is required.").ToProblemDetails(http), statusCode: 400);

                List<TodoItem> todos = await db.TodoItems.Where(todo => ids.Contains(todo.Id)).ToListAsync(cancellationToken);
                if (todos.Count != ids.Length)
                    return Results.NotFound();

                // Scope consistency: all personal or all in one workspace.
                bool anyPersonal = todos.Any(todo => todo.WorkspaceId is null);
                HashSet<Guid> workspaces = todos.Where(todo => todo.WorkspaceId is not null).Select(todo => todo.WorkspaceId!.Value).ToHashSet();
                if (anyPersonal && workspaces.Count > 0)
                    return Results.Json(Error.Validation("mixed_scope", "Ids span personal and workspace scopes.").ToProblemDetails(http), statusCode: 400);
                if (workspaces.Count > 1)
                    return Results.Json(Error.Validation("mixed_scope", "Ids span multiple workspaces.").ToProblemDetails(http), statusCode: 400);

                DateTimeOffset now = timeProvider.GetUtcNow();
                int updated = 0;
                int skipped = 0;

                foreach (TodoItem todo in todos)
                {
                    TodoAccessResult accessResult = await access.GetAsync(todo, userId, cancellationToken);
                    if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                    if (todo.ArchivedAt is not null)
                        return Results.Json(Error.Conflict("todo_archived", "One of the todos is archived.").ToProblemDetails(http), statusCode: 409);
                    if (accessResult.Edit != AccessDecision.Allowed)
                        return Results.Json(Error.Forbidden("permission_denied", "You cannot edit one of the todos.").ToProblemDetails(http), statusCode: 403);
                    if (todo.Status == TodoStatus.Completed)
                    {
                        skipped++;
                        continue;
                    }

                    bool changed = false;
                    if (request.Patch.PrioritySet)
                    {
                        if (!Enum.TryParse<TodoPriority>(request.Patch.Priority, true, out TodoPriority priority) || !Enum.IsDefined(priority))
                            return Results.Json(Error.Validation("invalid_priority", "Priority is invalid.").ToProblemDetails(http), statusCode: 400);
                        if (todo.Priority != priority) { todo.UpdatePriority(priority, now); changed = true; }
                    }
                    if (request.Patch.StatusSet)
                    {
                        if (!Enum.TryParse<TodoStatus>(request.Patch.Status, true, out TodoStatus status) || status == TodoStatus.Completed || !Enum.IsDefined(status))
                            return Results.Json(Error.Validation("invalid_status", "Status is invalid.").ToProblemDetails(http), statusCode: 400);
                        if (todo.Status != status) { todo.UpdateStatusForPatch(status, now); changed = true; }
                    }
                    if (request.Patch.DueAtSet && todo.DueAt != request.Patch.DueAt) { todo.UpdateDueAt(request.Patch.DueAt, now); changed = true; }
                    if (request.Patch.CategoryIdSet)
                    {
                        if (request.Patch.CategoryId is Guid categoryId)
                        {
                            if (todo.CategoryId != categoryId) { todo.AssignCategory(categoryId, now); changed = true; }
                        }
                        else if (todo.CategoryId is not null) { todo.ClearCategory(now); changed = true; }
                    }

                    if (changed)
                    {
                        updated++;
                        activity.Add(todo.Id, todo.WorkspaceId, userId, ActivityType.TodoUpdated);
                    }
                    else
                    {
                        skipped++;
                    }
                }

                if (updated > 0) await db.SaveChangesAsync(cancellationToken);
                return Results.Ok(new Response(updated, skipped));
            }).RequireAuthorization();
        }
    }
}
