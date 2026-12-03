using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Identity;
using Api.Services.Identity;

using Integration.Fixtures;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Identity;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class IdentityIntegrationTests(PostgresApiFixture fixture) : IAsyncLifetime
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
    public async Task AntiforgeryTokenIsIssuedAndProtectedMutationRejectsMissingHeader()
    {
        using HttpResponseMessage tokenResponse = await _client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);
        Assert.Contains("token", await tokenResponse.Content.ReadAsStringAsync());

        using HttpResponseMessage logoutResponse = await _client.PostAsync("/api/v1/auth/logout", null);
        Assert.True(logoutResponse.StatusCode == HttpStatusCode.Unauthorized,
            $"Logout response: {(int)logoutResponse.StatusCode} {await logoutResponse.Content.ReadAsStringAsync()}");

        var login = await RegisterAndConfirmAsync("csrf@example.com", "Strong Password 123");
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using HttpRequestMessage missingHeader = new(HttpMethod.Post, "/api/v1/auth/logout");
        using HttpResponseMessage rejected = await _client.SendAsync(missingHeader);
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        var problem = await rejected.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(problem);
        Assert.Equal("antiforgery_invalid", problem!.Code);
        Assert.False(string.IsNullOrWhiteSpace(problem.CorrelationId));
    }

    [Fact]
    public async Task RegisterConfirmLoginAndLogoutCreateAndValidateSession()
    {
        HttpResponseMessage registered = await RegisterAsync("person@example.com", "Strong Password 123");
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);
        Assert.NotEqual(Guid.Empty, registration!.UserId);

        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor("person@example.com");
        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirmationToken });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage loggedIn = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "person@example.com", password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, loggedIn.StatusCode);

        using HttpResponseMessage me = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);

        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage logout = new(HttpMethod.Post, "/api/v1/auth/logout");
        logout.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage loggedOut = await _client.SendAsync(logout);
        Assert.Equal(HttpStatusCode.NoContent, loggedOut.StatusCode);

        using HttpResponseMessage meAgain = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, meAgain.StatusCode);
        var meProblem = await meAgain.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.NotNull(meProblem);
        Assert.Equal("unauthenticated", meProblem!.Code);
        Assert.False(string.IsNullOrWhiteSpace(meProblem.CorrelationId));
    }

    [Fact]
    public async Task ChangingSecurityStampInvalidatesExistingCookie()
    {
        await RegisterAndConfirmAsync("stale-cookie@example.com", "Strong Password 123");
        using HttpResponseMessage beforeChange = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, beforeChange.StatusCode);

        using (IServiceScope scope = _factory.Services.CreateScope())
        {
            UserManager<TodoIdentityUser> users = scope.ServiceProvider
                .GetRequiredService<UserManager<TodoIdentityUser>>();
            TodoIdentityUser user = (await users.FindByEmailAsync("stale-cookie@example.com"))!;
            IdentityResult updated = await users.UpdateSecurityStampAsync(user);
            Assert.True(updated.Succeeded);
        }

        using HttpResponseMessage afterChange = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterChange.StatusCode);
    }

    [Fact]
    public async Task ChangingPasswordKeepsCurrentSessionAuthenticated()
    {
        await RegisterAndConfirmAsync("change-password-session@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage change = new(HttpMethod.Put, "/api/v1/me/password");
        change.Headers.Add("X-XSRF-TOKEN", token);
        change.Content = JsonContent.Create(new
        {
            currentPassword = "Strong Password 123",
            newPassword = "Replacement Password 123"
        });

        using HttpResponseMessage changed = await _client.SendAsync(change);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);

        using HttpResponseMessage currentUser = await _client.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, currentUser.StatusCode);
    }

    [Fact]
    public async Task DuplicateEmailIsConflictAndUnknownLoginIsGeneric()
    {
        Assert.Equal(HttpStatusCode.Created, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await RegisterAsync("dupe@example.com", "Strong Password 123")).StatusCode);

        using HttpResponseMessage unknown = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "unknown@example.com", password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
    }

    [Fact]
    public async Task ForgotPasswordAndResetPasswordAreRateLimited()
    {
        for (int i = 0; i < 5; i++)
        {
            using HttpResponseMessage accepted = await _client.PostAsJsonAsync(
                "/api/v1/auth/forgot-password",
                new { email = "limited@example.com" });
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }
        using HttpResponseMessage blocked = await _client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new { email = "limited@example.com" });
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.True(blocked.Headers.Contains("Retry-After"));

        for (int i = 0; i < 5; i++)
        {
            using HttpResponseMessage response = await _client.PostAsJsonAsync(
                "/api/v1/auth/reset-password",
                new { email = "limited@example.com", token = "invalid", newPassword = "Strong Password 123" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        using HttpResponseMessage resetBlocked = await _client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new { email = "limited@example.com", token = "invalid", newPassword = "Strong Password 123" });
        Assert.Equal(HttpStatusCode.TooManyRequests, resetBlocked.StatusCode);
        Assert.True(resetBlocked.Headers.Contains("Retry-After"));
    }

    [Fact]
    public async Task PersistentAndNonPersistentLoginCookieFlagsAndExpiryAreVerified()
    {
        await RegisterAndConfirmAsync("persistent@example.com", "Strong Password 123");
        using HttpResponseMessage persistent = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "persistent@example.com", password = "Strong Password 123", persistent = true });
        Assert.Equal(HttpStatusCode.OK, persistent.StatusCode);
        string persistentSetCookie = persistent.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("__Host-todo.auth=", persistentSetCookie);
        Assert.Contains("httponly", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", persistentSetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", persistentSetCookie, StringComparison.OrdinalIgnoreCase);

        await _client.PostAsync("/api/v1/auth/logout", null);
        await RegisterAndConfirmAsync("session@example.com", "Strong Password 123");
        using HttpResponseMessage session = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "session@example.com", password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, session.StatusCode);
        string sessionSetCookie = session.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("__Host-todo.auth=", sessionSetCookie);
        Assert.DoesNotContain("expires=", sessionSetCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", sessionSetCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FiveFailedLoginsLockAccountAndResetAndChangePasswordWork()
    {
        HttpResponseMessage registered = await RegisterAsync("lock@example.com", "Strong Password 123");
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);
        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor("lock@example.com");
        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirmationToken });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        HttpResponseMessage? last = null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            last?.Dispose();
            last = await _client.PostAsJsonAsync(
                "/api/v1/auth/login",
                new { email = "lock@example.com", password = "Wrong Password 123", persistent = false });
        }
        last?.Dispose();
        using HttpResponseMessage fifth = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "lock@example.com", password = "Wrong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.Forbidden, fifth.StatusCode);

        using HttpResponseMessage forgot = await _client.PostAsJsonAsync(
            "/api/v1/auth/forgot-password",
            new { email = "lock@example.com" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
        string resetToken = _factory.EmailSender.ResetTokenFor("lock@example.com");
        using HttpResponseMessage reset = await _client.PostAsJsonAsync(
            "/api/v1/auth/reset-password",
            new { email = "lock@example.com", token = resetToken, newPassword = "Replacement Password 123" });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        using HttpResponseMessage login = await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "lock@example.com", password = "Replacement Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage change = new(HttpMethod.Put, "/api/v1/me/password");
        change.Headers.Add("X-XSRF-TOKEN", token);
        change.Content = JsonContent.Create(new
        {
            currentPassword = "Replacement Password 123",
            newPassword = "Another Strong Password 123"
        });
        using HttpResponseMessage changed = await _client.SendAsync(change);
        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
    }

    private async Task<HttpResponseMessage> RegisterAsync(string email, string password)
        => await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password, displayName = "Test User" });

    private async Task<HttpResponseMessage> RegisterAndConfirmAsync(string email, string password)
    {
        HttpResponseMessage registered = await RegisterAsync(email, password);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);
        Guid userId = registration!.UserId;
        string token = _factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync(
            "/api/v1/auth/confirm-email",
            new { userId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        return await _client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email, password, persistent = false });
    }

    private async Task<string> IssueAntiforgeryTokenAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
        return body!.Token;
    }

    private sealed record AntiforgeryResponse(string Token);
    private sealed record RegisterResponse(Guid UserId);
    private sealed record ProblemResponse(string Code, string CorrelationId);

    private sealed class IdentityApiFactory(string connectionString)
        : WebApplicationFactory<Program>
    {
        public CapturingIdentityEmailSender EmailSender { get; } = new();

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
                services.AddSingleton<IIdentityEmailSender>(EmailSender);
            });
        }
    }

    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
    {
        private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _reset = new(StringComparer.OrdinalIgnoreCase);

        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
        {
            _confirmation[email] = token;
            return Task.CompletedTask;
        }

        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default)
        {
            _reset[email] = token;
            return Task.CompletedTask;
        }

        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public string ConfirmationTokenFor(string email) => _confirmation[email];
        public string ResetTokenFor(string email) => _reset[email];
    }
}
