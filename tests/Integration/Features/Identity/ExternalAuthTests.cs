using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Identity;
using Api.Services.Identity;

using Integration.Fixtures;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Identity;

[Collection("Postgres")]
[Trait("Category", "ExternalAuth")]
public sealed class ExternalAuthTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private ExternalAuthFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        _factory = new ExternalAuthFactory(fixture.ConnectionString);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Unknown_provider_is_rejected()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/external/unknown/challenge");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("provider_unknown", problem!.Code);
    }

    [Fact]
    public async Task Challenge_redirects_and_callback_signs_in_and_links()
    {
        using HttpResponseMessage challenge = await _client.GetAsync("/api/v1/auth/external/test/challenge");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        string state = ExtractQuery(challenge.Headers.Location!.ToString(), "state");

        using HttpResponseMessage callback = await _client.GetAsync(
            $"/api/v1/auth/external/test/callback?code=good&state={Uri.EscapeDataString(state)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);

        using HttpResponseMessage me = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        string antiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage link = new(HttpMethod.Post, "/api/v1/me/external-logins/test/link");
        link.Headers.Add("X-XSRF-TOKEN", antiforgery);
        using HttpResponseMessage linkResponse = await _client.SendAsync(link);
        Assert.Equal(HttpStatusCode.Conflict, linkResponse.StatusCode);

        using HttpRequestMessage unlink = new(HttpMethod.Delete, "/api/v1/me/external-logins/test");
        unlink.Headers.Add("X-XSRF-TOKEN", antiforgery);
        using HttpResponseMessage unlinkResponse = await _client.SendAsync(unlink);
        Assert.Equal(HttpStatusCode.Conflict, unlinkResponse.StatusCode);
        var problem = await unlinkResponse.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("last_login_method", problem!.Code);
    }

    [Fact]
    public async Task Callback_with_invalid_state_is_rejected()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/external/test/callback?code=good&state=bad");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("state_invalid", problem!.Code);
    }

    private async Task<string> IssueAntiforgeryTokenAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private static string ExtractQuery(string url, string key)
    {
        int index = url.IndexOf($"{key}=", StringComparison.Ordinal);
        string rest = url[(index + key.Length + 1)..];
        int ampersand = rest.IndexOf('&');
        return Uri.UnescapeDataString(ampersand < 0 ? rest : rest[..ampersand]);
    }

    private sealed record AntiforgeryResponse(string Token);
    private sealed record Problem(string Code);

    private sealed class ExternalAuthFactory(string connectionString) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = connectionString
                }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IIdentityEmailSender, NoopIdentityEmailSender>();
                services.AddSingleton<IExternalAuthProvider, FakeProvider>();
            });
        }
    }

    private sealed class FakeProvider : IExternalAuthProvider
    {
        public string Name => "test";
        public bool IsConfigured => true;
        public string BuildChallengeUrl(string state, string redirectUri) =>
            $"https://fake.local/authorize?state={Uri.EscapeDataString(state)}";

        public Task<ExternalIdentity?> ExchangeAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(code == "good"
                ? new ExternalIdentity("test", "key-1", "external@example.com", true)
                : null);
    }

    private sealed class NoopIdentityEmailSender : IIdentityEmailSender
    {
        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
