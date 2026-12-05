using Api.Common.Http;
using Api.Common.Paging;

using Api.Domain.Collaboration;
using Api.Domain.Notifications;
using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Collaboration;
using Api.Services.Notifications;
using Api.Services.Workspaces;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Collaboration.Assignments;

public sealed record AssigneeResponse(Guid UserId, DateTimeOffset AssignedAt);

public static class AssignTodo
{
    public sealed record Request(Guid UserId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapPost("/api/v1/todos/{id:guid}/assignees", async (
                Guid id,
                Request request,
                AppDbContext db,
                ITodoAccess access,
                IWorkspaceAccess workspaceAccess,
                ICurrentUser current,
                IActivityWriter activity,
                INotificationWriter notify,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, actorId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                if (todo.WorkspaceId is null)
                    return Results.Json(Error.Validation("personal_todo_not_assignable", "Personal todos cannot be assigned.").ToProblemDetails(http), statusCode: 400);
                Membership? membership = accessResult.Membership;
                if (membership is null || !workspaceAccess.Has(membership, WorkspacePermission.TodoAssign))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot assign todos.").ToProblemDetails(http), statusCode: 403);
                if (membership.WorkspaceStatus == WorkspaceStatus.Archived)
                    return Results.Json(Error.Conflict("workspace_archived", "The workspace is archived.").ToProblemDetails(http), statusCode: 409);
                if (todo.ArchivedAt is not null)
                    return Results.Json(Error.Conflict("todo_archived", "The todo is archived.").ToProblemDetails(http), statusCode: 409);

                bool assigneeIsMember = await db.WorkspaceMembers.AsNoTracking().AnyAsync(
                    member => member.WorkspaceId == todo.WorkspaceId && member.UserId == request.UserId && member.Status == WorkspaceMemberStatus.Active,
                    cancellationToken);
                if (!assigneeIsMember)
                    return Results.Json(Error.Conflict("assignee_not_member", "The assignee is not an active member.").ToProblemDetails(http), statusCode: 409);

                int activeAssignees = await db.TodoAssignees.AsNoTracking().CountAsync(
                    assignee => assignee.TodoId == id && assignee.UnassignedAt == null, cancellationToken);
                if (activeAssignees >= 10)
                    return Results.Json(Error.Conflict("too_many_assignees", "The todo already has the maximum number of assignees.").ToProblemDetails(http), statusCode: 409);

                bool already = await db.TodoAssignees.AsNoTracking().AnyAsync(
                    assignee => assignee.TodoId == id && assignee.AssigneeUserId == request.UserId && assignee.UnassignedAt == null,
                    cancellationToken);
                if (already)
                    return Results.Json(Error.Conflict("already_assigned", "The user is already assigned.").ToProblemDetails(http), statusCode: 409);

                DateTimeOffset now = timeProvider.GetUtcNow();
                db.TodoAssignees.Add(TodoAssignee.Create(id, todo.WorkspaceId.Value, request.UserId, actorId, now));
                activity.Add(id, todo.WorkspaceId, actorId, ActivityType.TodoAssigned, new { userId = request.UserId });
                if (request.UserId != actorId)
                {
                    await notify.NotifyAsync(new NotificationDraft(
                        request.UserId,
                        NotificationCategory.TaskAssigned,
                        "Assigned: {title}",
                        new Dictionary<string, string> { ["title"] = todo.Title },
                        $"/todos/{id}",
                        $"assign:{id}:{request.UserId}:{now.Ticks}"), cancellationToken);
                }

                await db.SaveChangesAsync(cancellationToken);
                return Results.Created($"/api/v1/todos/{id}/assignees/{request.UserId}", new AssigneeResponse(request.UserId, now));
            }).RequireAuthorization();
        }
    }
}

