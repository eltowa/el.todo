using System.Net;
using System.Net.Http.Json;

using Api.Domain.Workspaces;
using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class R2GateTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Workspace_mutations_require_antiforgery()
    {
        await RegisterLoginAsync("r2-csrf@example.com");

        using HttpResponseMessage missing = await Client.PostAsJsonAsync("/api/v1/workspaces", new { name = "No token" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var problem = await missing.Content.ReadFromJsonAsync<Problem>(TestContext.Current.CancellationToken);
        Assert.Equal("antiforgery_invalid", problem!.Code);
    }

    [Fact]
    public async Task Non_member_gets_not_found_on_workspace_routes()
    {
        await RegisterLoginAsync("r2-hidden-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/workspaces");
        create.Headers.Add("X-XSRF-TOKEN", token);
        create.Content = JsonContent.Create(new { name = "Hidden WS" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Uri location = created.Headers.Location!;

        await RegisterLoginAsync("r2-outsider@example.com");
        using HttpResponseMessage detail = await Client.GetAsync(location);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);
        using HttpResponseMessage members = await Client.GetAsync($"{location}/members");
        Assert.Equal(HttpStatusCode.NotFound, members.StatusCode);
        using HttpResponseMessage access = await Client.GetAsync($"{location}/me");
        Assert.Equal(HttpStatusCode.NotFound, access.StatusCode);
    }

    [Fact]
    public async Task Stale_workspace_etag_returns_conflict()
    {
        await RegisterLoginAsync("r2-etag@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/workspaces");
        create.Headers.Add("X-XSRF-TOKEN", token);
        create.Content = JsonContent.Create(new { name = "ETag WS" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Uri location = created.Headers.Location!;
        using HttpResponseMessage detail = await Client.GetAsync(location);
        string etag = detail.Headers.ETag!.ToString();

        using HttpRequestMessage first = new(HttpMethod.Patch, location);
        first.Headers.Add("X-XSRF-TOKEN", token);
        first.Headers.IfMatch.ParseAdd(etag);
        first.Content = JsonContent.Create(new { name = "Renamed" });
        using HttpResponseMessage firstResponse = await Client.SendAsync(first);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        using HttpRequestMessage stale = new(HttpMethod.Patch, location);
        stale.Headers.Add("X-XSRF-TOKEN", token);
        stale.Headers.IfMatch.ParseAdd(etag);
        stale.Content = JsonContent.Create(new { name = "Stale" });
        using HttpResponseMessage staleResponse = await Client.SendAsync(stale);
        Assert.Equal(HttpStatusCode.Conflict, staleResponse.StatusCode);
    }

    [Fact]
    public async Task Parallel_invitation_accept_creates_one_membership()
    {
        await RegisterLoginAsync("r2-accept-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = new(HttpMethod.Post, "/api/v1/workspaces");
        create.Headers.Add("X-XSRF-TOKEN", ownerToken);
        create.Content = JsonContent.Create(new { name = "Accept WS" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Guid workspaceId = Guid.Parse(created.Headers.Location!.ToString().TrimEnd('/').Split('/')[^1]);

        using HttpRequestMessage invite = new(HttpMethod.Post, $"/api/v1/workspaces/{workspaceId}/invitations");
        invite.Headers.Add("X-XSRF-TOKEN", ownerToken);
        invite.Content = JsonContent.Create(new { email = "r2-invitee@example.com", role = "Member" });
        using HttpResponseMessage invited = await Client.SendAsync(invite);
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);

        string invitationToken;
        await using (AppDbContext db = DbFixture.CreateContext())
        {
            byte[] payload = await db.EmailDeliveries.AsNoTracking()
                .Where(d => d.ToAddress == "r2-invitee@example.com" && d.TemplateKey == "WorkspaceInvitation")
                .Select(d => d.ProtectedPayload!).FirstAsync(TestContext.Current.CancellationToken);
            invitationToken = System.Text.Encoding.UTF8.GetString(payload);
        }

        using HttpClient invitee = await RegisterLoginClientAsync("r2-invitee@example.com");
        string inviteeToken = await IssueAntiforgeryTokenAsync(invitee);

        async Task<HttpStatusCode> AcceptAsync()
        {
            using HttpRequestMessage accept = new(HttpMethod.Post, "/api/v1/invitations/accept");
            accept.Headers.Add("X-XSRF-TOKEN", inviteeToken);
            accept.Content = JsonContent.Create(new { token = invitationToken });
            using HttpResponseMessage response = await invitee.SendAsync(accept);
            return response.StatusCode;
        }

        HttpStatusCode[] statuses = await Task.WhenAll(AcceptAsync(), AcceptAsync());
        Assert.All(statuses, status => Assert.Equal(HttpStatusCode.OK, status));

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            Assert.Equal(1, await db.WorkspaceMembers.CountAsync(
                m => m.WorkspaceId == workspaceId && m.Status == WorkspaceMemberStatus.Active,
                TestContext.Current.CancellationToken) - 1); // minus the owner
        }

        invitee.Dispose();
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Invitee" });
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        return client;
    }

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        return body!.Token;
    }

    private sealed record RegisterResponse(Guid UserId);
    private sealed record AntiforgeryResponse(string Token);
    private sealed record Problem(string Code);
}
