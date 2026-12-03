using Api.Services.Notifications;

using Microsoft.Extensions.Logging;

namespace Api.Infrastructure.Notifications;

public sealed class LoggingEmailProvider(ILogger<LoggingEmailProvider> logger) : IEmailProvider
{
    public Task<string?> SendAsync(EmailMessage message, string idempotencyKey, CancellationToken cancellationToken)
    {
        logger.LogInformation("Email delivery dispatched. Template={TemplateKey}", message.TemplateKey);
        return Task.FromResult<string?>(Guid.CreateVersion7().ToString());
    }
}
