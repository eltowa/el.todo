using Api.Domain.Notifications;
using Api.Domain.Organization;
using Api.Domain.Workspaces;

using Xunit;

namespace Unit.Domain;

public sealed class DomainBranchTests2
{
    private static readonly Guid Id = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a3a01");
    private static readonly Guid Id2 = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a3a02");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Workspace_create_and_update_validation()
    {
        Assert.False(Workspace.Create(Guid.Empty, "w", null, Now).IsSuccess);
        Assert.False(Workspace.Create(Id, "", null, Now).IsSuccess);
        Assert.False(Workspace.Create(Id, "w", new string('x', 1001), Now).IsSuccess);

        Workspace workspace = Workspace.Create(Id, "Team", null, Now).Value;
        Assert.False(workspace.Update("Team", null, Now));
        Assert.Throws<InvalidOperationException>(() => workspace.Update("", null, Now));
        Assert.True(workspace.Archive(Now));
        Assert.False(workspace.Archive(Now));
        Assert.Throws<InvalidOperationException>(() => workspace.Update("Nope", null, Now));
        Assert.Throws<InvalidOperationException>(() => workspace.TransferOwnership(Id2, Now));
        Assert.True(workspace.SoftDelete(Now));
        Assert.False(workspace.SoftDelete(Now));
    }

    [Fact]
    public void Workspace_transfer_ownership_guards()
    {
        Workspace workspace = Workspace.Create(Id, "Team", null, Now).Value;
        Assert.Throws<InvalidOperationException>(() => workspace.TransferOwnership(Guid.Empty, Now));
        Assert.Throws<InvalidOperationException>(() => workspace.TransferOwnership(Id, Now));
        workspace.TransferOwnership(Id2, Now);
        Assert.Equal(Id2, workspace.OwnerUserId);
    }

    [Fact]
    public void WorkspaceMember_transitions()
    {
        Assert.False(WorkspaceMember.Create(Id, Id2, WorkspaceRole.Owner, Now).IsSuccess);

        WorkspaceMember member = WorkspaceMember.Create(Id, Id2, WorkspaceRole.Member, Now).Value;
        Assert.Throws<InvalidOperationException>(() => member.ChangeRole(WorkspaceRole.Owner, Now));
        Assert.False(member.ChangeRole(WorkspaceRole.Member, Now));
        Assert.True(member.ChangeRole(WorkspaceRole.Admin, Now));
        Assert.False(member.AssignCustomRole(null, Now));
        Assert.Throws<InvalidOperationException>(() => member.AssignCustomRole(Guid.Empty, Now));
        Assert.True(member.AssignCustomRole(Id, Now));

        WorkspaceMember removed = WorkspaceMember.Create(Id, Id2, WorkspaceRole.Member, Now).Value;
        Assert.True(removed.Remove(Id, Now));
        Assert.False(removed.Remove(Id, Now));

        WorkspaceMember left = WorkspaceMember.Create(Id, Id2, WorkspaceRole.Member, Now).Value;
        Assert.True(left.Leave(Now));
        Assert.False(left.Leave(Now));
        Assert.Throws<InvalidOperationException>(() => left.Remove(Id, Now));
        Assert.Throws<InvalidOperationException>(() => left.ChangeRole(WorkspaceRole.Admin, Now));
    }

    [Fact]
    public void Category_validation_and_transitions()
    {
        Assert.False(Category.CreatePersonal(Guid.Empty, "c", null, Now).IsSuccess);
        Assert.False(Category.CreateWorkspace(Guid.Empty, "c", null, Now).IsSuccess);
        Assert.False(Category.CreatePersonal(Id, "", null, Now).IsSuccess);
        Assert.False(Category.CreatePersonal(Id, "c", "not-a-color", Now).IsSuccess);

        Category category = Category.CreatePersonal(Id, "Work", "#112233", Now).Value;
        Assert.False(category.Update("Work", "#112233", Now));
        Assert.True(category.Update("Deep Work", null, Now));
        Assert.True(category.SoftDelete(Now));
        Assert.False(category.SoftDelete(Now));
        Assert.Throws<InvalidOperationException>(() => category.Update("x", null, Now));
    }

    [Fact]
    public void Tag_validation_and_transitions()
    {
        Assert.False(Tag.CreatePersonal(Guid.Empty, "t", null, Now).IsSuccess);
        Assert.False(Tag.CreateWorkspace(Guid.Empty, "t", null, Now).IsSuccess);
        Assert.False(Tag.CreatePersonal(Id, "", null, Now).IsSuccess);
        Assert.False(Tag.CreatePersonal(Id, "t", "blue", Now).IsSuccess);

        Tag tag = Tag.CreatePersonal(Id, "Urgent", null, Now).Value;
        Assert.False(tag.Update("Urgent", null, Now));
        Assert.True(tag.Update("Blocked", "#445566", Now));
        Assert.True(tag.SoftDelete(Now));
        Assert.False(tag.SoftDelete(Now));
        Assert.Throws<InvalidOperationException>(() => tag.Update("x", null, Now));
    }

    [Fact]
    public void Notification_validation_and_mark_read()
    {
        Assert.False(Notification.Create(Guid.Empty, NotificationCategory.Mention, "t", "b", null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, (NotificationCategory)99, "t", "b", null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, NotificationCategory.Mention, "", "b", null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, NotificationCategory.Mention, new string('x', 201), "b", null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, NotificationCategory.Mention, "t", "", null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, NotificationCategory.Mention, "t", new string('x', 2001), null, "k", Now).IsSuccess);
        Assert.False(Notification.Create(Id, NotificationCategory.Mention, "t", "b", null, "", Now).IsSuccess);

        Notification notification = Notification.Create(Id, NotificationCategory.Mention, "Title", "Body", "/todos/1", "src-1", Now).Value;
        Assert.True(notification.MarkRead(Now));
        Assert.False(notification.MarkRead(Now));
    }

    [Fact]
    public void Notification_preference_validation_and_update()
    {
        Assert.False(NotificationPreference.Create(Guid.Empty, NotificationCategory.Mention, true, true, Now).IsSuccess);
        Assert.False(NotificationPreference.Create(Id, (NotificationCategory)99, true, true, Now).IsSuccess);
        Assert.False(NotificationPreference.Create(Id, NotificationCategory.SecurityAlert, false, true, Now).IsSuccess);

        NotificationPreference preference = NotificationPreference.Create(Id, NotificationCategory.Mention, true, true, Now).Value;
        Assert.False(preference.Update(true, true, Now));
        Assert.True(preference.Update(false, false, Now));

        NotificationPreference mandatory = NotificationPreference.Create(Id, NotificationCategory.SecurityAlert, true, true, Now).Value;
        Assert.Throws<InvalidOperationException>(() => mandatory.Update(false, true, Now));
    }
}
