
using Api.Domain.Collaboration;
using Api.Domain.Planning;
using Api.Domain.Scheduling;
using Api.Domain.Todos;
using Api.Domain.Workspaces;

using Xunit;

namespace Unit.Domain;

/// <summary>
/// Exercises the validation and invalid-transition branches of the domain aggregates,
/// which are cheap to cover and otherwise invisible to endpoint happy-path tests.
/// </summary>
public sealed class DomainBranchTests
{
    private static readonly Guid Id = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a2a01");
    private static readonly Guid Id2 = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a2a02");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    // --- TodoItem ---

    [Fact]
    public void Todo_title_and_description_validation()
    {
        TodoItem todo = NewTodo();
        Assert.Throws<InvalidOperationException>(() => todo.UpdateTitle("  ", Now));
        Assert.Throws<InvalidOperationException>(() => todo.UpdateTitle(new string('x', 201), Now));
        Assert.Throws<InvalidOperationException>(() => todo.UpdateDescription(new string('x', 10_001), Now));
    }

    [Fact]
    public void Todo_create_rejects_empty_owner_and_bad_title()
    {
        Assert.False(TodoItem.Create(Guid.Empty, "t", null, TodoPriority.Low, null, Now).IsSuccess);
        Assert.False(TodoItem.Create(Id, null, null, TodoPriority.Low, null, Now).IsSuccess);
        Assert.False(TodoItem.Create(Id, "t", new string('x', 10_001), TodoPriority.Low, null, Now).IsSuccess);
        Assert.False(TodoItem.Create(Id, Guid.Empty, null, "t", null, TodoPriority.Low, null, Now).IsSuccess);
    }

    [Fact]
    public void Todo_status_patch_transitions()
    {
        TodoItem todo = NewTodo();
        todo.UpdateStatusForPatch(TodoStatus.InProgress, Now);
        Assert.Equal(TodoStatus.InProgress, todo.Status);
        todo.UpdateStatusForPatch(TodoStatus.Pending, Now);
        Assert.Equal(TodoStatus.Pending, todo.Status);
        todo.UpdateStatusForPatch(TodoStatus.Pending, Now); // no-op
        Assert.Throws<InvalidOperationException>(() => todo.UpdateStatusForPatch(TodoStatus.Completed, Now));
    }

    [Fact]
    public void Todo_complete_reopen_and_guards()
    {
        TodoItem todo = NewTodo();
        Assert.True(todo.Complete(Id, Now));
        Assert.False(todo.Complete(Id, Now));
        Assert.Throws<InvalidOperationException>(() => todo.UpdateTitle("no", Now)); // completed
        Assert.True(todo.Reopen(Now));
        Assert.False(todo.Reopen(Now));
    }

    [Fact]
    public void Todo_archive_delete_restore_branches()
    {
        TodoItem todo = NewTodo();
        Assert.True(todo.Archive(Now));
        Assert.False(todo.Archive(Now));
        Assert.False(todo.Unarchive(Now) is false); // archived -> unarchive true
        Assert.True(todo.SoftDelete(Id, Now));
        Assert.False(todo.SoftDelete(Id, Now));
        Assert.Throws<InvalidOperationException>(() => todo.Archive(Now));
        Assert.True(todo.Restore(Now));
        Assert.False(todo.Restore(Now));
    }

    [Fact]
    public void Todo_restore_after_retention_expires()
    {
        TodoItem todo = NewTodo();
        todo.SoftDelete(Id, Now);
        Assert.Throws<InvalidOperationException>(() => todo.Restore(Now.AddDays(31)));
    }

    [Fact]
    public void Todo_estimate_and_relation_fields()
    {
        TodoItem todo = NewTodo();
        Assert.Throws<InvalidOperationException>(() => todo.SetEstimate(101, Now));
        Assert.Throws<InvalidOperationException>(() => todo.SetEstimate(-1, Now));
        Assert.True(todo.SetEstimate(5, Now));
        Assert.False(todo.SetEstimate(5, Now));

        Assert.Throws<InvalidOperationException>(() => todo.SetProject(Guid.Empty, Now));
        Assert.True(todo.SetProject(Id, Now));
        Assert.False(todo.SetProject(Id, Now));
        Assert.True(todo.SetMilestone(Id, Now));
        Assert.True(todo.SetCycle(Id, Now));

        Assert.True(todo.AssignWorkspace(Id, Now));
        Assert.Throws<InvalidOperationException>(() => todo.AssignWorkspace(Id2, Now));
        Assert.True(todo.AssignCategory(Id, Now));
        Assert.False(todo.ClearCategory(Now) is false);
        Assert.False(todo.ClearCategory(Now));
    }

