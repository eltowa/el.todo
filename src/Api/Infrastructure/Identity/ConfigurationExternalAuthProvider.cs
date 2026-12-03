using System.Text.Json;

using Api.Services.Identity;

namespace Api.Infrastructure.Identity;

public sealed class ConfigurationExternalAuthProvider : IExternalAuthProvider
{
    private readonly HttpClient _httpClient;

    public ConfigurationExternalAuthProvider(string name, ExternalAuthProviderOptions options, HttpClient httpClient)
    {
        Name = name;
        Options = options;
        _httpClient = httpClient;
    }

    public string Name { get; }
    public ExternalAuthProviderOptions Options { get; }
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Options.ClientId)
        && !string.IsNullOrWhiteSpace(Options.AuthorizeUrl)
        && !string.IsNullOrWhiteSpace(Options.TokenUrl);

    public string BuildChallengeUrl(string state, string redirectUri)
    {
        string query = $"?client_id={Uri.EscapeDataString(Options.ClientId)}"
            + $"&response_type=code"
            + $"&scope={Uri.EscapeDataString(Options.Scope)}"
            + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}"
            + $"&state={Uri.EscapeDataString(state)}";
        return Options.AuthorizeUrl + query;
    }

    public async Task<ExternalIdentity?> ExchangeAsync(string code, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = Options.ClientId,
            ["client_secret"] = Options.ClientSecret,
            ["redirect_uri"] = Options.RedirectUri
        });
        using HttpResponseMessage tokenResponse = await _httpClient.PostAsync(Options.TokenUrl, form, cancellationToken);
        if (!tokenResponse.IsSuccessStatusCode) return null;

        using JsonDocument token = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(cancellationToken));
        if (!token.RootElement.TryGetProperty("access_token", out JsonElement accessToken)) return null;

        using var request = new HttpRequestMessage(HttpMethod.Get, Options.UserInfoUrl);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken.GetString());
        using HttpResponseMessage userInfoResponse = await _httpClient.SendAsync(request, cancellationToken);
        if (!userInfoResponse.IsSuccessStatusCode) return null;

        using JsonDocument userInfo = JsonDocument.Parse(await userInfoResponse.Content.ReadAsStringAsync(cancellationToken));
        string? subject = Get(userInfo.RootElement, "sub") ?? Get(userInfo.RootElement, "id");
        if (string.IsNullOrWhiteSpace(subject)) return null;
        string? email = Get(userInfo.RootElement, "email");
        return new ExternalIdentity(Name, subject, email, email is not null);
    }

    private static string? Get(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value) ? value.GetString() : null;
}

public sealed class ExternalAuthProviderOptions
{
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string AuthorizeUrl { get; set; } = string.Empty;
    public string TokenUrl { get; set; } = string.Empty;
    public string UserInfoUrl { get; set; } = string.Empty;
    public string Scope { get; set; } = "openid email profile";
    public string RedirectUri { get; set; } = string.Empty;
}
