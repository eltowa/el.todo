using Api.Domain.Workspaces;

using Xunit;

namespace Unit.Domain;

public sealed class WorkspaceAccessTests
{
    private static readonly Guid WorkspaceId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1b01");
    private static readonly Guid UserId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1b02");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Custom_role_rejects_an_empty_name()
    {
        var result = WorkspaceCustomRole.Create(WorkspaceId, "   ", null, ["TodoView"], Now);
        Assert.False(result.IsSuccess);
        Assert.Equal("role_name_invalid", result.FirstError.Code);
    }

    [Fact]
    public void Custom_role_rejects_an_unknown_permission()
    {
        var result = WorkspaceCustomRole.Create(WorkspaceId, "Curator", null, ["NotARealPermission"], Now);
        Assert.False(result.IsSuccess);
        Assert.Equal("role_permission_invalid", result.FirstError.Code);
    }

    [Fact]
    public void Custom_role_rejects_a_numeric_permission()
    {
        var result = WorkspaceCustomRole.Create(WorkspaceId, "Curator", null, ["999"], Now);
        Assert.False(result.IsSuccess);
        Assert.Equal("role_permission_invalid", result.FirstError.Code);
    }

    [Fact]
    public void Custom_role_sorts_and_deduplicates_permissions()
    {
        var result = WorkspaceCustomRole.Create(
            WorkspaceId, "Curator", "desc",
            ["TodoView", "OrganizationManage", "TodoView"], Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(["OrganizationManage", "TodoView"], result.Value.Permissions);
    }

    [Fact]
    public void Custom_role_update_is_idempotent_and_validates()
    {
        WorkspaceCustomRole role = WorkspaceCustomRole
            .Create(WorkspaceId, "Curator", null, ["TodoView"], Now).Value;

        Assert.False(role.Update("Curator", null, ["TodoView"], Now));

        Assert.True(role.Update("Editor", "new", ["ReportsView"], Now));
        Assert.Equal("Editor", role.Name);
        Assert.Equal(["ReportsView"], role.Permissions);

        Assert.Throws<InvalidOperationException>(() => role.Update("", null, [], Now));
    }

    [Fact]
    public void Member_grant_effect_can_be_flipped()
    {
        WorkspaceMemberGrant grant = WorkspaceMemberGrant
            .Create(WorkspaceId, UserId, WorkspacePermission.TodoDelete, GrantEffect.Deny, UserId, Now).Value;

        Assert.False(grant.SetEffect(GrantEffect.Deny, UserId, Now));
        Assert.True(grant.SetEffect(GrantEffect.Grant, UserId, Now));
        Assert.Equal(GrantEffect.Grant, grant.Effect);
    }

    [Fact]
    public void Member_grant_requires_valid_ids()
    {
        var result = WorkspaceMemberGrant.Create(
            Guid.Empty, UserId, WorkspacePermission.TodoView, GrantEffect.Grant, UserId, Now);
        Assert.False(result.IsSuccess);
    }
}
