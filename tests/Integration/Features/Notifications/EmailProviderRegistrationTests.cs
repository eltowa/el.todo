using Api.Services.Identity;

using FluentEmail.Core.Interfaces;
using FluentEmail.Smtp;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Notifications;

public sealed class EmailProviderRegistrationTests
{
    [Fact]
    public void Development_with_smtp_host_registers_fluentemail_smtp_sender()
    {
        // appsettings.Development.json configures Papercut at localhost:25.
        using var factory = new EmailFactory("Development");
        using HttpClient _ = factory.CreateClient();

        ISender sender = factory.Services.GetRequiredService<ISender>();
        Assert.IsType<SmtpSender>(sender);
    }

    [Fact]
    public void Without_smtp_host_registers_log_only_sender()
    {
        // Testing uses the base appsettings.json, where Email:Smtp:Host is empty.
        using var factory = new EmailFactory("Testing");
        using HttpClient _ = factory.CreateClient();

        ISender sender = factory.Services.GetRequiredService<ISender>();
        Assert.Equal("LoggingSender", sender.GetType().Name);
    }

    private sealed class EmailFactory(string environment) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:todo-db"] = "Host=localhost;Database=todo;Username=postgres;Password=postgres"
                }));
            builder.ConfigureTestServices(services =>
                services.AddSingleton<IIdentityEmailSender, NoopIdentityEmailSender>());
        }
    }

    private sealed class NoopIdentityEmailSender : IIdentityEmailSender
    {
        public Task SendConfirmationAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendEmailChangeAsync(string email, string token, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
