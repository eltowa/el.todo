namespace Api.Services.Notifications;

public interface IEmailProvider
{
    Task<string?> SendAsync(EmailMessage message, string idempotencyKey, CancellationToken cancellationToken);
}