    private static TodoItem NewTodo() =>
        TodoItem.Create(Id, "Task", null, TodoPriority.Medium, null, Now).Value;

    // --- Project / Milestone / Cycle ---

    [Fact]
    public void Project_validation_and_update_branches()
    {
        Assert.False(Project.Create(Guid.Empty, "p", null, ProjectStatus.Planned, null, null, null, Now).IsSuccess);
        Assert.False(Project.Create(Id, null, null, ProjectStatus.Planned, null, null, null, Now).IsSuccess);
        Assert.False(Project.Create(Id, "p", new string('x', 2001), ProjectStatus.Planned, null, null, null, Now).IsSuccess);
        Assert.False(Project.Create(Id, "p", null, ProjectStatus.Planned, null, null, "red", Now).IsSuccess);

        Project project = Project.Create(Id, "Roadmap", null, ProjectStatus.Planned, null, null, null, Now).Value;
        Assert.False(project.Update("Roadmap", null, ProjectStatus.Planned, null, null, null, Now));
        Assert.Throws<InvalidOperationException>(() => project.Update("", null, ProjectStatus.Planned, null, null, null, Now));
        Assert.True(project.SoftDelete(Now));
        Assert.False(project.SoftDelete(Now));
    }

    [Fact]
    public void Milestone_validation_and_update_branches()
    {
        Assert.False(ProjectMilestone.Create(Guid.Empty, Id, "m", null, null, MilestoneStatus.Upcoming, Now).IsSuccess);
        Assert.False(ProjectMilestone.Create(Id, Id, "  ", null, null, MilestoneStatus.Upcoming, Now).IsSuccess);
        Assert.False(ProjectMilestone.Create(Id, Id, "m", new string('x', 2001), null, MilestoneStatus.Upcoming, Now).IsSuccess);

        ProjectMilestone milestone = ProjectMilestone.Create(Id, Id, "Beta", null, null, MilestoneStatus.Upcoming, Now).Value;
        Assert.False(milestone.Update("Beta", null, null, MilestoneStatus.Upcoming, Now));
        Assert.Throws<InvalidOperationException>(() => milestone.Update("", null, null, MilestoneStatus.Upcoming, Now));
        Assert.True(milestone.Update("GA", "done", new DateOnly(2027, 1, 1), MilestoneStatus.Completed, Now));
    }

