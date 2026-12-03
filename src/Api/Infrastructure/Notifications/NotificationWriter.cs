
using Api.Domain.Notifications;
using Api.Services.Notifications;

namespace Api.Infrastructure.Notifications;

public sealed class NotificationWriter(
    INotificationStore store,
    IEmailQueue emailQueue,
    TimeProvider timeProvider) : INotificationWriter
{
    public async Task NotifyAsync(NotificationDraft draft, CancellationToken ct)
    {
        if (draft.RecipientUserId == Guid.Empty)
        {
            return;
        }

        string sourceKey = Truncate(draft.SourceKey?.Trim(), 200);
        if (string.IsNullOrEmpty(sourceKey)
            || await store.ExistsAsync(draft.RecipientUserId, sourceKey, draft.Category, ct))
        {
            return;
        }

        NotificationPreference? preference =
            await store.FindPreferenceAsync(draft.RecipientUserId, draft.Category, ct);
        bool inAppEnabled = preference?.InAppEnabled ?? true;
        bool emailEnabled = preference?.EmailEnabled ?? true;
        if (NotificationCategoryRules.IsMandatory(draft.Category))
        {
            inAppEnabled = true;
            emailEnabled = true;
        }

        (string title, string body) = NotificationTextComposer.Compose(draft.TextKey, draft.Args);
        DateTimeOffset now = timeProvider.GetUtcNow();
        Notification? notification = null;
        if (inAppEnabled)
        {
            ErrorOr<Notification> created = Notification.Create(
                draft.RecipientUserId,
                draft.Category,
                title,
                body,
                draft.LinkPath,
                sourceKey,
                now);
            if (!created.IsError)
            {
                notification = created.Value;
                store.Add(notification);
            }
        }

        if (!emailEnabled)
        {
            return;
        }

        NotificationRecipient? recipient = await store.FindRecipientAsync(draft.RecipientUserId, ct);
        if (string.IsNullOrWhiteSpace(recipient?.Email))
        {
            return;
        }

        emailQueue.Enqueue(new EmailMessage(
            notification?.Id,
            draft.RecipientUserId,
            recipient.Email,
            draft.Category.ToString(),
            string.IsNullOrWhiteSpace(recipient.Locale) ? "en" : recipient.Locale,
            title));
    }

    private static string Truncate(string? value, int maxLength)
    {
        string trimmed = value?.Trim() ?? string.Empty;
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
