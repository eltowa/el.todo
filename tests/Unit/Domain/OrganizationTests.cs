using Api.Domain.Organization;
using Api.Domain.Todos;

using Xunit;

namespace Api.Unit.Domain;

public sealed class OrganizationTests
{
    private static readonly Guid OwnerId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly Guid WorkspaceId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a12");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CategoryRejectsEmptyName(string name)
    {
        var result = Category.CreatePersonal(OwnerId, name, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CategoryRejectsNameOverFiftyCharacters()
    {
        var result = Category.CreatePersonal(OwnerId, new string('x', 51), null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    [InlineData("#1234567")]
    public void CategoryRejectsInvalidColor(string color)
    {
        var result = Category.CreatePersonal(OwnerId, "Work", color, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CategoryAcceptsUppercaseHexColorAndTrimsName()
    {
        var result = Category.CreatePersonal(OwnerId, "  Work  ", "#A1B2C3", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Work", result.Value.Name);
        Assert.Equal("#A1B2C3", result.Value.Color);
        Assert.Equal(OrganizationScope.Personal, result.Value.Scope);
        Assert.Equal(OwnerId, result.Value.OwnerUserId);
        Assert.Null(result.Value.WorkspaceId);
    }

    [Fact]
    public void WorkspaceCategoryHasWorkspaceScopeAndNoOwner()
    {
        var result = Category.CreateWorkspace(WorkspaceId, "Team", null, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(OrganizationScope.Workspace, result.Value.Scope);
        Assert.Equal(WorkspaceId, result.Value.WorkspaceId);
        Assert.Null(result.Value.OwnerUserId);
    }

    [Fact]
    public void CategorySoftDeleteIsIdempotent()
    {
        var category = Category.CreatePersonal(OwnerId, "Work", null, Now).Value;

        Assert.True(category.SoftDelete(Now));
        Assert.Equal(Now, category.DeletedAt);
        Assert.False(category.SoftDelete(Now.AddMinutes(1)));
    }

    [Fact]
    public void TagHasSameNameAndColorRules()
    {
        Assert.False(Tag.CreatePersonal(OwnerId, "", null, Now).IsSuccess);
        Assert.False(Tag.CreatePersonal(OwnerId, new string('x', 51), null, Now).IsSuccess);
        Assert.False(Tag.CreatePersonal(OwnerId, "Tag", "#12345", Now).IsSuccess);

        var tag = Tag.CreateWorkspace(WorkspaceId, "  Urgent  ", "#00ff00", Now);
        Assert.True(tag.IsSuccess);
        Assert.Equal("Urgent", tag.Value.Name);
        Assert.Equal("#00ff00", tag.Value.Color);
        Assert.Equal(OrganizationScope.Workspace, tag.Value.Scope);
    }

    [Fact]
    public void SubtaskRejectsInvalidTitleAndNegativeOrder()
    {
        var todoId = Guid.CreateVersion7();

        Assert.False(Subtask.Create(todoId, "", 0, Now).IsSuccess);
        Assert.False(Subtask.Create(todoId, new string('x', 201), 0, Now).IsSuccess);
        Assert.False(Subtask.Create(todoId, "Step", -1, Now).IsSuccess);
    }

    [Fact]
    public void SubtaskCompletionPairsTimestampAndIsIdempotent()
    {
        var subtask = Subtask.Create(Guid.CreateVersion7(), "Step", 1024, Now).Value;

        Assert.True(subtask.Complete(Now));
        Assert.True(subtask.IsCompleted);
        Assert.Equal(Now, subtask.CompletedAt);
        Assert.False(subtask.Complete(Now.AddMinutes(1)));

        Assert.True(subtask.Reopen(Now.AddMinutes(2)));
        Assert.False(subtask.IsCompleted);
        Assert.Null(subtask.CompletedAt);
        Assert.False(subtask.Reopen(Now.AddMinutes(3)));
    }

    [Fact]
    public void TodoTagRequiresTodoAndTag()
    {
        Assert.Throws<InvalidOperationException>(() =>
            TodoTag.Create(Guid.Empty, Guid.CreateVersion7(), OwnerId, Now));
        Assert.Throws<InvalidOperationException>(() =>
            TodoTag.Create(Guid.CreateVersion7(), Guid.Empty, OwnerId, Now));
    }
}