    [Fact]
    public void Cycle_validation_and_update_branches()
    {
        Assert.False(Cycle.Create(Guid.Empty, "c", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), Now).IsSuccess);
        Assert.False(Cycle.Create(Id, " ", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), Now).IsSuccess);
        Assert.False(Cycle.Create(Id, "c", new DateOnly(2026, 1, 2), new DateOnly(2026, 1, 1), Now).IsSuccess);

        Cycle cycle = Cycle.Create(Id, "Sprint", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 14), Now).Value;
        Assert.False(cycle.Update("Sprint", new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 14), Now));
        Assert.Throws<InvalidOperationException>(() => cycle.Update("Sprint", new DateOnly(2026, 1, 14), new DateOnly(2026, 1, 1), Now));
    }

    // --- SavedView / Favorite / TodoRelation ---

    [Fact]
    public void SavedView_validation_and_update_branches()
    {
        Assert.False(SavedView.Create(Guid.Empty, null, "v", null, Now).IsSuccess);
        Assert.False(SavedView.Create(Id, null, " ", null, Now).IsSuccess);
        Assert.False(SavedView.Create(Id, null, "v", new string('x', 4001), Now).IsSuccess);

        SavedView view = SavedView.Create(Id, null, "Open", "{\"status\":\"Pending\"}", Now).Value;
        Assert.False(view.Update("Open", "{\"status\":\"Pending\"}", null, Now));
        Assert.Throws<InvalidOperationException>(() => view.Update("", null, null, Now));
        Assert.True(view.Update("Open tasks", "{}", Id2, Now));
    }

    [Fact]
    public void Favorite_and_relation_validation()
    {
        Assert.False(Favorite.Create(Guid.Empty, FavoriteEntityType.Project, Id, Now).IsSuccess);
        Assert.False(Favorite.Create(Id, FavoriteEntityType.Project, Guid.Empty, Now).IsSuccess);

        Assert.False(TodoRelation.Create(Guid.Empty, Id, TodoRelationType.Blocks, Id, Now).IsSuccess);
        Assert.False(TodoRelation.Create(Id, Id, TodoRelationType.Blocks, Id, Now).IsSuccess);
    }

    // --- RecurrenceRule ---

    private static ErrorOr<RecurrenceRule> NewRule(
        RecurrenceFrequency frequency = RecurrenceFrequency.Daily,
        int interval = 1,
        short[]? weekdays = null,
        short? monthDay = null,
        DateOnly? endsOn = null,
        int? maxOccurrences = null,
        string? tz = "UTC")
        => RecurrenceRule.Create(Id, null, Id2, frequency, interval, weekdays, monthDay,
            new DateTime(2026, 12, 2, 9, 0, 0), tz, endsOn, maxOccurrences, GenerationPolicy.OnSchedule, Now);

    [Fact]
    public void Recurrence_rule_create_validation()
    {
        Assert.False(NewRule(interval: 0).IsSuccess);
        Assert.False(NewRule(interval: 366).IsSuccess);
        Assert.False(NewRule(monthDay: 40).IsSuccess);
        Assert.False(NewRule(weekdays: [0]).IsSuccess);
        Assert.False(NewRule(weekdays: []).IsSuccess);
        Assert.False(NewRule(frequency: RecurrenceFrequency.Weekly).IsSuccess);
        Assert.False(NewRule(endsOn: new DateOnly(2027, 1, 1), maxOccurrences: 3).IsSuccess);
        Assert.False(NewRule(maxOccurrences: 0).IsSuccess);
        Assert.False(NewRule(tz: "  ").IsSuccess);
        Assert.True(NewRule(frequency: RecurrenceFrequency.Weekly, weekdays: [1, 3, 3]).IsSuccess);
    }

    [Fact]
    public void Recurrence_rule_transitions()
    {
        RecurrenceRule rule = NewRule().Value;
        Assert.True(rule.Pause(Now));
        Assert.False(rule.Pause(Now));
        Assert.True(rule.Resume(Now));
        Assert.False(rule.Resume(Now));
        Assert.True(rule.End(Now));
        Assert.False(rule.End(Now));
        Assert.Throws<InvalidOperationException>(() => rule.Pause(Now));
        Assert.Throws<InvalidOperationException>(() => rule.Resume(Now));
    }

    // --- WorkspaceInvitation ---

    private static ErrorOr<WorkspaceInvitation> NewInvitation(
        WorkspaceRole role = WorkspaceRole.Member,
        string? email = "person@example.com",
        byte[]? hash = null,
        DateTimeOffset? expiresAt = null)
        => WorkspaceInvitation.Create(Id, email, role, hash ?? [1, 2, 3], expiresAt ?? Now.AddDays(7), Id2, Now);

    [Fact]
    public void Invitation_create_validation()
    {
        Assert.False(WorkspaceInvitation.Create(Guid.Empty, "a@b.co", WorkspaceRole.Member, [1], Now.AddDays(1), Id2, Now).IsSuccess);
        Assert.False(NewInvitation(role: WorkspaceRole.Owner).IsSuccess);
        Assert.False(NewInvitation(email: "ab").IsSuccess);
        Assert.False(NewInvitation(hash: []).IsSuccess);
        Assert.False(NewInvitation(expiresAt: Now).IsSuccess);
    }

    [Fact]
    public void Invitation_lifecycle_branches()
    {
        WorkspaceInvitation invite = NewInvitation().Value;
        Assert.True(invite.Accept(Id2, Now));
        Assert.False(invite.Accept(Id2, Now));

        WorkspaceInvitation expired = NewInvitation().Value;
        Assert.Throws<InvalidOperationException>(() => expired.Accept(Id2, Now.AddDays(8)));

        WorkspaceInvitation cancelled = NewInvitation().Value;
        Assert.True(cancelled.Cancel(Now));
        Assert.Throws<InvalidOperationException>(() => cancelled.Accept(Id2, Now));

        WorkspaceInvitation rejected = NewInvitation().Value;
        Assert.True(rejected.Reject(Now));
        Assert.True(NewInvitation().Value.Expire(Now));
    }

    [Fact]
    public void Invitation_resend_branches()
    {
        WorkspaceInvitation invite = NewInvitation().Value;
        Assert.Throws<InvalidOperationException>(() => invite.Resend([9], Now.AddDays(1), Now.AddDays(8)));
        Assert.True(invite.Resend([9], Now.AddDays(2), Now));
        Assert.Throws<InvalidOperationException>(() => invite.Resend([], Now.AddDays(3), Now));
    }

    // --- TodoComment / Subtask / Reminder ---

    [Fact]
    public void Comment_validation_and_edit_branches()
    {
        Assert.False(TodoComment.Create(Guid.Empty, Id, Id2, "hi", null, Now).IsSuccess);
        Assert.False(TodoComment.Create(Id, Id, Id2, "  ", null, Now).IsSuccess);

        TodoComment comment = TodoComment.Create(Id, Id2, Id, "hello", null, Now).Value;
        Assert.False(comment.Edit("hello", null, Now));
        Assert.Throws<InvalidOperationException>(() => comment.Edit("  ", null, Now));
        Assert.True(comment.Edit("updated", null, Now));
        Assert.True(comment.SoftDelete(Id, Now));
        Assert.False(comment.SoftDelete(Id, Now));
        Assert.Throws<InvalidOperationException>(() => comment.Edit("x", null, Now));
    }

    [Fact]
    public void Subtask_validation_and_transitions()
    {
        Assert.False(Subtask.Create(Guid.Empty, "s", 0, Now).IsSuccess);
        Assert.False(Subtask.Create(Id, "  ", 0, Now).IsSuccess);
        Assert.False(Subtask.Create(Id, "s", -1, Now).IsSuccess);

        Subtask subtask = Subtask.Create(Id, "step", 0, Now).Value;
        Assert.False(subtask.UpdateTitle("step", Now));
        Assert.True(subtask.UpdateTitle("renamed", Now));
        Assert.False(subtask.SetSortOrder(0, Now));
        Assert.Throws<InvalidOperationException>(() => subtask.SetSortOrder(-1, Now));
        Assert.True(subtask.Complete(Now));
        Assert.False(subtask.Complete(Now));
        Assert.Throws<InvalidOperationException>(() => subtask.UpdateTitle("x", Now));
        Assert.True(subtask.Reopen(Now));
        Assert.False(subtask.Reopen(Now));
    }

    [Fact]
    public void Reminder_validation_branches()
    {
        Assert.False(Reminder.CreateAbsolute(Guid.Empty, null, Id, Id2, Now.AddHours(1), Now).IsSuccess);
        Assert.False(Reminder.CreateAbsolute(Id, null, Id, Id2, Now.AddHours(-1), Now).IsSuccess);
        Assert.False(Reminder.CreateBeforeDue(Id, null, Id, Id2, Now.AddHours(1), 0, Now).IsSuccess);
        Assert.False(Reminder.CreateBeforeDue(Id, null, Id, Id2, Now.AddHours(1), 40_321, Now).IsSuccess);
        Assert.False(Reminder.CreateBeforeDue(Id, null, Id, Id2, Now.AddMinutes(10), 60, Now).IsSuccess);

        Reminder reminder = Reminder.CreateAbsolute(Id, null, Id, Id2, Now.AddHours(1), Now).Value;
        Assert.True(reminder.Cancel(Now));
        Assert.False(reminder.Cancel(Now));
    }
}
