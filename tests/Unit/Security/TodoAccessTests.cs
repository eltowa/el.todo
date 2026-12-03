using Api.Domain.Todos;
using Api.Domain.Workspaces;
using Api.Infrastructure.Security;
using Api.Services;
using Api.Services.Workspaces;

using Xunit;

namespace Unit.Security;

public sealed class TodoAccessTests
{
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly Guid OtherId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a12");
    private static readonly Guid WorkspaceId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a13");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private readonly TodoAccess _access = new(null!, null!);

    [Fact]
    public void Personal_todo_owner_can_view_edit_and_delete()
    {
        TodoItem todo = Personal(OwnerId);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OwnerId);

        Assert.Equal(AccessDecision.Allowed, result.View);
        Assert.Equal(AccessDecision.Allowed, result.Edit);
        Assert.Equal(AccessDecision.Allowed, result.Delete);
        Assert.Null(result.Membership);
        Assert.False(result.IsAssigned);
    }

    [Fact]
    public void Another_user_gets_hidden_for_a_personal_todo()
    {
        TodoItem todo = Personal(OwnerId);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    [Fact]
    public void Non_member_gets_hidden_for_a_workspace_todo()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    [Fact]
    public void Inactive_member_gets_hidden_for_a_workspace_todo()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(OtherId, WorkspaceRole.Member, isActive: false);

        TodoAccessResult result = _access.Evaluate(todo, membership, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    [Fact]
    public void Guest_without_assignment_gets_hidden()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(OtherId, WorkspaceRole.Guest);

        TodoAccessResult result = _access.Evaluate(todo, membership, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    [Fact]
    public void Guest_with_assignment_can_view_but_not_edit_or_delete()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(OtherId, WorkspaceRole.Guest);

        TodoAccessResult result = _access.Evaluate(todo, membership, true, OtherId);

        Assert.Equal(AccessDecision.Allowed, result.View);
        Assert.Equal(AccessDecision.Denied, result.Edit);
        Assert.Equal(AccessDecision.Denied, result.Delete);
        Assert.True(result.IsAssigned);
    }

    [Fact]
    public void Member_can_view_and_edit_but_delete_is_own_only()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(OtherId, WorkspaceRole.Member);

        TodoAccessResult notOwned = _access.Evaluate(todo, membership, false, OtherId);
        Assert.Equal(AccessDecision.Allowed, notOwned.View);
        Assert.Equal(AccessDecision.Allowed, notOwned.Edit);
        Assert.Equal(AccessDecision.Denied, notOwned.Delete);

        TodoItem owned = WorkspaceTodo(OtherId);
        TodoAccessResult ownedResult = _access.Evaluate(owned, membership, false, OtherId);
        Assert.Equal(AccessDecision.Allowed, ownedResult.Delete);
    }

    [Fact]
    public void Admin_can_view_edit_and_delete_a_workspace_todo()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(OtherId, WorkspaceRole.Admin);

        TodoAccessResult result = _access.Evaluate(todo, membership, false, OtherId);

        Assert.Equal(AccessDecision.Allowed, result.View);
        Assert.Equal(AccessDecision.Allowed, result.Edit);
        Assert.Equal(AccessDecision.Allowed, result.Delete);
    }

    [Fact]
    public void Archived_workspace_allows_reads_but_denies_todo_mutations()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(
            OtherId,
            WorkspaceRole.Owner,
            workspaceStatus: WorkspaceStatus.Archived);

        TodoAccessResult result = _access.Evaluate(todo, membership, false, OtherId);

        Assert.Equal(AccessDecision.Allowed, result.View);
        Assert.Equal(AccessDecision.Denied, result.Edit);
        Assert.Equal(AccessDecision.Denied, result.Delete);
    }

    [Fact]
    public void Archived_todo_denies_edits_but_keeps_delete_and_restore()
    {
        TodoItem todo = Personal(OwnerId);
        todo.Archive(Now);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OwnerId);

        Assert.Equal(AccessDecision.Allowed, result.View);
        Assert.Equal(AccessDecision.Denied, result.Edit);
        Assert.Equal(AccessDecision.Allowed, result.Delete);
    }

    [Fact]
    public void Deleted_personal_todo_hides_reads_but_keeps_owner_delete_and_restore()
    {
        TodoItem todo = Personal(OwnerId);
        todo.SoftDelete(OwnerId, Now);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OwnerId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Allowed, result.Delete);
    }

    [Fact]
    public void Deleted_personal_todo_is_hidden_from_another_user()
    {
        TodoItem todo = Personal(OwnerId);
        todo.SoftDelete(OwnerId, Now);

        TodoAccessResult result = _access.Evaluate(todo, null, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    [Fact]
    public void Deleted_workspace_todo_keeps_delete_for_owner_and_admin_only()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        todo.SoftDelete(OwnerId, Now);

        TodoAccessResult owner = _access.Evaluate(todo, Member(OtherId, WorkspaceRole.Owner), false, OtherId);
        Assert.Equal(AccessDecision.Allowed, owner.Delete);

        TodoAccessResult member = _access.Evaluate(todo, Member(OtherId, WorkspaceRole.Member), false, OtherId);
        Assert.Equal(AccessDecision.Hidden, member.Delete);
    }

    [Fact]
    public void Deleted_workspace_membership_is_hidden()
    {
        TodoItem todo = WorkspaceTodo(OwnerId);
        Membership membership = Member(
            OtherId,
            WorkspaceRole.Owner,
            workspaceStatus: WorkspaceStatus.Deleted);

        TodoAccessResult result = _access.Evaluate(todo, membership, false, OtherId);

        Assert.Equal(AccessDecision.Hidden, result.View);
        Assert.Equal(AccessDecision.Hidden, result.Edit);
        Assert.Equal(AccessDecision.Hidden, result.Delete);
    }

    private static TodoItem Personal(Guid ownerId) =>
        TodoItem.Create(ownerId, "Personal", null, TodoPriority.Medium, null, Now).Value;

    private static TodoItem WorkspaceTodo(Guid ownerId) =>
        TodoItem.Create(ownerId, WorkspaceId, null, "Workspace", null, TodoPriority.Medium, null, Now).Value;

    private static Membership Member(
        Guid userId,
        WorkspaceRole role,
        bool isActive = true,
        WorkspaceStatus workspaceStatus = WorkspaceStatus.Active) =>
        new(WorkspaceId, userId, role, isActive, workspaceStatus);
}
