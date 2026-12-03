using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Reporting;

/// <summary>Covers the workspace reporting endpoints for owners and guests.</summary>
[Collection("Postgres")]
[Trait("Category", "Reporting")]
public sealed class ReportingWorkspaceTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Owner_can_read_workspace_reports()
    {
        await RegisterLoginAsync("report-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(token);
        await CreateTodoAsync(token, workspaceId);

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/reports/member-summary")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/dashboard?scope=workspace&workspaceId={workspaceId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync($"/api/v1/dashboard/trends?from=2026-11-01&to=2026-12-01&bucket=week&scope=workspace")).StatusCode);

        using HttpResponseMessage csv = await Client.GetAsync($"/api/v1/reports/todos.csv?workspaceId={workspaceId}");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
    }

    [Fact]
    public async Task Guest_is_denied_workspace_member_reports()
    {
        await RegisterLoginAsync("report-owner2@example.com");
        string ownerToken = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await CreateWorkspaceAsync(ownerToken);

        using HttpClient guest = await RegisterLoginClientAsync("report-guest@example.com");
        Guid guestId = await UserIdAsync("report-guest@example.com");
        await SeedMembershipAsync(workspaceId, guestId, "Guest");

        using HttpResponseMessage summary = await guest.GetAsync($"/api/v1/workspaces/{workspaceId}/reports/member-summary");
        Assert.True(summary.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound);

        guest.Dispose();
    }

    private async Task<Guid> CreateWorkspaceAsync(string token)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Reports WS", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return IdOf(response.Headers.Location!);
    }

    private async Task CreateTodoAsync(string token, Guid workspaceId)
    {
        using HttpResponseMessage response = await PostJsonAsync("/api/v1/todos", token, new { title = "Reported", description = (string?)null, priority = "Medium", workspaceId });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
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

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record RegisterResponse(Guid UserId);
}