public static class RemoveAssignee
{
    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapDelete("/api/v1/todos/{id:guid}/assignees/{userId:guid}", async (
                Guid id,
                Guid userId,
                AppDbContext db,
                ITodoAccess access,
                IWorkspaceAccess workspaceAccess,
                ICurrentUser current,
                IActivityWriter activity,
                INotificationWriter notify,
                IAntiforgery antiforgery,
                HttpContext http,
                TimeProvider timeProvider,
                CancellationToken cancellationToken) =>
            {
                IResult? csrf = await Api.Features.Workspaces.WorkspaceAntiforgery.ValidateAsync(antiforgery, http);
                if (csrf is not null) return csrf;
                if (current.UserId is not Guid actorId) return Results.Unauthorized();

                TodoItem? todo = await db.TodoItems.FirstOrDefaultAsync(row => row.Id == id, cancellationToken);
                if (todo is null) return Results.NotFound();
                TodoAccessResult accessResult = await access.GetAsync(todo, actorId, cancellationToken);
                if (accessResult.View != AccessDecision.Allowed) return Results.NotFound();
                Membership? membership = accessResult.Membership;
                if (todo.WorkspaceId is null || membership is null || !workspaceAccess.Has(membership, WorkspacePermission.TodoAssign))
                    return Results.Json(Error.Forbidden("permission_denied", "You cannot unassign todos.").ToProblemDetails(http), statusCode: 403);

                TodoAssignee? assignee = await db.TodoAssignees.FirstOrDefaultAsync(
                    row => row.TodoId == id && row.AssigneeUserId == userId && row.UnassignedAt == null, cancellationToken);
                if (assignee is null) return Results.NoContent();

                DateTimeOffset now = timeProvider.GetUtcNow();
                assignee.Unassign(actorId, now);
                activity.Add(id, todo.WorkspaceId, actorId, ActivityType.TodoUnassigned, new { userId });
                if (userId != actorId)
                {
                    await notify.NotifyAsync(new NotificationDraft(
                        userId,
                        NotificationCategory.TaskUnassigned,
                        "Unassigned: {title}",
                        new Dictionary<string, string> { ["title"] = todo.Title },
                        $"/todos/{id}",
                        $"unassign:{id}:{userId}:{now.Ticks}"), cancellationToken);
                }

                await db.SaveChangesAsync(cancellationToken);
                return Results.NoContent();
            }).RequireAuthorization();
        }
    }
}

public static class GetAssignedTodos
{
    public sealed record Item(Guid Id, string Title, TodoStatus Status, TodoPriority Priority, DateTimeOffset? DueAt, Guid WorkspaceId);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/me/assigned-todos", async (
                AppDbContext db,
                ITodoAccess access,
                ICurrentUser current,
                HttpContext http,
                int page = 1,
                int pageSize = 25) =>
            {
                if (current.UserId is not Guid userId) return Results.Unauthorized();
                if (page < 1 || pageSize is < 1 or > 100)
                    return Results.Json(Error.Validation("validation_failed", "Invalid paging.").ToProblemDetails(http), statusCode: 400);

                IQueryable<TodoItem> visible = access.VisibleTo(db.TodoItems.AsNoTracking(), userId);
                IQueryable<Item> projected =
                    from todo in visible
                    where todo.WorkspaceId != null
                        && todo.ArchivedAt == null
                        && db.TodoAssignees.Any(assignee => assignee.TodoId == todo.Id && assignee.AssigneeUserId == userId && assignee.UnassignedAt == null)
                    orderby todo.DueAt == null, todo.DueAt, todo.Id
                    select new Item(todo.Id, todo.Title, todo.Status, todo.Priority, todo.DueAt, todo.WorkspaceId!.Value);

                int total = await projected.CountAsync(http.RequestAborted);
                List<Item> items = await projected.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(http.RequestAborted);
                int totalPages = (int)Math.Ceiling(total / (double)pageSize);
                return Results.Ok(new PagedResponse<Item>(items, page, pageSize, total, totalPages));
            }).RequireAuthorization();
        }
    }
}
