using Api.Services.Notifications;

using FluentEmail.Core;
using FluentEmail.Core.Defaults;
using FluentEmail.Core.Interfaces;
using FluentEmail.Core.Models;

namespace Api.Infrastructure.Notifications;

public sealed class FluentEmailProvider(
    ISender sender,
    EmailOptions options,
    EmailTemplateRenderer renderer) : IEmailProvider
{
    public async Task<string?> SendAsync(EmailMessage message, string idempotencyKey, CancellationToken cancellationToken)
    {
        (string subject, string body) = renderer.Render(message);

        IFluentEmail email = new Email(new ReplaceRenderer(), sender)
            .SetFrom(options.FromAddress, options.FromName)
            .To(message.ToAddress)
            .Subject(subject)
            .Body(body, isHtml: true);
        email.Header("X-Idempotency-Key", idempotencyKey);

        SendResponse response = await email.SendAsync(cancellationToken);
        if (!response.Successful)
            throw new InvalidOperationException(string.Join("; ", response.ErrorMessages));

        return response.MessageId;
    }
}
