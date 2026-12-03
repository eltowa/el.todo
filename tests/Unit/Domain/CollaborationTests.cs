using Api.Domain.Collaboration;

using Xunit;

namespace Api.Unit.Domain;

public sealed class CollaborationTests
{
    private static readonly Guid UserId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly Guid OtherId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a12");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AssignmentRequiresTodoAndWorkspace()
    {
        Assert.Throws<InvalidOperationException>(() =>
            TodoAssignee.Create(Guid.Empty, Guid.CreateVersion7(), UserId, UserId, Now));
        Assert.Throws<InvalidOperationException>(() =>
            TodoAssignee.Create(Guid.CreateVersion7(), Guid.Empty, UserId, UserId, Now));
    }

    [Fact]
    public void UnassignIsIdempotentAndTracksActor()
    {
        var assignee = TodoAssignee.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, OtherId, Now);

        Assert.True(assignee.Unassign(OtherId, Now));
        Assert.Equal(Now, assignee.UnassignedAt);
        Assert.Equal(OtherId, assignee.UnassignedByUserId);
        Assert.False(assignee.Unassign(OtherId, Now.AddMinutes(1)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void CommentRejectsEmptyBody(string body)
    {
        var result = TodoComment.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, body, null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CommentRejectsBodyOverFiveThousandCharacters()
    {
        var result = TodoComment.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, new string('x', 5001), null, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void CommentRejectsMoreThanTwentyMentions()
    {
        var mentions = Enumerable.Range(0, 21).Select(_ => Guid.CreateVersion7()).ToArray();

        var result = TodoComment.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, "Hello", mentions, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("invalid_mention", result.FirstError.Code);
    }

    [Fact]
    public void CommentDeduplicatesMentionsAndTrimsBody()
    {
        var mention = Guid.CreateVersion7();

        var result = TodoComment.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, "  Hello  ", [mention, mention], Now);

        Assert.True(result.IsSuccess);
        Assert.Equal("Hello", result.Value.Body);
        Assert.Single(result.Value.MentionedUserIds);
        Assert.Equal(mention, result.Value.MentionedUserIds[0]);
    }

    [Fact]
    public void CommentEditStoresRevisionAndSoftDeleteIsIdempotent()
    {
        var comment = TodoComment.Create(
            Guid.CreateVersion7(), Guid.CreateVersion7(), UserId, "Original", null, Now).Value;

        Assert.True(comment.Edit("Changed", [OtherId], Now.AddMinutes(1)));
        Assert.Equal("Changed", comment.Body);
        Assert.Equal(Now.AddMinutes(1), comment.EditedAt);
        Assert.Single(comment.MentionedUserIds);

        Assert.True(comment.SoftDelete(UserId, Now.AddMinutes(2)));
        Assert.Equal(Now.AddMinutes(2), comment.DeletedAt);
        Assert.Equal(UserId, comment.DeletedByUserId);
        Assert.False(comment.SoftDelete(UserId, Now.AddMinutes(3)));

        var revision = TodoCommentRevision.Create(comment.Id, "Original", Now.AddMinutes(1));
        Assert.Equal(comment.Id, revision.CommentId);
        Assert.Equal("Original", revision.Body);
    }

    [Fact]
    public void WatcherAndActivityFactoriesRequireCoreIds()
    {
        Assert.Throws<InvalidOperationException>(() => TodoWatcher.Create(Guid.Empty, UserId, Now));
        Assert.Throws<InvalidOperationException>(() => TodoWatcher.Create(Guid.CreateVersion7(), Guid.Empty, Now));
        Assert.Throws<InvalidOperationException>(() =>
            TodoActivity.Create(Guid.Empty, null, UserId, ActivityType.TodoCreated, null, Now));

        var watcher = TodoWatcher.Create(Guid.CreateVersion7(), UserId, Now);
        Assert.Equal(UserId, watcher.UserId);

        var activity = TodoActivity.Create(Guid.CreateVersion7(), null, UserId, ActivityType.TodoCreated, "{}", Now);
        Assert.Equal(ActivityType.TodoCreated, activity.ActivityType);
        Assert.Equal("{}", activity.Data);
    }
}
