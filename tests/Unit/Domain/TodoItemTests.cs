
using Api.Domain.Todos;

using Xunit;

namespace Api.Unit.Domain;

public sealed class TodoItemTests
{
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateRejectsInvalidTitle(string title)
    {
        var result = TodoItem.Create(OwnerId, title, null, TodoPriority.Medium, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("todo_title_invalid", result.FirstError.Code);
    }

    [Fact]
    public void CreateRejectsMissingOwner()
    {
        var result = TodoItem.Create(Guid.Empty, "Valid title", null, TodoPriority.Medium, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("todo_owner_required", result.FirstError.Code);
    }

    [Fact]
    public void CompletedTodoCannotBeEdited()
    {
        var todo = CreateTodo();
        Assert.True(todo.Complete(OwnerId, Now));

        Assert.Throws<InvalidOperationException>(() => todo.UpdateTitle("Changed", Now));
    }

    [Fact]
    public void CompleteIsIdempotent()
    {
        var todo = CreateTodo();

        Assert.True(todo.Complete(OwnerId, Now));
        Assert.False(todo.Complete(OwnerId, Now.AddMinutes(1)));
    }

    [Fact]
    public void ReopenRequiresCompletedStatus()
    {
        var todo = CreateTodo();

        Assert.False(todo.Reopen(Now));
        Assert.True(todo.Complete(OwnerId, Now));
        Assert.True(todo.Reopen(Now.AddMinutes(1)));
        Assert.Equal(TodoStatus.Pending, todo.Status);
        Assert.Null(todo.CompletedAt);
        Assert.Null(todo.CompletedByUserId);
    }

    [Fact]
    public void SoftDeleteAndRestoreAreIdempotentAndTracked()
    {
        var todo = CreateTodo();

        Assert.True(todo.SoftDelete(OwnerId, Now));
        Assert.False(todo.SoftDelete(OwnerId, Now.AddMinutes(1)));
        Assert.True(todo.Restore(Now.AddDays(29)));
        Assert.False(todo.Restore(Now.AddDays(29)));
    }

    [Fact]
    public void RestoreAfterThirtyDaysIsRejected()
    {
        var todo = CreateTodo();
        todo.SoftDelete(OwnerId, Now);

        Assert.Throws<InvalidOperationException>(() => todo.Restore(Now.AddDays(30).AddTicks(1)));
    }

    [Fact]
    public void CreateTrimsTitleAndStoresValidDefaults()
    {
        var result = TodoItem.Create(OwnerId, "  Valid title  ", null, TodoPriority.Medium, null, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Valid title", result.Value.Title);
        Assert.Equal(TodoStatus.Pending, result.Value.Status);
        Assert.Equal(TodoPriority.Medium, result.Value.Priority);
        Assert.Equal(OwnerId, result.Value.OwnerUserId);
        Assert.NotEqual(Guid.Empty, result.Value.Id);
    }

    [Fact]
    public void DescriptionOverTenThousandCharactersIsRejected()
    {
        var result = TodoItem.Create(OwnerId, "Valid title", new string('x', 10001), TodoPriority.Medium, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("todo_description_invalid", result.FirstError.Code);
    }

    [Fact]
    public void TitleOverTwoHundredCharactersIsRejected()
    {
        var result = TodoItem.Create(OwnerId, new string('x', 201), null, TodoPriority.Medium, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("todo_title_invalid", result.FirstError.Code);
    }

    [Fact]
    public void InProgressCanExplicitlyMoveBackToPending()
    {
        var todo = CreateTodo();
        Assert.True(todo.Start(Now));

        Assert.Equal(TodoStatus.InProgress, todo.Status);
        todo.UpdateStatusForPatch(TodoStatus.Pending, Now.AddMinutes(1));
        Assert.Equal(TodoStatus.Pending, todo.Status);
    }

    [Fact]
    public void PatchStatusDoesNotPermitCompletedTransition()
    {
        var todo = CreateTodo();
        Assert.True(todo.Complete(OwnerId, Now));

        Assert.Throws<InvalidOperationException>(() =>
            todo.UpdateStatusForPatch(TodoStatus.Pending, Now.AddMinutes(1)));
    }

    [Fact]
    public void CreateInScopeStoresWorkspaceAndCategory()
    {
        var workspaceId = Guid.CreateVersion7();
        var categoryId = Guid.CreateVersion7();

        var result = TodoItem.Create(
            OwnerId, workspaceId, categoryId, "Valid title", null, TodoPriority.Medium, null, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(workspaceId, result.Value.WorkspaceId);
        Assert.Equal(categoryId, result.Value.CategoryId);
    }

    [Fact]
    public void AssignWorkspaceIsImmutableAfterFirstAssignment()
    {
        var todo = CreateTodo();
        var workspaceId = Guid.CreateVersion7();

        Assert.True(todo.AssignWorkspace(workspaceId, Now.AddMinutes(1)));
        Assert.Equal(workspaceId, todo.WorkspaceId);
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);
        Assert.False(todo.AssignWorkspace(workspaceId, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            todo.AssignWorkspace(Guid.CreateVersion7(), Now.AddMinutes(3)));
        Assert.Equal("workspace_immutable", exception.Message);
    }

    [Fact]
    public void AssignAndClearCategory()
    {
        var todo = CreateTodo();
        var categoryId = Guid.CreateVersion7();

        Assert.True(todo.AssignCategory(categoryId, Now.AddMinutes(1)));
        Assert.Equal(categoryId, todo.CategoryId);
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);
        Assert.False(todo.AssignCategory(categoryId, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);

        Assert.True(todo.ClearCategory(Now.AddMinutes(3)));
        Assert.Null(todo.CategoryId);
        Assert.Equal(Now.AddMinutes(3), todo.UpdatedAt);
        Assert.False(todo.ClearCategory(Now.AddMinutes(4)));
        Assert.Equal(Now.AddMinutes(3), todo.UpdatedAt);
    }

    [Fact]
    public void SetRecurrencePairsRuleAndOccurrenceNumber()
    {
        var todo = CreateTodo();
        var ruleId = Guid.CreateVersion7();

        Assert.True(todo.SetRecurrence(ruleId, 0, Now.AddMinutes(1)));
        Assert.Equal(ruleId, todo.RecurrenceRuleId);
        Assert.Equal(0, todo.OccurrenceNumber);
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);
        Assert.False(todo.SetRecurrence(ruleId, 0, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(1), todo.UpdatedAt);

        Assert.True(todo.SetOccurrenceNumber(1, Now.AddMinutes(3)));
        Assert.Equal(1, todo.OccurrenceNumber);
        Assert.Equal(Now.AddMinutes(3), todo.UpdatedAt);
    }

    private static TodoItem CreateTodo() =>
        TodoItem.Create(OwnerId, "Valid title", null, TodoPriority.Medium, null, Now).Value;
}
