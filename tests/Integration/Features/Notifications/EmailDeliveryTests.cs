using System.Net;
using System.Net.Http.Json;
using System.Text;

using Api.Features.Notifications.Workers;
using Api.Infrastructure.Persistence;
using Api.Services.Identity;

using FluentEmail.Core;
using FluentEmail.Core.Interfaces;
using FluentEmail.Core.Models;

using Integration.Fixtures;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using Xunit;

namespace Integration.Features.Notifications;

[Collection("Postgres")]
[Trait("Category", "EmailDelivery")]
public sealed class EmailDeliveryTests(PostgresApiFixture fixture) : IAsyncLifetime
{
    private EmailApiFactory _factory = null!;
    private HttpClient _client = null!;

    public async ValueTask InitializeAsync()
    {
        await fixture.ResetAsync(TestContext.Current.CancellationToken);
        _factory = new EmailApiFactory(fixture.ConnectionString);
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
    public async Task Invitation_email_is_sent_through_fluentemail_and_marked_sent()
    {
        Guid userId = await RegisterConfirmLoginAsync("email-owner@example.com", "Strong Password 123");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/workspaces");
        create.Headers.Add("X-XSRF-TOKEN", token);
        create.Content = JsonContent.Create(new { name = "Email Team" });
        using HttpResponseMessage created = await _client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid workspaceId = Guid.Parse(created.Headers.Location!.ToString().TrimEnd('/').Split('/')[^1]);

        using HttpRequestMessage invite = new(HttpMethod.Post, $"/api/v1/workspaces/{workspaceId}/invitations");
        invite.Headers.Add("X-XSRF-TOKEN", token);
        invite.Content = JsonContent.Create(new { email = "invitee@example.com", role = "Member" });
        using HttpResponseMessage invited = await _client.SendAsync(invite);
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);

        using IServiceScope scope = _factory.Services.CreateScope();
        ProcessEmailQueueService worker = scope.ServiceProvider.GetRequiredService<ProcessEmailQueueService>();
        int processed = await worker.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, processed);

        IFluentEmail sent = Assert.IsAssignableFrom<IFluentEmail>(_factory.Sender.Last);
        Assert.Equal("invitee@example.com", sent.Data.ToAddresses.Single().EmailAddress);
        Assert.Equal("You have been invited to a workspace", sent.Data.Subject);
        Assert.Contains("/invitations/accept#token=", sent.Data.Body);

        await using AppDbContext db = _factory.CreateContext();
        var delivery = await db.EmailDeliveries.AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Api.Domain.Notifications.EmailDeliveryStatus.Sent, delivery.Status);
        Assert.Null(delivery.ProtectedPayload);
        Assert.NotEqual(Guid.Empty, userId);
    }

    private async Task<Guid> RegisterConfirmLoginAsync(string email, string password)
    {
        using HttpResponseMessage registered = await _client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password, displayName = "Email Tester" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirmation = _factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await _client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirmation });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await _client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password, persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return registration.UserId;
    }

    private async Task<string> IssueAntiforgeryTokenAsync()
    {
        using HttpResponseMessage response = await _client.GetAsync("/api/v1/auth/antiforgery");
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);

    private sealed class EmailApiFactory(string connectionString) : WebApplicationFactory<Program>
    {
        public CapturingSender Sender { get; } = new();
        public CapturingIdentityEmailSender EmailSender { get; } = new();

        public AppDbContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(connectionString)
                .UseSnakeCaseNamingConvention()
                .Options;
            return new AppDbContext(options);
        }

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
                services.RemoveAll<ISender>();
                services.AddSingleton<ISender>(Sender);
                services.AddSingleton<IIdentityEmailSender>(EmailSender);
            });
        }
    }

    private sealed class CapturingSender : ISender
    {
        public IFluentEmail? Last { get; private set; }

        public Task<SendResponse> SendAsync(IFluentEmail email, CancellationToken? cancellationToken = null)
        {
            Last = email;
            return Task.FromResult(new SendResponse { MessageId = "provider-1" });
        }

        public SendResponse Send(IFluentEmail email, CancellationToken? cancellationToken = null)
        {
            Last = email;
            return new SendResponse { MessageId = "provider-1" };
        }
    }

    private sealed class CapturingIdentityEmailSender : IIdentityEmailSender
    {
        private readonly Dictionary<string, string> _confirmation = new(StringComparer.OrdinalIgnoreCase);

        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default)
        {
            _confirmation[email] = token;
            return Task.CompletedTask;
        }

        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public string ConfirmationTokenFor(string email) => _confirmation[email];
    }
}
