using Api.Domain.Notifications;

using Xunit;

namespace Api.Unit.Domain;

public sealed class NotificationTests
{
    private static readonly Guid UserId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a11");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NotificationRequiresSourceKey(string? sourceKey)
    {
        var result = Notification.Create(
            UserId, NotificationCategory.TaskAssigned, "Assigned", "A task was assigned.", "/todos/1", sourceKey, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Fact]
    public void NotificationRequiresTitleAndBody()
    {
        Assert.False(Notification.Create(
            UserId, NotificationCategory.TaskAssigned, "", "Body", null, "assign:1", Now).IsSuccess);
        Assert.False(Notification.Create(
            UserId, NotificationCategory.TaskAssigned, "Title", "  ", null, "assign:1", Now).IsSuccess);
    }

    [Fact]
    public void NotificationKeepsDedupeDimensionValues()
    {
        var result = Notification.Create(
            UserId, NotificationCategory.CommentAdded, "Comment", "A comment was added.", "/todos/1", "  comment:123  ", Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(UserId, result.Value.RecipientUserId);
        Assert.Equal(NotificationCategory.CommentAdded, result.Value.Category);
        Assert.Equal("comment:123", result.Value.SourceKey);
        Assert.False(result.Value.IsRead);
        Assert.Null(result.Value.ReadAt);
    }

    [Fact]
    public void MarkReadIsIdempotentAndPairsTimestamp()
    {
        var notification = Notification.Create(
            UserId, NotificationCategory.Mention, "Mention", "You were mentioned.", null, "comment:123", Now).Value;

        Assert.True(notification.MarkRead(Now));
        Assert.True(notification.IsRead);
        Assert.Equal(Now, notification.ReadAt);
        Assert.False(notification.MarkRead(Now.AddMinutes(1)));
    }

    [Fact]
    public void MandatoryCategoriesAreIdentified()
    {
        Assert.True(NotificationCategoryRules.IsMandatory(NotificationCategory.SecurityAlert));
        Assert.True(NotificationCategoryRules.IsMandatory(NotificationCategory.WorkspaceInvitation));
        Assert.False(NotificationCategoryRules.IsMandatory(NotificationCategory.TaskAssigned));
    }

    [Fact]
    public void PreferenceCannotDisableMandatoryCategory()
    {
        var result = NotificationPreference.Create(
            UserId, NotificationCategory.SecurityAlert, inAppEnabled: false, emailEnabled: false, Now);

        Assert.False(result.IsSuccess);
        Assert.Equal("mandatory_notification", result.FirstError.Code);
    }

    [Fact]
    public void EmailDeliveryStartsQueued()
    {
        var delivery = EmailDelivery.Create(
            null,
            UserId,
            "person@example.com",
            "workspace-invitation",
            "en",
            "You have been invited",
            null,
            Now,
            Now);

        Assert.Equal(EmailDeliveryStatus.Queued, delivery.Status);
        Assert.Equal(0, delivery.AttemptCount);
        Assert.Equal(Now, delivery.NextAttemptAt);
        Assert.Null(delivery.SentAt);
        Assert.Null(delivery.CompletedAt);
    }

    [Fact]
    public void IdempotencyKeyRequiresAllShapeValues()
    {
        Assert.Throws<InvalidOperationException>(() =>
            IdempotencyKey.Create("", UserId, "POST /workspaces", 201, null, Now));
        Assert.Throws<InvalidOperationException>(() =>
            IdempotencyKey.Create("key", Guid.Empty, "POST /workspaces", 201, null, Now));
        Assert.Throws<InvalidOperationException>(() =>
            IdempotencyKey.Create("key", UserId, " ", 201, null, Now));

        var key = IdempotencyKey.Create("key", UserId, "POST /workspaces", 201, "{}", Now);
        Assert.Equal("key", key.Key);
        Assert.Equal("POST /workspaces", key.Route);
    }
}
