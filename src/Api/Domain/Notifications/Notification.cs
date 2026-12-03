

namespace Api.Domain.Notifications;

public sealed class Notification
{
    private Notification() { }

    public Guid Id { get; private set; }
    public Guid RecipientUserId { get; private set; }
    public NotificationCategory Category { get; private set; }
    public string Title { get; private set; } = default!;
    public string Body { get; private set; } = default!;
    public string? LinkPath { get; private set; }
    public string Data { get; private set; } = "{}";
    public string SourceKey { get; private set; } = default!;
    public bool IsRead { get; private set; }
    public DateTimeOffset? ReadAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static ErrorOr<Notification> Create(
        Guid recipientUserId,
        NotificationCategory category,
        string? title,
        string? body,
        string? linkPath,
        string? sourceKey,
        DateTimeOffset now)
    {
        if (recipientUserId == Guid.Empty)
            return Invalid("A recipient is required.");
        if (!Enum.IsDefined(category))
            return
                Error.Validation("unknown_category", "Notification category is not known.");

        var trimmedTitle = title?.Trim();
        if (string.IsNullOrEmpty(trimmedTitle) || trimmedTitle.Length > 200)
            return Invalid("Title must contain 1 to 200 characters.");

        var trimmedBody = body?.Trim();
        if (string.IsNullOrEmpty(trimmedBody) || trimmedBody.Length > 2000)
            return Invalid("Body must contain 1 to 2,000 characters.");

        var trimmedSourceKey = sourceKey?.Trim();
        if (string.IsNullOrEmpty(trimmedSourceKey) || trimmedSourceKey.Length > 200)
            return Invalid("Source key must contain 1 to 200 characters.");

        return new Notification
        {
            Id = Guid.CreateVersion7(),
            RecipientUserId = recipientUserId,
            Category = category,
            Title = trimmedTitle,
            Body = trimmedBody,
            LinkPath = linkPath,
            SourceKey = trimmedSourceKey,
            CreatedAt = now
        };
    }

    public bool MarkRead(DateTimeOffset now)
    {
        if (IsRead) return false;
        IsRead = true;
        ReadAt = now;
        return true;
    }

    private static Error Invalid(string detail) => Error.Validation("validation_failed", detail);
}
