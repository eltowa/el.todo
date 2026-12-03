using System.Net;
using System.Text;

using Api.Services.Notifications;

namespace Api.Infrastructure.Notifications;

public sealed class EmailTemplateRenderer(EmailOptions options)
{
    public (string Subject, string Body) Render(EmailMessage message)
    {
        string token = message.ProtectedPayload is { Length: > 0 }
            ? Encoding.UTF8.GetString(message.ProtectedPayload)
            : string.Empty;

        string encoded = WebUtility.UrlEncode(token);
        return message.TemplateKey switch
        {
            "WorkspaceInvitation" => (
                "You have been invited to a workspace",
                $"<p>You have been invited to join a workspace.</p>"
                + $"<p><a href=\"{options.SpaBaseUrl}/invitations/accept#token={encoded}\">Accept the invitation</a></p>"),
            "EmailConfirmation" => (
                "Confirm your email address",
                $"<p>Confirm your email address to activate your account.</p>"
                + $"<p><a href=\"{options.SpaBaseUrl}/confirm-email#token={encoded}\">Confirm email</a></p>"),
            "PasswordReset" => (
                "Reset your password",
                $"<p>Use the link below to reset your password.</p>"
                + $"<p><a href=\"{options.SpaBaseUrl}/reset-password#token={encoded}\">Reset password</a></p>"),
            "EmailChange" => (
                "Confirm your new email address",
                $"<p>Confirm the new email address for your account.</p>"
                + $"<p><a href=\"{options.SpaBaseUrl}/confirm-email-change#token={encoded}\">Confirm email change</a></p>"),
            "SecurityAlert" => (
                "Security alert",
                $"<p>{WebUtility.HtmlEncode(message.Subject)}</p>"),
            _ => (
                string.IsNullOrWhiteSpace(message.Subject) ? "Notification" : message.Subject,
                $"<p>{WebUtility.HtmlEncode(message.Subject)}</p>")
        };
    }
}
