using FluentEmail.Core;
using FluentEmail.Core.Interfaces;
using FluentEmail.Core.Models;

using Microsoft.Extensions.Logging;

namespace Api.Infrastructure.Notifications;

/// <summary>
/// Log-only FluentEmail sender used when no SMTP host is configured (tests and local runs without Papercut).
/// </summary>
public sealed class LoggingSender(ILogger<LoggingSender> logger) : ISender
{
    public Task<SendResponse> SendAsync(IFluentEmail email, CancellationToken? cancellationToken = null)
    {
        logger.LogInformation("Email delivery dispatched (log-only). Subject={Subject}", email.Data.Subject);
        return Task.FromResult(Response());
    }

    public SendResponse Send(IFluentEmail email, CancellationToken? cancellationToken = null)
    {
        logger.LogInformation("Email delivery dispatched (log-only). Subject={Subject}", email.Data.Subject);
        return Response();
    }

    private static SendResponse Response() => new()
    {
        MessageId = Guid.CreateVersion7().ToString()
    };
}
