using Api.Domain.Notifications;
using Api.Infrastructure.Persistence;
using Api.Services.Notifications;

namespace Api.Infrastructure.Notifications;

public sealed class EmailQueue(AppDbContext db, TimeProvider timeProvider) : IEmailQueue
{
    public void Enqueue(EmailMessage message)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        db.EmailDeliveries.Add(EmailDelivery.Create(
            message.NotificationId,
            message.RecipientUserId,
            message.ToAddress,
            message.TemplateKey,
            message.Locale,
            message.Subject,
            message.ProtectedPayload,
            now,
            now));
    }
}
