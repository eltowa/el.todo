using System.Net;
using System.Net.Http.Json;

using Api.Domain.Notifications;
using Api.Features.Notifications.Workers;
using Api.Infrastructure.Persistence;
using Api.Services.Notifications;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Integration.Features.Notifications;

[Collection("Postgres")]
[Trait("Category", "Notifications")]
public sealed class NotificationTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Inbox_unread_count_and_mark_read()
    {
        Guid userId = await RegisterLoginAsync("notif-inbox@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid notificationId = await SeedNotificationAsync(userId, "Task assigned", "assign:1");

        using HttpResponseMessage list = await Client.GetAsync("/api/v1/notifications");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Contains("Task assigned", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpResponseMessage unread = await Client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Contains("\"count\":1", await unread.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpRequestMessage read = new(HttpMethod.Post, $"/api/v1/notifications/{notificationId}/read");
        read.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage readResponse = await Client.SendAsync(read);
        Assert.Equal(HttpStatusCode.NoContent, readResponse.StatusCode);

        using HttpResponseMessage unreadAfter = await Client.GetAsync("/api/v1/notifications/unread-count");
        Assert.Contains("\"count\":0", await unreadAfter.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using HttpRequestMessage foreign = new(HttpMethod.Post, $"/api/v1/notifications/{Guid.CreateVersion7()}/read");
        foreign.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage foreignResponse = await Client.SendAsync(foreign);
        Assert.Equal(HttpStatusCode.NotFound, foreignResponse.StatusCode);
    }

    [Fact]
    public async Task Preferences_include_mandatory_and_reject_disabling_them()
    {
        await RegisterLoginAsync("notif-prefs@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage get = await Client.GetAsync("/api/v1/notifications/preferences");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        string json = await get.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("SecurityAlert", json);
        Assert.Contains("\"mandatory\":true", json);

        using HttpRequestMessage invalid = new(HttpMethod.Put, "/api/v1/notifications/preferences");
        invalid.Headers.Add("X-XSRF-TOKEN", token);
        invalid.Content = JsonContent.Create(new { preferences = new[] { new { category = "SecurityAlert", inAppEnabled = false, emailEnabled = false } } });
        using HttpResponseMessage invalidResponse = await Client.SendAsync(invalid);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        var problem = await invalidResponse.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("mandatory_notification", problem!.Code);

        using HttpRequestMessage valid = new(HttpMethod.Put, "/api/v1/notifications/preferences");
        valid.Headers.Add("X-XSRF-TOKEN", token);
        valid.Content = JsonContent.Create(new { preferences = new[] { new { category = "TaskAssigned", inAppEnabled = true, emailEnabled = false } } });
        using HttpResponseMessage validResponse = await Client.SendAsync(valid);
        Assert.Equal(HttpStatusCode.NoContent, validResponse.StatusCode);
    }

    [Fact]
    public async Task Email_queue_worker_marks_delivery_sent_and_clears_payload()
    {
        await RegisterLoginAsync("notif-worker@example.com");
        Guid deliveryId;
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            EmailDelivery delivery = EmailDelivery.Create(
                null, null, "worker@example.com", "Test", "en", "Subject",
                new byte[] { 1, 2, 3 }, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
            db.EmailDeliveries.Add(delivery);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            deliveryId = delivery.Id;
        }

        using IServiceScope scope = Factory.Services.CreateScope();
        ProcessEmailQueueService service = scope.ServiceProvider.GetRequiredService<ProcessEmailQueueService>();
        int processed = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, processed);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            EmailDelivery delivery = await db.EmailDeliveries.AsNoTracking().SingleAsync(d => d.Id == deliveryId, TestContext.Current.CancellationToken);
            Assert.Equal(EmailDeliveryStatus.Sent, delivery.Status);
            Assert.Null(delivery.ProtectedPayload);
        }
    }

    [Fact]
    public async Task Invitation_expiry_worker_marks_pending_expired()
    {
        await RegisterLoginAsync("notif-expiry@example.com");
        Guid invitationId;
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Guid userId = await db.Users.Select(u => u.Id).FirstAsync(TestContext.Current.CancellationToken);
            Guid workspaceId = Guid.CreateVersion7();
            await db.Database.ExecuteSqlRawAsync(
                "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, 'W', {1}, now(), now())",
                new object[] { workspaceId, userId }, TestContext.Current.CancellationToken);
            var invitation = Api.Domain.Workspaces.WorkspaceInvitation.Create(
                workspaceId, "expire@example.com", Api.Domain.Workspaces.WorkspaceRole.Member,
                new byte[] { 9 }, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), userId,
                new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero)).Value;
            db.WorkspaceInvitations.Add(invitation);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            invitationId = invitation.Id;
        }

        using IServiceScope scope = Factory.Services.CreateScope();
        ExpireInvitationsService service = scope.ServiceProvider.GetRequiredService<ExpireInvitationsService>();
        int updated = await service.RunOnceAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, updated);

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            var invitation = await db.WorkspaceInvitations.AsNoTracking().SingleAsync(i => i.Id == invitationId, TestContext.Current.CancellationToken);
            Assert.Equal(Api.Domain.Workspaces.InvitationStatus.Expired, invitation.Status);
        }
    }

    private async Task<Guid> SeedNotificationAsync(Guid recipientId, string title, string sourceKey)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        var notification = Notification.Create(recipientId, NotificationCategory.TaskAssigned, title, title, "/todos/1", sourceKey,
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).Value;
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return notification.Id;
    }

    private sealed record Problem(string Code);
}
