using Api.Domain.Notifications;

namespace Api.Services.Notifications;

public interface INotificationWriter
{
    Task NotifyAsync(NotificationDraft draft, CancellationToken ct);
}

public sealed record NotificationRecipient(string? Email, string Locale);

public interface INotificationStore
{
    Task<bool> ExistsAsync(
        Guid recipientUserId,
        string sourceKey,
        NotificationCategory category,
        CancellationToken cancellationToken);

    Task<NotificationPreference?> FindPreferenceAsync(
        Guid userId,
        NotificationCategory category,
        CancellationToken cancellationToken);

    Task<NotificationRecipient?> FindRecipientAsync(
        Guid userId,
        CancellationToken cancellationToken);

    void Add(Notification notification);
}
