using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services;
using Api.Services.Workspaces;

using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Security;

public sealed class TodoAccess(AppDbContext db, IWorkspaceAccess workspaceAccess) : ITodoAccess
{
    public TodoAccessResult Evaluate(
        TodoItem todo,
        Membership? membership,
        bool isAssigned,
        Guid userId)
    {
        if (todo.DeletedAt is not null)
        {
            // Reads and edits are hidden for a soft-deleted todo, but a caller who could
            // delete it keeps delete/restore rights: delete stays idempotent and restore works.
            return new TodoAccessResult(
                AccessDecision.Hidden,
                AccessDecision.Hidden,
                DeletedDeleteDecision(todo, membership, userId),
                membership,
                isAssigned);
        }

        if (todo.WorkspaceId is null)
        {
            if (todo.OwnerUserId != userId)
            {
                return Hidden(membership, isAssigned);
            }

            // The caller is the personal owner, so an archived todo keeps delete/restore.
            return todo.ArchivedAt is null
                ? Allowed(membership, isAssigned)
                : new TodoAccessResult(
                    AccessDecision.Allowed,
                    AccessDecision.Denied,
                    AccessDecision.Allowed,
                    membership,
                    isAssigned);
        }

        if (membership is null
            || membership.WorkspaceId != todo.WorkspaceId
            || membership.UserId != userId
            || !membership.IsActive
            || membership.WorkspaceStatus == WorkspaceStatus.Deleted)
        {
            return Hidden(membership, isAssigned);
        }

        if (membership.Role == WorkspaceRole.Guest
            && membership.CustomRoleId is null
            && (membership.Grants is null || membership.Grants.Count == 0))
        {
            return isAssigned
                ? new TodoAccessResult(
                    AccessDecision.Allowed,
                    AccessDecision.Denied,
                    AccessDecision.Denied,
                    membership,
                    true)
                : Hidden(membership, false);
        }

        if (!HasEffective(membership, WorkspacePermission.TodoView))
        {
            return Hidden(membership, isAssigned);
        }

        if (membership.WorkspaceStatus == WorkspaceStatus.Archived)
        {
            // Archived workspace: reads stay available, every todo mutation is denied.
            return new TodoAccessResult(
                AccessDecision.Allowed,
                AccessDecision.Denied,
                AccessDecision.Denied,
                membership,
                isAssigned);
        }

        AccessDecision delete = DeleteDecision(todo, membership, userId);

        if (todo.ArchivedAt is not null)
        {
            // Archived todo is read-only, except delete/restore, which stay available
            // to callers who could delete the live todo.
            return new TodoAccessResult(
                AccessDecision.Allowed,
                AccessDecision.Denied,
                delete,
                membership,
                isAssigned);
        }

        AccessDecision edit = HasEffective(membership, WorkspacePermission.TodoUpdate)
            ? AccessDecision.Allowed
            : AccessDecision.Denied;

        return new TodoAccessResult(
            AccessDecision.Allowed,
            edit,
            delete,
            membership,
            isAssigned);
    }

    private static AccessDecision DeleteDecision(TodoItem todo, Membership membership, Guid userId) =>
        membership.Role is WorkspaceRole.Owner or WorkspaceRole.Admin
        || (membership.Role == WorkspaceRole.Member && todo.OwnerUserId == userId)
            ? AccessDecision.Allowed
            : AccessDecision.Denied;

    public async Task<TodoAccessResult> GetAsync(
        TodoItem todo,
        Guid userId,
        CancellationToken ct)
    {
        if (todo.WorkspaceId is null)
        {
            return Evaluate(todo, null, false, userId);
        }

        Membership? membership = await workspaceAccess.GetMembershipAsync(todo.WorkspaceId.Value, userId, ct);
        if (membership is null)
        {
            return Evaluate(todo, null, false, userId);
        }

        bool isAssigned = await db.TodoAssignees
            .AsNoTracking()
            .AnyAsync(
                assignee => assignee.TodoId == todo.Id
                    && assignee.AssigneeUserId == userId
                    && assignee.UnassignedAt == null,
                ct);

        return Evaluate(todo, membership, isAssigned, userId);
    }

    public IQueryable<TodoItem> VisibleTo(IQueryable<TodoItem> todos, Guid userId) =>
        todos.Where(todo =>
            (todo.WorkspaceId == null && todo.OwnerUserId == userId)
            || (todo.WorkspaceId != null
                && db.Workspaces.Any(workspace =>
                    workspace.Id == todo.WorkspaceId
                    && workspace.Status != WorkspaceStatus.Deleted)
                && db.WorkspaceMembers.Any(member =>
                    member.WorkspaceId == todo.WorkspaceId
                    && member.UserId == userId
                    && member.Status == WorkspaceMemberStatus.Active)
                && (db.WorkspaceMembers.Any(member =>
                        member.WorkspaceId == todo.WorkspaceId
                        && member.UserId == userId
                        && member.Status == WorkspaceMemberStatus.Active
                        && member.Role != WorkspaceRole.Guest)
                    || db.TodoAssignees.Any(assignee =>
                        assignee.TodoId == todo.Id
                        && assignee.AssigneeUserId == userId
                        && assignee.UnassignedAt == null))));

    private static AccessDecision DeletedDeleteDecision(
        TodoItem todo,
        Membership? membership,
        Guid userId)
    {
        if (todo.WorkspaceId is null)
        {
            return todo.OwnerUserId == userId ? AccessDecision.Allowed : AccessDecision.Hidden;
        }

        if (membership is null
            || membership.WorkspaceId != todo.WorkspaceId
            || membership.UserId != userId
            || !membership.IsActive
            || membership.WorkspaceStatus == WorkspaceStatus.Deleted)
        {
            return AccessDecision.Hidden;
        }

        return membership.Role switch
        {
            WorkspaceRole.Owner or WorkspaceRole.Admin => AccessDecision.Allowed,
            WorkspaceRole.Member when todo.OwnerUserId == userId => AccessDecision.Allowed,
            _ => AccessDecision.Hidden
        };
    }

    private static TodoAccessResult Allowed(Membership? membership, bool isAssigned) =>
        new(
            AccessDecision.Allowed,
            AccessDecision.Allowed,
            AccessDecision.Allowed,
            membership,
            isAssigned);

    private static bool HasEffective(Membership membership, WorkspacePermission permission) =>
        EffectivePermissions.Resolve(
            membership.Role,
            membership.CustomRolePermissions ?? [],
            membership.Grants ?? EmptyGrants,
            permission);

    private static readonly IReadOnlyDictionary<WorkspacePermission, GrantEffect> EmptyGrants =
        new Dictionary<WorkspacePermission, GrantEffect>();

    private static TodoAccessResult Hidden(Membership? membership, bool isAssigned) =>
        new(
            AccessDecision.Hidden,
            AccessDecision.Hidden,
            AccessDecision.Hidden,
            membership,
            isAssigned);
}
