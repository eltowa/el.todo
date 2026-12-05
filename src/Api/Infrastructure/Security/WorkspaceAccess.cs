using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;
using Api.Services.Workspaces;

using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Security;

public sealed class WorkspaceAccess(AppDbContext db) : IWorkspaceAccess
{
    public async Task<Membership?> GetMembershipAsync(
        Guid workspaceId,
        Guid userId,
        CancellationToken ct)
    {
        var row = await (
                from member in db.WorkspaceMembers.AsNoTracking()
                join workspace in db.Workspaces.AsNoTracking()
                    on member.WorkspaceId equals workspace.Id
                where member.WorkspaceId == workspaceId && member.UserId == userId
                orderby (member.Status == WorkspaceMemberStatus.Active) descending,
                    member.JoinedAt descending
                select new
                {
                    member.Role,
                    member.CustomRoleId,
                    MemberStatus = member.Status,
                    WorkspaceStatus = workspace.Status
                })
            .FirstOrDefaultAsync(ct);

        if (row is null || row.WorkspaceStatus == WorkspaceStatus.Deleted)
        {
            return null;
        }

        IReadOnlyCollection<WorkspacePermission> customPermissions =
            await ResolveCustomRolePermissionsAsync(row.CustomRoleId, ct);

        IReadOnlyDictionary<WorkspacePermission, GrantEffect> grants = await db.WorkspaceMemberGrants
            .AsNoTracking()
            .Where(grant => grant.WorkspaceId == workspaceId && grant.MemberUserId == userId)
            .ToDictionaryAsync(grant => grant.Permission, grant => grant.Effect, ct);

        return new Membership(
            workspaceId,
            userId,
            row.Role,
            row.MemberStatus == WorkspaceMemberStatus.Active,
            row.WorkspaceStatus,
            row.CustomRoleId,
            customPermissions,
            grants);
    }

    private async Task<IReadOnlyCollection<WorkspacePermission>> ResolveCustomRolePermissionsAsync(
        Guid? customRoleId,
        CancellationToken ct)
    {
        if (customRoleId is not Guid roleId)
        {
            return [];
        }

        List<string> names = await db.WorkspaceCustomRoles
            .AsNoTracking()
            .Where(role => role.Id == roleId)
            .Select(role => role.Permissions)
            .FirstOrDefaultAsync(ct) ?? [];

        var permissions = new List<WorkspacePermission>(names.Count);
        foreach (string name in names)
        {
            if (Enum.TryParse(name, ignoreCase: false, out WorkspacePermission permission)
                && Enum.IsDefined(permission))
            {
                permissions.Add(permission);
            }
        }

        return permissions;
    }

    public bool Has(Membership membership, WorkspacePermission permission)
    {
        if (!membership.IsActive || membership.WorkspaceStatus == WorkspaceStatus.Deleted)
        {
            return false;
        }

        if (membership.WorkspaceStatus == WorkspaceStatus.Archived)
        {
            if (permission == WorkspacePermission.WorkspaceDelete)
            {
                return membership.Role == WorkspaceRole.Owner;
            }

            return IsReadPermission(permission);
        }

        return EffectivePermissions.Resolve(
            membership.Role,
            membership.CustomRolePermissions ?? [],
            membership.Grants ?? EmptyGrants,
            permission);
    }

    private static readonly IReadOnlyDictionary<WorkspacePermission, GrantEffect> EmptyGrants =
        new Dictionary<WorkspacePermission, GrantEffect>();

    public IQueryable<Guid> ActiveWorkspaceIds(Guid userId) =>
        from member in db.WorkspaceMembers.AsNoTracking()
        join workspace in db.Workspaces.AsNoTracking()
            on member.WorkspaceId equals workspace.Id
        where member.UserId == userId
            && member.Status == WorkspaceMemberStatus.Active
            && workspace.Status != WorkspaceStatus.Deleted
        select workspace.Id;

    private static bool IsReadPermission(WorkspacePermission permission) =>
        permission is WorkspacePermission.MembersView
            or WorkspacePermission.TodoView
            or WorkspacePermission.ReportsView
            or WorkspacePermission.ReportsMembers
            or WorkspacePermission.ReportsExport;
}
