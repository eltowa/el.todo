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

namespace Integration.Features.Todos;

public abstract class TodoTestBase : IAsyncLifetime
{
    protected PostgresApiFixture DbFixture { get; }
    protected TodoApiFactory Factory { get; private set; } = null!;
    protected HttpClient Client { get; private set; } = null!;

    protected TodoTestBase(PostgresApiFixture fixture)
    {
        DbFixture = fixture;
    }

    public async ValueTask InitializeAsync()
    {
        await DbFixture.ResetAsync(TestContext.Current.CancellationToken);
        Factory = new TodoApiFactory(DbFixture.ConnectionString);
        Client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true
        });
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
    }

    protected async Task<Guid> RegisterLoginAsync(string email)
    {
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Todo Tester" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);

        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage login = await Client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return registration.UserId;
    }

    protected async Task<string> IssueAntiforgeryTokenAsync()
    {
        using HttpResponseMessage response = await Client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
        return body!.Token;
    }

    protected async Task LoginAsync(string email)
    {
        using HttpResponseMessage login = await Client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    protected sealed record RegisterResponse(Guid UserId);
    protected sealed record AntiforgeryResponse(string Token);

    protected sealed class TodoApiFactory(string connectionString) : WebApplicationFactory<Program>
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
                services.AddSingleton<TimeProvider>(TimeProvider);
            });
        }

        public MutableTimeProvider TimeProvider { get; } =
            new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    }

    public sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    public sealed class CapturingIdentityEmailSender : IIdentityEmailSender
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
