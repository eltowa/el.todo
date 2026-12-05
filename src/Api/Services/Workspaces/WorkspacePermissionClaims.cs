using Api.Domain.Identity;
using Api.Domain.Workspaces;

namespace Api.Services.Workspaces;

/// <summary>
/// Bridges the existing workspace permission symbols to their global claim
/// strings. The claim catalogue owns the strings; this map only keeps the
/// workspace slices readable while the enum remains in place.
/// </summary>
public static class WorkspacePermissionClaims
{
    public static string For(WorkspacePermission permission) =>
        permission switch
        {
            WorkspacePermission.WorkspaceUpdate => PermissionNames.WorkspaceUpdate,
            WorkspacePermission.WorkspaceArchive => PermissionNames.WorkspaceArchive,
            WorkspacePermission.WorkspaceDelete => PermissionNames.WorkspaceDelete,
            WorkspacePermission.WorkspaceTransfer => PermissionNames.WorkspaceTransfer,
            WorkspacePermission.MembersView => PermissionNames.WorkspaceMembersView,
            WorkspacePermission.MembersInvite => PermissionNames.WorkspaceMembersInvite,
            WorkspacePermission.MembersManage => PermissionNames.WorkspaceMembersManage,
            WorkspacePermission.TodoView => PermissionNames.WorkspaceTodosView,
            WorkspacePermission.TodoCreate => PermissionNames.WorkspaceTodosCreate,
            WorkspacePermission.TodoUpdate => PermissionNames.WorkspaceTodosUpdate,
            WorkspacePermission.TodoComplete => PermissionNames.WorkspaceTodosComplete,
            WorkspacePermission.TodoDelete => PermissionNames.WorkspaceTodosDelete,
            WorkspacePermission.TodoAssign => PermissionNames.WorkspaceTodosAssign,
            WorkspacePermission.CommentCreate => PermissionNames.WorkspaceCommentsCreate,
            WorkspacePermission.CommentModerate => PermissionNames.WorkspaceCommentsModerate,
            WorkspacePermission.OrganizationManage => PermissionNames.WorkspaceOrganizationManage,
            WorkspacePermission.ReportsView => PermissionNames.WorkspaceReportsView,
            WorkspacePermission.ReportsMembers => PermissionNames.WorkspaceReportsMembers,
            WorkspacePermission.ReportsExport => PermissionNames.WorkspaceReportsExport,
            _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, null)
        };
}
