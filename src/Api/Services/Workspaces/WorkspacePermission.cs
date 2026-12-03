namespace Api.Domain.Workspaces;

public enum WorkspacePermission
{
    WorkspaceUpdate,
    WorkspaceArchive,
    WorkspaceDelete,
    WorkspaceTransfer,
    MembersView,
    MembersInvite,
    MembersManage,
    TodoView,
    TodoCreate,
    TodoUpdate,
    TodoComplete,
    TodoDelete,
    TodoAssign,
    CommentCreate,
    CommentModerate,
    OrganizationManage,
    ReportsView,
    ReportsMembers,
    ReportsExport
}
