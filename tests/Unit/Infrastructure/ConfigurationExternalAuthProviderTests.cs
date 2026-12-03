using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Identity;
using Api.Services.Identity;

using Xunit;

namespace Unit.Infrastructure;

public sealed class ConfigurationExternalAuthProviderTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private static ExternalAuthProviderOptions Options() => new()
    {
        ClientId = "client",
        ClientSecret = "secret",
        AuthorizeUrl = "https://provider.example/authorize",
        TokenUrl = "https://provider.example/token",
        UserInfoUrl = "https://provider.example/userinfo",
        RedirectUri = "https://app.example/callback",
    };

    private static ConfigurationExternalAuthProvider Provider(Func<HttpRequestMessage, HttpResponseMessage> responder, ExternalAuthProviderOptions? options = null)
        => new("google", options ?? Options(), new HttpClient(new StubHandler(responder)));

    [Fact]
    public void IsConfigured_requires_client_id_and_urls()
    {
        Assert.True(Provider(_ => new HttpResponseMessage(HttpStatusCode.OK)).IsConfigured);
        Assert.False(Provider(_ => new HttpResponseMessage(HttpStatusCode.OK), new ExternalAuthProviderOptions()).IsConfigured);
    }

    [Fact]
    public void BuildChallengeUrl_escapes_parameters()
    {
        string url = Provider(_ => new HttpResponseMessage(HttpStatusCode.OK)).BuildChallengeUrl("state value", "https://app.example/cb");
        Assert.StartsWith("https://provider.example/authorize?", url);
        Assert.Contains("client_id=client", url);
        Assert.Contains("state=state%20value", url);
        Assert.Contains("response_type=code", url);
    }

    [Fact]
    public async Task Exchange_returns_null_when_token_endpoint_fails()
    {
        var provider = Provider(_ => new HttpResponseMessage(HttpStatusCode.BadRequest));
        Assert.Null(await provider.ExchangeAsync("code", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Exchange_returns_null_without_access_token()
    {
        var provider = Provider(request => request.RequestUri!.AbsolutePath.EndsWith("/token")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { error = "invalid" }) }
            : new HttpResponseMessage(HttpStatusCode.OK));
        Assert.Null(await provider.ExchangeAsync("code", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Exchange_returns_null_when_userinfo_fails()
    {
        var provider = Provider(request => request.RequestUri!.AbsolutePath.EndsWith("/token")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc" }) }
            : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        Assert.Null(await provider.ExchangeAsync("code", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Exchange_returns_null_without_subject()
    {
        var provider = Provider(request => request.RequestUri!.AbsolutePath.EndsWith("/token")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc" }) }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { email = "a@example.com" }) });
        Assert.Null(await provider.ExchangeAsync("code", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Exchange_returns_the_identity()
    {
        var provider = Provider(request => request.RequestUri!.AbsolutePath.EndsWith("/token")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc" }) }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { sub = "user-1", email = "a@example.com" }) });

        ExternalIdentity? identity = await provider.ExchangeAsync("code", TestContext.Current.CancellationToken);
        Assert.NotNull(identity);
        Assert.Equal("google", identity!.Provider);
        Assert.Equal("user-1", identity.ProviderKey);
        Assert.Equal("a@example.com", identity.Email);
    }

    [Fact]
    public async Task Exchange_accepts_id_as_subject_without_email()
    {
        var provider = Provider(request => request.RequestUri!.AbsolutePath.EndsWith("/token")
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { access_token = "abc" }) }
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { id = "user-2" }) });

        ExternalIdentity? identity = await provider.ExchangeAsync("code", TestContext.Current.CancellationToken);
        Assert.NotNull(identity);
        Assert.Equal("user-2", identity!.ProviderKey);
        Assert.Null(identity.Email);
    }
}
