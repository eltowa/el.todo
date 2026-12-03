using System.Text;

using Api.Services.Identity;
using Api.Services.Notifications;

namespace Api.Infrastructure.Notifications;

/// <summary>
/// Sends Identity transactional emails (confirmation, password reset, email change) through FluentEmail.
/// </summary>
public sealed class FluentIdentityEmailSender(IEmailProvider provider) : IIdentityEmailSender
{
    public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default) =>
        SendAsync(email, "EmailConfirmation", "Confirm your email address", token, cancellationToken);

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) =>
        SendAsync(email, "PasswordReset", "Reset your password", token, cancellationToken);

    public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default) =>
        SendAsync(email, "EmailChange", "Confirm your new email address", token, cancellationToken);

    private Task SendAsync(string email, string templateKey, string subject, string token, CancellationToken cancellationToken) =>
        provider.SendAsync(
            new EmailMessage(null, null, email, templateKey, "en", subject, Encoding.UTF8.GetBytes(token)),
            Guid.CreateVersion7().ToString(),
            cancellationToken);
}
