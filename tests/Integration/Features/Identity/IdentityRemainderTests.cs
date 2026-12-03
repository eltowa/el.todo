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
[Trait("Category", "IdentityRemainder")]
public sealed class IdentityRemainderTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private IdentityApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        _factory = new IdentityApiFactory(fixture.ConnectionString);
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true
        });
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Resend_confirmation_is_always_accepted_and_issues_a_new_token()
    {
        using HttpResponseMessage unknown = await _client.PostAsJsonAsync(
            "/api/v1/auth/resend-confirmation", new { email = "nobody@example.com" });
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);

        await RegisterAsync("resend@example.com", "Strong Password 123");
        using HttpResponseMessage known = await _client.PostAsJsonAsync(
            "/api/v1/auth/resend-confirmation", new { email = "resend@example.com" });
        Assert.Equal(HttpStatusCode.Accepted, known.StatusCode);

        string token = _factory.EmailSender.ConfirmationTokenFor("resend@example.com");
        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [Fact]
    public async Task Profile_and_preferences_update_and_validate_time_zone()
    {
        await RegisterConfirmLoginAsync("profile@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage profile = Patch("/api/v1/me/profile", token);
        profile.Content = JsonContent.Create(new { displayName = "Renamed", timeZoneId = "Europe/London", locale = "en-GB" });
        using HttpResponseMessage updated = await _client.SendAsync(profile);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        string json = await updated.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Renamed", json);
        Assert.Contains("Europe/London", json);

        using HttpRequestMessage invalidZone = Patch("/api/v1/me/preferences", token);
        invalidZone.Content = JsonContent.Create(new { timeZoneId = "Not/AZone" });
        using HttpResponseMessage invalid = await _client.SendAsync(invalidZone);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("invalid_time_zone", problem!.Code);

        using HttpResponseMessage profileRead = await _client.GetAsync("/api/v1/me/profile");
        Assert.Equal(HttpStatusCode.OK, profileRead.StatusCode);
    }

    [Fact]
    public async Task Change_email_requires_password_and_confirms_the_new_address()
    {
        await RegisterConfirmLoginAsync("email-change@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage wrongPassword = Post("/api/v1/me/email/change", token);
        wrongPassword.Content = JsonContent.Create(new { newEmail = "new@example.com", password = "wrong" });
        using HttpResponseMessage rejected = await _client.SendAsync(wrongPassword);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        using HttpRequestMessage change = Post("/api/v1/me/email/change", token);
        change.Content = JsonContent.Create(new { newEmail = "new@example.com", password = "Strong Password 123" });
        using HttpResponseMessage accepted = await _client.SendAsync(change);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);

        string changeToken = _factory.EmailSender.EmailChangeTokenFor("new@example.com");
        using HttpRequestMessage confirm = Post("/api/v1/me/email/confirm", token);
        confirm.Content = JsonContent.Create(new { newEmail = "new@example.com", token = changeToken });
        using HttpResponseMessage confirmed = await _client.SendAsync(confirm);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage profile = await _client.GetAsync("/api/v1/me/profile");
        string json = await profile.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("new@example.com", json);
    }

    [Fact]
    public async Task Sessions_are_listed_and_can_be_revoked()
    {
        await RegisterConfirmLoginAsync("sessions@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage list = await _client.GetAsync("/api/v1/me/sessions");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        string json = await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"isCurrent\":true", json);
        Guid sessionId = ExtractSessionId(json);

        using HttpRequestMessage revoke = new(HttpMethod.Delete, $"/api/v1/me/sessions/{sessionId}");
        revoke.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage revoked = await _client.SendAsync(revoke);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);

        using HttpResponseMessage me = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Fact]
    public async Task Delete_account_requires_confirmation_and_blocks_further_login()
    {
        await RegisterConfirmLoginAsync("delete-me@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage mismatch = new(HttpMethod.Delete, "/api/v1/me");
        mismatch.Headers.Add("X-XSRF-TOKEN", token);
        mismatch.Content = JsonContent.Create(new { password = "Strong Password 123", confirmation = "wrong" });
        using HttpResponseMessage rejected = await _client.SendAsync(mismatch);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);

        using HttpRequestMessage delete = new(HttpMethod.Delete, "/api/v1/me");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        delete.Content = JsonContent.Create(new { password = "Strong Password 123", confirmation = "delete-me@example.com" });
        using HttpResponseMessage accepted = await _client.SendAsync(delete);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);

        using HttpResponseMessage login = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "delete-me@example.com", password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Mfa_can_be_setup_enabled_and_disabled()
    {
        await RegisterConfirmLoginAsync("mfa@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage setup = Post("/api/v1/me/mfa/setup", token);
        setup.Content = JsonContent.Create(new { password = "Strong Password 123" });
        using HttpResponseMessage setupResponse = await _client.SendAsync(setup);
        Assert.Equal(HttpStatusCode.OK, setupResponse.StatusCode);
        var setupBody = await setupResponse.Content.ReadFromJsonAsync<MfaSetupResponse>(TestContext.Current.CancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(setupBody!.SharedKey));
        Assert.Contains("otpauth://totp/", setupBody.OtpauthUri);

        string code = Totp(setupBody.SharedKey);
        using HttpRequestMessage enable = Post("/api/v1/me/mfa/enable", token);
        enable.Content = JsonContent.Create(new { code });
        using HttpResponseMessage enabled = await _client.SendAsync(enable);
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var enableBody = await enabled.Content.ReadFromJsonAsync<RecoveryCodesResponse>(TestContext.Current.CancellationToken);
        Assert.Equal(10, enableBody!.RecoveryCodes.Count);

        using HttpRequestMessage regenerate = Post("/api/v1/me/mfa/recovery-codes", token);
        regenerate.Content = JsonContent.Create(new { password = "Strong Password 123" });
        using HttpResponseMessage regenerated = await _client.SendAsync(regenerate);
        Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);

        using HttpRequestMessage disable = new(HttpMethod.Delete, "/api/v1/me/mfa");
        disable.Headers.Add("X-XSRF-TOKEN", token);
        disable.Content = JsonContent.Create(new { password = "Strong Password 123", code = Totp(setupBody.SharedKey) });
        using HttpResponseMessage disabled = await _client.SendAsync(disable);
        Assert.Equal(HttpStatusCode.NoContent, disabled.StatusCode);
    }

    [Fact]
    public async Task Cancel_deletion_when_not_pending_returns_conflict()
    {
        await RegisterConfirmLoginAsync("cancel-deletion@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage cancel = Post("/api/v1/me/deletion/cancel", token);
        using HttpResponseMessage response = await _client.SendAsync(cancel);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("not_pending_deletion", problem!.Code);
    }

    private async Task RegisterConfirmLoginAsync(string email, string password)
    {
        await RegisterAsync(email, password);
        string token = _factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email",
            new { userId = _factory.LastUserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage login = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password, persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private async Task<Guid> RegisterAsync(string email, string password)
    {
        using HttpResponseMessage registered = await _client.PostAsJsonAsync(
            "/api/v1/auth/register",
            new { email, password, displayName = "Identity Tester" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var body = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(body);
        _factory.LastUserId = body!.UserId;
        return body.UserId;
    }

    private async Task<string> IssueAntiforgeryTokenAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static HttpRequestMessage Patch(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid ExtractSessionId(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.GetProperty("items")[0].GetProperty("id").GetGuid();
    }

    private static string Totp(string secret)
    {
        byte[] key = Base32Decode(secret);
        long counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
        byte[] counterBytes = BitConverter.GetBytes(counter);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counterBytes);
        }

        using var hmac = new System.Security.Cryptography.HMACSHA1(key);
        byte[] hash = hmac.ComputeHash(counterBytes);
        int offset = hash[^1] & 0x0F;
        int binary = ((hash[offset] & 0x7F) << 24)
            | ((hash[offset + 1] & 0xFF) << 16)
            | ((hash[offset + 2] & 0xFF) << 8)
            | (hash[offset + 3] & 0xFF);
        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        input = input.Trim().TrimEnd('=').ToUpperInvariant();
        int bits = 0;
        int value = 0;
        var output = new List<byte>();
        foreach (char character in input)
        {
            int index = alphabet.IndexOf(character);
            if (index < 0)
            {
                continue;
            }

            value = (value << 5) | index;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((value >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return output.ToArray();
    }

    private sealed record AntiforgeryResponse(string Token);
    private sealed record RegisterResponse(Guid UserId);
    private sealed record Problem(string Code);
    private sealed record MfaSetupResponse(string SharedKey, string OtpauthUri);
    private sealed record RecoveryCodesResponse(List<string> RecoveryCodes);

    private sealed class IdentityApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        public CapturingIdentityEmailSender EmailSender { get; } = new();
        public Guid LastUserId { get; set; }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = connectionString
                }));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IIdentityEmailSender>(EmailSender));
        }
    }

    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
    {
        private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _emailChange = new(StringComparer.OrdinalIgnoreCase);

        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
        {
            _confirmation[email] = token;
            return Task.CompletedTask;
        }

        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default)
        {
            _emailChange[email] = token;
            return Task.CompletedTask;
        }

        public string ConfirmationTokenFor(string email) => _confirmation[email];
        public string EmailChangeTokenFor(string email) => _emailChange[email];
    }
}
