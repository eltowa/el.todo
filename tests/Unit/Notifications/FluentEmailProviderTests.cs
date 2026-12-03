using System.Text;

using Api.Infrastructure.Notifications;
using Api.Services.Notifications;

using FluentEmail.Core;
using FluentEmail.Core.Interfaces;
using FluentEmail.Core.Models;

using Xunit;

namespace Unit.Notifications;

public sealed class FluentEmailProviderTests
{
    [Fact]
    public async Task Invitation_email_is_rendered_and_dispatched_through_fluentemail()
    {
        var sender = new CapturingSender();
        var options = new EmailOptions { FromAddress = "no-reply@el.todo", FromName = "el.todo", SpaBaseUrl = "https://app.el.todo" };
        var provider = new FluentEmailProvider(sender, options, new EmailTemplateRenderer(options));

        string? messageId = await provider.SendAsync(
            new EmailMessage(null, null, "invitee@example.com", "WorkspaceInvitation", "en", "Invited",
                Encoding.UTF8.GetBytes("raw-invitation-token")),
            "delivery-1",
            TestContext.Current.CancellationToken);

        Assert.NotNull(messageId);
        IFluentEmail captured = Assert.IsAssignableFrom<IFluentEmail>(sender.Last);
        Assert.Equal("invitee@example.com", captured.Data.ToAddresses.Single().EmailAddress);
        Assert.Equal("You have been invited to a workspace", captured.Data.Subject);
        Assert.Contains("raw-invitation-token", captured.Data.Body);
        Assert.Contains("https://app.el.todo/invitations/accept#token=", captured.Data.Body);
        Assert.Equal("no-reply@el.todo", captured.Data.FromAddress.EmailAddress);
        Assert.Equal("delivery-1", captured.Data.Headers["X-Idempotency-Key"]);
    }

    [Fact]
    public async Task Plain_notification_uses_the_rendered_subject_as_body()
    {
        var sender = new CapturingSender();
        var options = new EmailOptions { FromAddress = "no-reply@el.todo", FromName = "el.todo" };
        var provider = new FluentEmailProvider(sender, options, new EmailTemplateRenderer(options));

        await provider.SendAsync(
            new EmailMessage(null, null, "user@example.com", "TaskAssigned", "en", "Assigned: Write docs", null),
            "delivery-2",
            TestContext.Current.CancellationToken);

        IFluentEmail captured = Assert.IsAssignableFrom<IFluentEmail>(sender.Last);
        Assert.Equal("Assigned: Write docs", captured.Data.Subject);
        Assert.Contains("Assigned: Write docs", captured.Data.Body);
    }

    [Fact]
    public async Task Identity_confirmation_email_contains_the_confirm_link()
    {
        var sender = new CapturingSender();
        var options = new EmailOptions { FromAddress = "no-reply@el.todo", FromName = "el.todo", SpaBaseUrl = "http://localhost:5173" };
        var provider = new FluentEmailProvider(sender, options, new EmailTemplateRenderer(options));

        await provider.SendAsync(
            new EmailMessage(null, null, "new@example.com", "EmailConfirmation", "en", "Confirm your email address",
                Encoding.UTF8.GetBytes("confirm-token")),
            "delivery-3",
            TestContext.Current.CancellationToken);

        IFluentEmail captured = Assert.IsAssignableFrom<IFluentEmail>(sender.Last);
        Assert.Equal("Confirm your email address", captured.Data.Subject);
        Assert.Contains("http://localhost:5173/confirm-email#token=confirm-token", captured.Data.Body);
    }

    private sealed class CapturingSender : ISender
    {
        public IFluentEmail? Last { get; private set; }

        public Task<SendResponse> SendAsync(IFluentEmail email, CancellationToken? cancellationToken = null)
        {
            Last = email;
            return Task.FromResult(new SendResponse { MessageId = "msg-1" });
        }

        public SendResponse Send(IFluentEmail email, CancellationToken? cancellationToken = null)
        {
            Last = email;
            return new SendResponse { MessageId = "msg-1" };
        }
    }
}
