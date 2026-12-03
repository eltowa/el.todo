using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Security;

/// <summary>
/// A Guest (view-only) workspace member calls every guarded mutation so the
/// permission-denied / hidden branch is exercised for each slice.
/// </summary>
[Collection("Postgres")]
[Trait("Category", "AuthorizationSweep")]
public sealed class ForbiddenCoverageTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    private static readonly string T = Guid.Empty.ToString();

    [Fact]
    public async Task Guest_is_denied_every_guarded_mutation()
    {
        await RegisterLoginAsync("sweep-owner@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage workspace = await PostJsonAsync("/api/v1/workspaces", ownerToken, new { name = "Sweep WS", description = (string?)null });
        Guid workspaceId = IdOf(workspace.Headers.Location!);

        using HttpClient guest = await RegisterLoginClientAsync("sweep-guest@example.com");
        Guid guestId = await UserIdAsync("sweep-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");
        string guestToken = await IssueAntiforgeryTokenAsync(guest);

        var mutations = new (string Method, string Path)[]
        {
            ("POST", $"/api/v1/workspaces/{workspaceId}/projects"),
            ("PATCH", $"/api/v1/workspaces/{workspaceId}/projects/{T}"),
            ("DELETE", $"/api/v1/workspaces/{workspaceId}/projects/{T}"),
            ("POST", $"/api/v1/workspaces/{workspaceId}/projects/{T}/milestones"),
            ("PATCH", $"/api/v1/workspaces/{workspaceId}/projects/{T}/milestones/{T}"),
            ("DELETE", $"/api/v1/workspaces/{workspaceId}/projects/{T}/milestones/{T}"),
            ("POST", $"/api/v1/workspaces/{workspaceId}/cycles"),
            ("PATCH", $"/api/v1/workspaces/{workspaceId}/cycles/{T}"),
            ("DELETE", $"/api/v1/workspaces/{workspaceId}/cycles/{T}"),
            ("POST", $"/api/v1/workspaces/{workspaceId}/roles"),
            ("PATCH", $"/api/v1/workspaces/{workspaceId}/roles/{T}"),
            ("DELETE", $"/api/v1/workspaces/{workspaceId}/roles/{T}"),
            ("PUT", $"/api/v1/workspaces/{workspaceId}/members/{guestId}/role"),
            ("PUT", $"/api/v1/workspaces/{workspaceId}/members/{guestId}/grants"),
            ("POST", "/api/v1/todos"),
            ("PATCH", $"/api/v1/todos/{T}"),
            ("DELETE", $"/api/v1/todos/{T}"),
            ("POST", $"/api/v1/todos/{T}/complete"),
            ("POST", $"/api/v1/todos/{T}/archive"),
            ("POST", $"/api/v1/todos/{T}/subtasks"),
            ("PATCH", $"/api/v1/todos/{T}/subtasks/{T}"),
            ("POST", $"/api/v1/todos/{T}/comments"),
            ("POST", $"/api/v1/todos/{T}/reminders"),
            ("POST", $"/api/v1/todos/{T}/recurrence"),
            ("POST", $"/api/v1/todos/{T}/relations"),
            ("PATCH", $"/api/v1/todos/{T}/planning"),
            ("POST", $"/api/v1/todos/{T}/assignees"),
            ("PUT", $"/api/v1/todos/{T}/tags/{T}"),
            ("POST", $"/api/v1/categories"),
            ("PATCH", $"/api/v1/categories/{T}"),
            ("DELETE", $"/api/v1/categories/{T}"),
            ("POST", "/api/v1/tags"),
            ("POST", $"/api/v1/workspaces/{workspaceId}/invitations"),
        };

        foreach ((string method, string path) in mutations)
        {
            var request = new HttpRequestMessage(new HttpMethod(method), path);
            request.Headers.Add("X-XSRF-TOKEN", guestToken);
            request.Content = JsonContent.Create(new
            {
                name = "x",
                title = "x",
                body = "x",
                email = "x",
                role = "Member",
                priority = "Medium",
                workspaceId,
                kind = "Absolute",
                permissions = Array.Empty<string>(),
                grants = Array.Empty<object>(),
            });

            using HttpResponseMessage response = await guest.SendAsync(request);
            Assert.True(
                response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
                $"{method} {path} returned {(int)response.StatusCode}");
        }

        // Guests cannot read the member summary either.
        using HttpResponseMessage summary = await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/reports/member-summary");
        Assert.True(summary.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);

        guest.Dispose();
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpClient> RegisterLoginClientAsync(string email)
    {
        HttpClient client = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = true,
        });
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = "Strong Password 123", displayName = "Guest" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        string confirm = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email", new { userId = registration!.UserId, token = confirm });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<Guid> UserIdAsync(string email)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        return await db.Users.AsNoTracking().Where(user => user.Email == email).Select(user => user.Id).FirstAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedMembershipAsync(Guid workspaceId, Guid userId, string role)
    {
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, {3}, 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, userId, role },
            TestContext.Current.CancellationToken);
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
