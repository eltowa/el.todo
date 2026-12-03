using System.Text.Json;

using Api.Services.Identity;

namespace Api.Infrastructure.Identity;

public sealed class E2EFileIdentityEmailSender(string path) : IIdentityEmailSender
{
    private static readonly SemaphoreSlim WriteLock = new(1, 1);

    public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default) =>
        WriteAsync("confirmation", email, token, cancellationToken);

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) =>
        WriteAsync("passwordReset", email, token, cancellationToken);

    public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default) =>
        WriteAsync("emailChange", email, token, cancellationToken);

    private async Task WriteAsync(string type, string email, string token, CancellationToken cancellationToken)
    {
        await WriteLock.WaitAsync(cancellationToken);
        try
        {
            string record = JsonSerializer.Serialize(new { type, email, token }) + Environment.NewLine;
            await File.AppendAllTextAsync(path, record, cancellationToken);
        }
        finally
        {
            WriteLock.Release();
        }
    }
}
