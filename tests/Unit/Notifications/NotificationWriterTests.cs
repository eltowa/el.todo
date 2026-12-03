using Api.Domain.Notifications;
using Api.Infrastructure.Notifications;
using Api.Services.Notifications;

using Xunit;

namespace Unit.Notifications;

public sealed class NotificationWriterTests
{
    private static readonly Guid RecipientId = Guid.Parse("0199a7de-8db7-7e4f-ae13-1f0c6e3a1a21");
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Defaults_enable_in_app_and_email_when_no_preference_row_exists()
    {
        var store = new FakeStore();
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(Draft(), TestContext.Current.CancellationToken);

        Notification notification = Assert.Single(store.Added);
        Assert.Equal(RecipientId, notification.RecipientUserId);
        Assert.Equal(NotificationCategory.TaskAssigned, notification.Category);
        Assert.Equal("Task Write docs", notification.Title);
        Assert.Equal("Task Write docs", notification.Body);
        Assert.Equal("/todos/1", notification.LinkPath);
        Assert.Equal("assign:1", notification.SourceKey);
        Assert.Equal(Now, notification.CreatedAt);

        EmailMessage message = Assert.Single(email.Messages);
        Assert.Equal(RecipientId, message.RecipientUserId);
        Assert.Equal(notification.Id, message.NotificationId);
        Assert.Equal("user@example.com", message.ToAddress);
        Assert.Equal("en", message.Locale);
        Assert.Equal("Task Write docs", message.Subject);
        Assert.Equal("TaskAssigned", message.TemplateKey);
    }

    [Fact]
    public async Task In_app_disabled_still_enqueues_email()
    {
        var store = new FakeStore
        {
            Preference = Preference(NotificationCategory.TaskAssigned, inApp: false, email: true)
        };
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(Draft(), TestContext.Current.CancellationToken);

        Assert.Empty(store.Added);
        EmailMessage message = Assert.Single(email.Messages);
        Assert.Null(message.NotificationId);
    }

    [Fact]
    public async Task Email_disabled_still_adds_the_in_app_notification()
    {
        var store = new FakeStore
        {
            Preference = Preference(NotificationCategory.TaskAssigned, inApp: true, email: false)
        };
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(Draft(), TestContext.Current.CancellationToken);

        Assert.Single(store.Added);
        Assert.Empty(email.Messages);
    }

    [Fact]
    public async Task Mandatory_category_bypasses_preferences()
    {
        var store = new FakeStore
        {
            Preference = Preference(NotificationCategory.TaskAssigned, inApp: false, email: false)
        };
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(
            Draft(NotificationCategory.SecurityAlert),
            TestContext.Current.CancellationToken);

        Assert.Single(store.Added);
        Assert.Single(email.Messages);
    }

    [Fact]
    public async Task Duplicate_source_key_and_category_adds_nothing()
    {
        var store = new FakeStore { Exists = true };
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(Draft(), TestContext.Current.CancellationToken);

        Assert.Empty(store.Added);
        Assert.Empty(email.Messages);
    }

    [Fact]
    public async Task Missing_recipient_email_still_adds_in_app_notification()
    {
        var store = new FakeStore { Recipient = new NotificationRecipient(null, "en") };
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(Draft(), TestContext.Current.CancellationToken);

        Assert.Single(store.Added);
        Assert.Empty(email.Messages);
    }

    [Fact]
    public async Task Text_key_placeholders_are_rendered_with_arguments()
    {
        var store = new FakeStore();
        var email = new FakeEmailQueue();
        var writer = new NotificationWriter(store, email, new TestTimeProvider(Now));

        await writer.NotifyAsync(
            new NotificationDraft(
                RecipientId,
                NotificationCategory.TaskAssigned,
                "Assigned: {title} to {name}",
                new Dictionary<string, string> { ["title"] = "Write docs", ["name"] = "Ada" },
                "/todos/1",
                "assign:1"),
            TestContext.Current.CancellationToken);

        Notification notification = Assert.Single(store.Added);
        Assert.Equal("Assigned: Write docs to Ada", notification.Title);
        Assert.Equal("Assigned: Write docs to Ada", notification.Body);
    }

    private static NotificationDraft Draft(NotificationCategory category = NotificationCategory.TaskAssigned) =>
        new(
            RecipientId,
            category,
            "Task {title}",
            new Dictionary<string, string> { ["title"] = "Write docs" },
            "/todos/1",
            "assign:1");

    private static NotificationPreference Preference(
        NotificationCategory category,
        bool inApp,
        bool email) =>
        NotificationPreference.Create(RecipientId, category, inApp, email, Now).Value;

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeEmailQueue : IEmailQueue
    {
        public List<EmailMessage> Messages { get; } = [];

        public void Enqueue(EmailMessage message) => Messages.Add(message);
    }

    private sealed class FakeStore : INotificationStore
    {
        public List<Notification> Added { get; } = [];
        public bool Exists { get; set; }
        public NotificationPreference? Preference { get; set; }
        public NotificationRecipient? Recipient { get; set; } = new("user@example.com", "en");

        public Task<bool> ExistsAsync(
            Guid recipientUserId,
            string sourceKey,
            NotificationCategory category,
            CancellationToken cancellationToken) =>
            Task.FromResult(Exists);

        public Task<NotificationPreference?> FindPreferenceAsync(
            Guid userId,
            NotificationCategory category,
            CancellationToken cancellationToken) =>
            Task.FromResult(Preference);

        public Task<NotificationRecipient?> FindRecipientAsync(
            Guid userId,
            CancellationToken cancellationToken) =>
            Task.FromResult(Recipient);

        public void Add(Notification notification) => Added.Add(notification);
    }
}
