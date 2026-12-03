

namespace Api.Domain.Notifications;

public sealed class NotificationPreference
{
    private NotificationPreference() { }

    public Guid UserId { get; private set; }
    public NotificationCategory Category { get; private set; }
    public bool InAppEnabled { get; private set; }
    public bool EmailEnabled { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ErrorOr<NotificationPreference> Create(
        Guid userId,
        NotificationCategory category,
        bool inAppEnabled,
        bool emailEnabled,
        DateTimeOffset now)
    {
        if (userId == Guid.Empty)
            return
                Error.Validation("validation_failed", "A user is required.");
        if (!Enum.IsDefined(category))
            return
                Error.Validation("unknown_category", "Notification category is not known.");
        if (NotificationCategoryRules.IsMandatory(category) && (!inAppEnabled || !emailEnabled))
            return
                Error.Validation("mandatory_notification", "Mandatory notifications cannot be disabled.");

        return new NotificationPreference
        {
            UserId = userId,
            Category = category,
            InAppEnabled = inAppEnabled,
            EmailEnabled = emailEnabled,
            UpdatedAt = now
        };
    }

    public bool Update(bool inAppEnabled, bool emailEnabled, DateTimeOffset now)
    {
        if (NotificationCategoryRules.IsMandatory(Category) && (!inAppEnabled || !emailEnabled))
            throw new InvalidOperationException("mandatory_notification");

        if (InAppEnabled == inAppEnabled && EmailEnabled == emailEnabled) return false;
        InAppEnabled = inAppEnabled;
        EmailEnabled = emailEnabled;
        UpdatedAt = now;
        return true;
    }
}
