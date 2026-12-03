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

/// <summary>Covers the invitation accept/reject/preview branches using real invitation tokens.</summary>
[Collection("Postgres")]
[Trait("Category", "WorkspaceMembers")]
public sealed class WorkspaceInvitationFlowTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Invite_accept_and_preview_flow()
    {
        await RegisterLoginAsync("flow-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Flow Team", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations", ownerToken, new { email = "flow-invitee@example.com", role = "Member" });
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
        string token = await InvitationTokenAsync("flow-invitee@example.com");

        // Preview works for the raw token.
        using HttpResponseMessage preview = await PostJsonAsync("/api/v1/invitations/preview", ownerToken, new { token });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);

        using HttpClient invitee = await RegisterLoginClientAsync("flow-invitee@example.com");
        string inviteeToken = await IssueAntiforgeryTokenAsync(invitee);

        using HttpResponseMessage accepted = await PostJsonAsync("/api/v1/invitations/accept", inviteeToken, new { token }, invitee);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        // Accepting again is idempotent or no longer available.
        using HttpResponseMessage again = await PostJsonAsync("/api/v1/invitations/accept", inviteeToken, new { token }, invitee);
        Assert.True(again.StatusCode is HttpStatusCode.OK or HttpStatusCode.Gone or HttpStatusCode.Conflict or HttpStatusCode.NotFound);

        invitee.Dispose();
    }

    [Fact]
    public async Task Email_mismatch_is_forbidden()
    {
        await RegisterLoginAsync("mismatch-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Mismatch Team", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations", ownerToken, new { email = "intended@example.com", role = "Member" });
        string token = await InvitationTokenAsync("intended@example.com");

        using HttpClient other = await RegisterLoginClientAsync("someone-else@example.com");
        string otherToken = await IssueAntiforgeryTokenAsync(other);
        using HttpResponseMessage accept = await PostJsonAsync("/api/v1/invitations/accept", otherToken, new { token }, other);
        Assert.Equal(HttpStatusCode.Forbidden, accept.StatusCode);
        other.Dispose();
    }

    [Fact]
    public async Task Invite_reject_flow()
    {
        await RegisterLoginAsync("reject2-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage created = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Reject Team", description = (string?)null });
        Guid workspaceId = IdOf(created.Headers.Location!);

        using HttpResponseMessage invited = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations", ownerToken, new { email = "reject2@example.com", role = "Guest" });
        string token = await InvitationTokenAsync("reject2@example.com");

        using HttpClient invitee = await RegisterLoginClientAsync("reject2@example.com");
        string inviteeToken = await IssueAntiforgeryTokenAsync(invitee);
        using HttpResponseMessage rejected = await PostJsonAsync("/api/v1/invitations/reject", inviteeToken, new { token }, invitee);
        Assert.Equal(HttpStatusCode.NoContent, rejected.StatusCode);

        // Resending a resolved invitation conflicts.
        Guid invitationId = IdOf(invited.Headers.Location!);
        using HttpResponseMessage resend = await PostJsonAsync($"/api/v1/workspaces/{workspaceId}/invitations/{invitationId}/resend", ownerToken, new { });
        Assert.Equal(HttpStatusCode.Conflict, resend.StatusCode);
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
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Second User" });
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
