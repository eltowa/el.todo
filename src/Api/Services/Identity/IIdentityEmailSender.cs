namespace Api.Services.Identity;

public interface IIdentityEmailSender
{
    Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default);
    Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default);
    Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default);
}
