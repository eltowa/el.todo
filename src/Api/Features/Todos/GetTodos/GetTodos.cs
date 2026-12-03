using Api.Common.Http;

using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.EntityFrameworkCore;

namespace Api.Features.Todos.GetTodos;

public static class GetTodos
{
    public sealed record Request(
        string? Q,
        string? Search,
        string[]? Priority,
        string[]? Status,
        DateTimeOffset? DueFrom,
        DateTimeOffset? DueTo,
        DateTimeOffset? Due,
        string? Scope,
        Guid? WorkspaceId,
        string? State,
        bool? Overdue,
        Guid? CategoryId,
        Guid[]? TagId,
        string? TagMode,
        bool? AssignedToMe,
        int Page = 1,
        int PageSize = 25,
        string Sort = "createdAt",
        string Direction = "asc");

    public sealed record Item(
        Guid Id,
        string Title,
        TodoPriority Priority,
        TodoStatus Status,
        DateTimeOffset? DueAt,
        Guid? WorkspaceId,
        Guid? CategoryId,
        DateTimeOffset? ArchivedAt,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt);

    public sealed record Response(
        IReadOnlyList<Item> Items,
        int Page,
        int PageSize,
        int TotalCount,
        int TotalPages);

    public sealed class Endpoint : ApiModule
    {
        protected override void AddVersionedRoutes(IEndpointRouteBuilder app)
        {
            app.MapGet("/api/v1/todos", async (
                [AsParameters] Request request,
                Handler handler,
                HttpContext http) =>
            {
                ErrorOr<Response> result = await handler.Handle(request, http.RequestAborted);
                return !result.IsError
                    ? Results.Ok(result.Value)
                    : Results.Json(result.Errors.ToProblemDetails(http), statusCode: result.FirstError.ToStatusCode());
            }).RequireAuthorization();
        }
    }

