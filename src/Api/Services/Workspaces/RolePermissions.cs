using Api.Domain.Workspaces;

namespace Api.Services.Workspaces;

public static class RolePermissions
{
    public static bool Has(WorkspaceRole role, WorkspacePermission permission) =>
        role switch
        {
            WorkspaceRole.Owner => true,
            WorkspaceRole.Admin => Admin(permission),
            WorkspaceRole.Member => Member(permission),
            WorkspaceRole.Guest => Guest(permission),
            _ => false
        };

    private static bool Admin(WorkspacePermission permission) =>
        permission is WorkspacePermission.WorkspaceUpdate
            or WorkspacePermission.MembersView
            or WorkspacePermission.MembersInvite
            or WorkspacePermission.MembersManage
            or WorkspacePermission.TodoView
            or WorkspacePermission.TodoCreate
            or WorkspacePermission.TodoUpdate
            or WorkspacePermission.TodoComplete
            or WorkspacePermission.TodoDelete
            or WorkspacePermission.TodoAssign
            or WorkspacePermission.CommentCreate
            or WorkspacePermission.CommentModerate
            or WorkspacePermission.OrganizationManage
            or WorkspacePermission.ReportsView
            or WorkspacePermission.ReportsMembers
            or WorkspacePermission.ReportsExport;

    private static bool Member(WorkspacePermission permission) =>
        permission is WorkspacePermission.MembersView
            or WorkspacePermission.TodoView
            or WorkspacePermission.TodoCreate
            or WorkspacePermission.TodoUpdate
            or WorkspacePermission.TodoComplete
            or WorkspacePermission.TodoDelete
            or WorkspacePermission.TodoAssign
            or WorkspacePermission.CommentCreate;

    private static bool Guest(WorkspacePermission permission) =>
        permission is WorkspacePermission.TodoView
            or WorkspacePermission.CommentCreate;
}
