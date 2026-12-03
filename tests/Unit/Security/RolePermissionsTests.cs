using Api.Domain.Workspaces;
using Api.Services.Workspaces;

using Xunit;

namespace Unit.Security;

public sealed class RolePermissionsTests
{
    [Fact]
    public void Owner_has_every_permission()
    {
        foreach (WorkspacePermission permission in Enum.GetValues<WorkspacePermission>())
        {
            Assert.True(RolePermissions.Has(WorkspaceRole.Owner, permission), permission.ToString());
        }
    }

    [Fact]
    public void Admin_matches_the_static_matrix()
    {
        AssertAllowed(
            WorkspaceRole.Admin,
            WorkspacePermission.WorkspaceUpdate,
            WorkspacePermission.MembersView,
            WorkspacePermission.MembersInvite,
            WorkspacePermission.MembersManage,
            WorkspacePermission.TodoView,
            WorkspacePermission.TodoCreate,
            WorkspacePermission.TodoUpdate,
            WorkspacePermission.TodoComplete,
            WorkspacePermission.TodoDelete,
            WorkspacePermission.TodoAssign,
            WorkspacePermission.CommentCreate,
            WorkspacePermission.CommentModerate,
            WorkspacePermission.OrganizationManage,
            WorkspacePermission.ReportsView,
            WorkspacePermission.ReportsMembers,
            WorkspacePermission.ReportsExport);
    }

    [Fact]
    public void Member_matches_the_static_matrix()
    {
        AssertAllowed(
            WorkspaceRole.Member,
            WorkspacePermission.MembersView,
            WorkspacePermission.TodoView,
            WorkspacePermission.TodoCreate,
            WorkspacePermission.TodoUpdate,
            WorkspacePermission.TodoComplete,
            WorkspacePermission.TodoDelete,
            WorkspacePermission.TodoAssign,
            WorkspacePermission.CommentCreate);
    }

    [Fact]
    public void Guest_matches_the_static_matrix()
    {
        AssertAllowed(
            WorkspaceRole.Guest,
            WorkspacePermission.TodoView,
            WorkspacePermission.CommentCreate);
    }

    [Fact]
    public void Undefined_role_has_no_permissions()
    {
        foreach (WorkspacePermission permission in Enum.GetValues<WorkspacePermission>())
        {
            Assert.False(RolePermissions.Has((WorkspaceRole)99, permission));
        }
    }

    private static void AssertAllowed(WorkspaceRole role, params WorkspacePermission[] allowed)
    {
        HashSet<WorkspacePermission> allowedSet = [.. allowed];
        foreach (WorkspacePermission permission in Enum.GetValues<WorkspacePermission>())
        {
            Assert.Equal(allowedSet.Contains(permission), RolePermissions.Has(role, permission));
        }
    }
}