    public sealed class Handler(
        AppDbContext db,
        ICurrentUser currentUser,
        ITodoAccess access,
        IWorkspaceAccess workspaceAccess,
        TimeProvider timeProvider)
    {
        public async Task<ErrorOr<Response>> Handle(Request request, CancellationToken cancellationToken)
        {
            if (currentUser.UserId is not Guid userId)
                return (Error.Unauthorized("unauthenticated", "Authentication is required."));
            if (request.Page < 1)
                return (Error.Validation("validation_failed", "Page must be at least 1."));
            if (request.PageSize is < 1 or > 100)
                return (Error.Validation("validation_failed", "Page size must be between 1 and 100."));

            string[] allowedSorts = ["dueAt", "createdAt", "updatedAt", "priority", "title", "status"];
            if (!allowedSorts.Contains(request.Sort, StringComparer.OrdinalIgnoreCase))
                return (Error.Validation("invalid_sort_field", "The sort field is not supported."));
            if (request.Direction is not ("asc" or "desc"))
                return (Error.Validation("validation_failed", "Direction must be asc or desc."));

            string scope = string.IsNullOrWhiteSpace(request.Scope) ? "all" : request.Scope.Trim().ToLowerInvariant();
            if (scope is not ("all" or "personal" or "workspace"))
                return (Error.Validation("validation_failed", "Scope must be all, personal or workspace."));

            string state = string.IsNullOrWhiteSpace(request.State) ? "active" : request.State.Trim().ToLowerInvariant();
            if (state is not ("active" or "archived" or "deleted"))
                return (Error.Validation("validation_failed", "State must be active, archived or deleted."));

            if (!TryParseEnums(request.Priority, "Priority", out TodoPriority[] priorities, out Error? priorityError))
                return priorityError!.Value;
            if (!TryParseEnums(request.Status, "Status", out TodoStatus[] statuses, out Error? statusError))
                return statusError!.Value;

            string tagMode = string.IsNullOrWhiteSpace(request.TagMode) ? "any" : request.TagMode.Trim().ToLowerInvariant();
            if (tagMode is not ("any" or "all"))
                return (Error.Validation("validation_failed", "Tag mode must be any or all."));

            DateTimeOffset now = timeProvider.GetUtcNow();
            IQueryable<TodoItem> query;

            if (state == "deleted")
            {
                DateTimeOffset cutoff = now.AddDays(-30);
                query = db.TodoItems.AsNoTracking().IgnoreQueryFilters().Where(todo =>
                    todo.DeletedAt != null
                    && todo.DeletedAt > cutoff
                    && ((todo.WorkspaceId == null && todo.OwnerUserId == userId)
                        || (todo.WorkspaceId != null && db.WorkspaceMembers.Any(member =>
                            member.WorkspaceId == todo.WorkspaceId
                            && member.UserId == userId
                            && member.Status == WorkspaceMemberStatus.Active
                            && (member.Role == WorkspaceRole.Owner || member.Role == WorkspaceRole.Admin)))));
            }
            else
            {
                query = access.VisibleTo(db.TodoItems.AsNoTracking(), userId);
                query = state == "archived"
                    ? query.Where(todo => todo.ArchivedAt != null)
                    : query.Where(todo => todo.ArchivedAt == null);
            }

            if (scope == "personal")
            {
                query = query.Where(todo => todo.WorkspaceId == null);
            }
            else if (scope == "workspace")
            {
                if (request.WorkspaceId is not Guid workspaceId)
                    return (Error.Validation("validation_failed", "workspaceId is required when scope is workspace."));
                Membership? membership = await workspaceAccess.GetMembershipAsync(workspaceId, userId, cancellationToken);
                if (membership is null || !workspaceAccess.Has(membership, WorkspacePermission.TodoView))
                    return Hidden();
                query = query.Where(todo => todo.WorkspaceId == workspaceId);
            }

            string? search = !string.IsNullOrWhiteSpace(request.Q) ? request.Q : request.Search;
            if (!string.IsNullOrWhiteSpace(search))
            {
                string q = search.Trim();
                if (q.Length > 100)
                    return (Error.Validation("validation_failed", "Search text cannot exceed 100 characters."));
                query = query.Where(todo =>
                    EF.Functions
                        .ToTsVector("simple", todo.Title + " " + (todo.Description ?? string.Empty))
                        .Matches(EF.Functions.WebSearchToTsQuery("simple", q)));
            }

            if (priorities.Length > 0)
                query = query.Where(todo => priorities.Contains(todo.Priority));
            if (statuses.Length > 0)
                query = query.Where(todo => statuses.Contains(todo.Status));
            if (request.DueFrom.HasValue)
                query = query.Where(todo => todo.DueAt >= request.DueFrom.Value);
            if (request.DueTo.HasValue)
                query = query.Where(todo => todo.DueAt <= request.DueTo.Value);
            if (request.Due.HasValue)
                query = query.Where(todo => todo.DueAt == request.Due.Value);
            if (request.Overdue == true)
                query = query.Where(todo => todo.Status != TodoStatus.Completed && todo.DueAt != null && todo.DueAt < now);
            if (request.CategoryId is Guid categoryId)
                query = query.Where(todo => todo.CategoryId == categoryId);
            if (request.AssignedToMe == true)
                query = query.Where(todo => db.TodoAssignees.Any(assignee =>
                    assignee.TodoId == todo.Id
                    && assignee.AssigneeUserId == userId
                    && assignee.UnassignedAt == null));

            Guid[] tagIds = request.TagId ?? [];
            if (tagIds.Length > 0 && tagMode == "all")
            {
                foreach (Guid tagId in tagIds)
                    query = query.Where(todo => db.TodoTags.Any(tag => tag.TodoId == todo.Id && tag.TagId == tagId));
            }
            else if (tagIds.Length > 0)
            {
                query = query.Where(todo => db.TodoTags.Any(tag => tag.TodoId == todo.Id && tagIds.Contains(tag.TagId)));
            }

            int totalCount = await query.CountAsync(cancellationToken);
            bool descending = request.Direction.Equals("desc", StringComparison.OrdinalIgnoreCase);
            IOrderedQueryable<TodoItem> ordered = request.Sort.ToLowerInvariant() switch
            {
                "dueat" => descending
                    ? query.OrderBy(todo => todo.DueAt == null).ThenByDescending(todo => todo.DueAt).ThenBy(todo => todo.Id)
                    : query.OrderBy(todo => todo.DueAt == null).ThenBy(todo => todo.DueAt).ThenBy(todo => todo.Id),
                "updatedat" => descending ? query.OrderByDescending(todo => todo.UpdatedAt).ThenBy(todo => todo.Id) : query.OrderBy(todo => todo.UpdatedAt).ThenBy(todo => todo.Id),
                "priority" => descending ? query.OrderByDescending(todo => todo.Priority).ThenBy(todo => todo.Id) : query.OrderBy(todo => todo.Priority).ThenBy(todo => todo.Id),
                "title" => descending ? query.OrderByDescending(todo => todo.Title).ThenBy(todo => todo.Id) : query.OrderBy(todo => todo.Title).ThenBy(todo => todo.Id),
                "status" => descending ? query.OrderByDescending(todo => todo.Status).ThenBy(todo => todo.Id) : query.OrderBy(todo => todo.Status).ThenBy(todo => todo.Id),
                _ => descending ? query.OrderByDescending(todo => todo.CreatedAt).ThenBy(todo => todo.Id) : query.OrderBy(todo => todo.CreatedAt).ThenBy(todo => todo.Id)
            };

            List<Item> items = await ordered
                .Skip((request.Page - 1) * request.PageSize)
                .Take(request.PageSize)
                .Select(todo => new Item(
                    todo.Id, todo.Title, todo.Priority, todo.Status, todo.DueAt,
                    todo.WorkspaceId, todo.CategoryId, todo.ArchivedAt, todo.CreatedAt, todo.UpdatedAt))
                .ToListAsync(cancellationToken);

            int totalPages = (int)Math.Ceiling(totalCount / (double)request.PageSize);
            return (new Response(items, request.Page, request.PageSize, totalCount, totalPages));
        }

        private static bool TryParseEnums<TEnum>(
            string[]? values,
            string label,
            out TEnum[] parsed,
            out Error? error)
            where TEnum : struct, Enum
        {
            parsed = [];
            error = null;
            if (values is null || values.Length == 0)
                return true;

            List<TEnum> result = [];
            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value)
                    || value.Any(char.IsDigit)
                    || !Enum.TryParse(value, true, out TEnum candidate)
                    || !Enum.IsDefined(candidate))
                {
                    error = Error.Validation("validation_failed", $"{label} is invalid.");
                    return false;
                }

                result.Add(candidate);
            }

            parsed = result.ToArray();
            return true;
        }

        private static ErrorOr<Response> Hidden() =>
            (Error.NotFound("not_found", "The requested workspace was not found."));
    }
}
