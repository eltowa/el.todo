using Api.Domain.Workspaces;
using Api.Services.Workspaces;

using Xunit;

using GrantEffect = Api.Domain.Workspaces.GrantEffect;

namespace Unit.Security;

public sealed class EffectivePermissionsTests
{
    private static readonly IReadOnlyCollection<WorkspacePermission> None = [];

    [Fact]
    public void Base_role_matches_the_static_matrix()
    {
        Assert.True(EffectivePermissions.Resolve(
            WorkspaceRole.Member, None, NoGrants, WorkspacePermission.TodoCreate));
        Assert.False(EffectivePermissions.Resolve(
            WorkspaceRole.Member, None, NoGrants, WorkspacePermission.OrganizationManage));
    }

    [Fact]
    public void Owner_always_holds_every_permission_even_with_denies()
    {
        var denies = new Dictionary<WorkspacePermission, GrantEffect>
        {
            [WorkspacePermission.WorkspaceDelete] = GrantEffect.Deny,
            [WorkspacePermission.TodoView] = GrantEffect.Deny
        };

        foreach (WorkspacePermission permission in Enum.GetValues<WorkspacePermission>())
        {
            Assert.True(EffectivePermissions.Resolve(WorkspaceRole.Owner, None, denies, permission));
        }
    }

    [Fact]
    public void Custom_role_adds_permissions()
    {
        var custom = new[] { WorkspacePermission.OrganizationManage, WorkspacePermission.ReportsView };

        Assert.True(EffectivePermissions.Resolve(
            WorkspaceRole.Member, custom, NoGrants, WorkspacePermission.OrganizationManage));
        // A permission neither the role nor the custom role grants stays denied.
        Assert.False(EffectivePermissions.Resolve(
            WorkspaceRole.Member, custom, NoGrants, WorkspacePermission.WorkspaceUpdate));
    }

    [Fact]
    public void Grant_adds_a_permission_the_role_lacks()
    {
        var grants = new Dictionary<WorkspacePermission, GrantEffect>
        {
            [WorkspacePermission.MembersManage] = GrantEffect.Grant
        };

        Assert.True(EffectivePermissions.Resolve(
            WorkspaceRole.Member, None, grants, WorkspacePermission.MembersManage));
    }

    [Fact]
    public void Deny_removes_a_permission_the_role_grants()
    {
        var grants = new Dictionary<WorkspacePermission, GrantEffect>
        {
            [WorkspacePermission.TodoDelete] = GrantEffect.Deny
        };

        Assert.False(EffectivePermissions.Resolve(
            WorkspaceRole.Member, None, grants, WorkspacePermission.TodoDelete));
    }

    [Fact]
    public void Deny_overrides_a_custom_role_permission()
    {
        var custom = new[] { WorkspacePermission.ReportsView };
        var grants = new Dictionary<WorkspacePermission, GrantEffect>
        {
            [WorkspacePermission.ReportsView] = GrantEffect.Deny
        };

        Assert.False(EffectivePermissions.Resolve(
            WorkspaceRole.Member, custom, grants, WorkspacePermission.ReportsView));
    }

    [Fact]
    public void ResolveAll_returns_the_union_minus_denies_plus_grants()
    {
        var custom = new[] { WorkspacePermission.OrganizationManage };
        var grants = new Dictionary<WorkspacePermission, GrantEffect>
        {
            [WorkspacePermission.TodoDelete] = GrantEffect.Deny,
            [WorkspacePermission.ReportsExport] = GrantEffect.Grant
        };

        IReadOnlySet<WorkspacePermission> effective =
            EffectivePermissions.ResolveAll(WorkspaceRole.Member, custom, grants);

        Assert.Contains(WorkspacePermission.TodoView, effective);
        Assert.Contains(WorkspacePermission.OrganizationManage, effective);
        Assert.Contains(WorkspacePermission.ReportsExport, effective);
        Assert.DoesNotContain(WorkspacePermission.TodoDelete, effective);
        Assert.DoesNotContain(WorkspacePermission.WorkspaceUpdate, effective);
    }

    [Fact]
    public void ResolveAll_for_owner_is_every_permission()
    {
        IReadOnlySet<WorkspacePermission> effective =
            EffectivePermissions.ResolveAll(WorkspaceRole.Owner, None, NoGrants);

        Assert.Equal(Enum.GetValues<WorkspacePermission>().Length, effective.Count);
    }

    private static IReadOnlyDictionary<WorkspacePermission, GrantEffect> NoGrants =>
        new Dictionary<WorkspacePermission, GrantEffect>();
}
