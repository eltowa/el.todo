using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;

using Api.Services.Identity;

using Integration.Fixtures;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class LogLeakTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private readonly CapturingLoggerProvider _logs = new();
    private IdentityApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        _factory = new IdentityApiFactory(fixture.ConnectionString, _logs);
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
        _logs.Dispose();
    }

    [Fact]
    public void CapturingLoggerIncludesScopeAndTraceAndDebugEvents()
    {
        using var provider = new CapturingLoggerProvider();
        ILogger logger = provider.CreateLogger("capture-probe");

        using (logger.BeginScope("scope-probe-value"))
        {
            logger.LogTrace("trace-probe-event");
            logger.LogDebug("debug-probe-event");
        }

        Assert.Contains("scope-probe-value", provider.Output);
        Assert.Contains("trace-probe-event", provider.Output);
        Assert.Contains("debug-probe-event", provider.Output);
    }

    [Fact]
    public async Task IdentityLogsNeverContainEmailPasswordOrIdentityTokens()
    {
        const string email = "private-log-check@example.com";
        const string password = "Secret Password 123";
        const string replacementPassword = "Replacement Secret 123";

        using HttpResponseMessage registered = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password, displayName = "Private" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);
        string confirmationToken = _factory.EmailSender.ConfirmationTokenFor(email);

        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirmationToken });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password, persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        using HttpResponseMessage resetRequested = await _client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email });
        Assert.Equal(HttpStatusCode.Accepted, resetRequested.StatusCode);
        string resetToken = _factory.EmailSender.ResetTokenFor(email);

        using HttpResponseMessage reset = await _client.PostAsJsonAsync("/api/v1/auth/reset-password",
            new { email, token = resetToken, newPassword = replacementPassword });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        string logOutput = _logs.Output;
        Assert.DoesNotContain(email, logOutput, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(password, logOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(replacementPassword, logOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(confirmationToken, logOutput, StringComparison.Ordinal);
        Assert.DoesNotContain(resetToken, logOutput, StringComparison.Ordinal);
    }

    private sealed record RegisterResponse(Guid UserId);

    private sealed class IdentityApiFactory(string connectionString, ILoggerProvider provider)
        : WebApplicationFactory<Program>
    {
        public CapturingIdentityEmailSender EmailSender { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureLogging(logging => logging.AddProvider(provider));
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
        private readonly ConcurrentDictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _reset = new(StringComparer.OrdinalIgnoreCase);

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

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _messages = new();
        private readonly AsyncLocal<string?> _scope = new();

        public string Output => string.Join(Environment.NewLine, _messages);

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(_messages, _scope);
        public void Dispose() { }

        private sealed class CapturingLogger(
            ConcurrentQueue<string> messages,
            AsyncLocal<string?> scope) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                string? previous = scope.Value;
                string current = FormatState(state);
                scope.Value = string.IsNullOrEmpty(previous) ? current : $"{previous} {current}";
                return new CapturingScope(() => scope.Value = previous);
            }

            public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                if (!IsEnabled(logLevel)) return;
                string message = $"{scope.Value} {formatter(state, exception)} {FormatState(state)}";
                if (exception is not null) message += Environment.NewLine + exception;
                messages.Enqueue(message);
            }

            private static string FormatState<TState>(TState state)
            {
                if (state is IEnumerable<KeyValuePair<string, object?>> properties)
                {
                    return string.Join(" ", properties.Select(property => $"{property.Key}={property.Value}"));
                }

                return state?.ToString() ?? string.Empty;
            }
        }

        private sealed class CapturingScope(Action dispose) : IDisposable
        {
            private Action? _dispose = dispose;

            public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
        }
    }
}
