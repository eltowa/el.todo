using Api.Services.Identity;

using Microsoft.Extensions.Logging;

namespace Api.Infrastructure.Identity;

public sealed class LoggingIdentityEmailSender(ILogger<LoggingIdentityEmailSender> logger) : IIdentityEmailSender
{
    public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Identity confirmation email queued.");
        return Task.CompletedTask;
    }

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Identity password reset email queued.");
        return Task.CompletedTask;
    }

    public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Identity email change confirmation queued.");
        return Task.CompletedTask;
    }
}
