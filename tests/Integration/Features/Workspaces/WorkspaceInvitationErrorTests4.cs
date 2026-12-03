using System.Net;
using System.Net.Http.Json;
using System.Text;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Workspaces;

/// <summary>Covers the expired-invitation branches.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceInvitationErrorTests4(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Expired_invitation_cannot_be_previewed_or_accepted()
    {
        await RegisterLoginAsync("exp-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Expired Team", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations", ownerToken, new { email = "exp-invitee@example.com", role = "Member" });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        string token = await InvitationTokenAsync("exp-invitee@example.com");

        // Force the invitation into the past relative to the API's fixed clock.
        DateTimeOffset expiredAt = Factory.TimeProvider.UtcNow.AddDays(-1);
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE app.workspace_invitations SET expires_at = {2} WHERE workspace_id = {0} AND email_normalized = {1}",
                new object[] { workspaceId, "exp-invitee@example.com", expiredAt },
                TestContext.Current.CancellationToken);
        }

        using HttpResponseMessage preview = await PostJsonAsync("/api/v1/invitations/preview", ownerToken, new { token });
        Assert.Equal(HttpStatusCode.Gone, preview.StatusCode);

        using HttpClient invitee = await RegisterLoginClientAsync("exp-invitee@example.com");
        string inviteeToken = await IssueAntiforgeryTokenAsync(invitee);
        using HttpResponseMessage accept = await PostJsonAsync("/api/v1/invitations/accept", inviteeToken, new { token }, invitee);
        Assert.Equal(HttpStatusCode.Gone, accept.StatusCode);
        invitee.Dispose();
    }

    private async Task<string> InvitationTokenAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        byte[] payload = await db.EmailDeliveries.AsNoTracking()
            .Where(delivery => delivery.ToAddress == email && delivery.TemplateKey == "WorkspaceInvitation")
            .OrderByDescending(delivery => delivery.CreatedAt)
            .Select(delivery => delivery.ProtectedPayload!)
            .FirstAsync(TestContext.Current.CancellationToken);
        return Encoding.UTF8.GetString(payload);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await (client ?? Client).SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Second User" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
}
