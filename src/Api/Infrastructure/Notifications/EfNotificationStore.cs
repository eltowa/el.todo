using Api.Domain.Notifications;
using Api.Infrastructure.Persistence;
using Api.Services.Notifications;

using Microsoft.EntityFrameworkCore;

namespace Api.Infrastructure.Notifications;

public sealed class EfNotificationStore(AppDbContext db) : INotificationStore
{
    public async Task<bool> ExistsAsync(
        Guid recipientUserId,
        string sourceKey,
        NotificationCategory category,
        CancellationToken cancellationToken)
    {
        if (db.Notifications.Local.Any(notification =>
                notification.RecipientUserId == recipientUserId
                && notification.SourceKey == sourceKey
                && notification.Category == category))
        {
            return true;
        }

        return await db.Notifications
            .AsNoTracking()
            .AnyAsync(
                notification => notification.RecipientUserId == recipientUserId
                    && notification.SourceKey == sourceKey
                    && notification.Category == category,
                cancellationToken);
    }

    public async Task<NotificationPreference?> FindPreferenceAsync(
        Guid userId,
        NotificationCategory category,
        CancellationToken cancellationToken) =>
        await db.NotificationPreferences
            .AsNoTracking()
            .SingleOrDefaultAsync(
                preference => preference.UserId == userId && preference.Category == category,
                cancellationToken);

    public async Task<NotificationRecipient?> FindRecipientAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        await db.Users
            .AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new NotificationRecipient(user.Email, user.Locale))
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(Notification notification) => db.Notifications.Add(notification);
}
