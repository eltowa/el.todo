namespace Api.Services.Notifications;

public sealed record EmailMessage(
    Guid? NotificationId,
    Guid? RecipientUserId,
    string ToAddress,
    string TemplateKey,
    string Locale,
    string Subject,
    byte[]? ProtectedPayload = null);

public interface IEmailQueue
{
    void Enqueue(EmailMessage message);
}
