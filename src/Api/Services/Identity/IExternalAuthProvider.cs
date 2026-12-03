namespace Api.Services.Identity;

public sealed record ExternalIdentity(string Provider, string ProviderKey, string? Email, bool EmailVerified);

public interface IExternalAuthProvider
{
    string Name { get; }
    bool IsConfigured { get; }
    string BuildChallengeUrl(string state, string redirectUri);
    Task<ExternalIdentity?> ExchangeAsync(string code, CancellationToken cancellationToken);
}
