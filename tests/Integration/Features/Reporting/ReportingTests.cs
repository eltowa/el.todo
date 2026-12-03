using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Reporting;

[Collection("Postgres")]
[Trait("Category", "Reporting")]
public sealed class ReportingTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Personal_dashboard_reports_totals()
    {
        await RegisterLoginAsync("report-personal@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        await CreateTodoAsync(token, "One");
        using HttpResponseMessage second = await CreateTodoAsync(token, "Two");
        Guid secondId = IdOf(second.Headers.Location!);

        using HttpResponseMessage complete = await Client.SendAsync(Post($"/api/v1/todos/{secondId}/complete", token));
        Assert.Equal(HttpStatusCode.OK, complete.StatusCode);

        using HttpResponseMessage dashboard = await Client.GetAsync("/api/v1/dashboard?scope=personal");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);
        string json = await dashboard.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"total\":2", json);
        Assert.Contains("\"completed\":1", json);
        Assert.Contains("\"pending\":1", json);
    }

    [Fact]
    public async Task Trends_return_zero_filled_buckets()
    {
        await RegisterLoginAsync("report-trends@example.com");
        using HttpResponseMessage trends = await Client.GetAsync("/api/v1/dashboard/trends?from=2026-11-01&to=2026-11-05&bucket=day&scope=personal");
        Assert.Equal(HttpStatusCode.OK, trends.StatusCode);
        string json = await trends.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"points\":", json);
        Assert.Contains("2026-11-01", json);

        using HttpResponseMessage tooLarge = await Client.GetAsync("/api/v1/dashboard/trends?from=2020-01-01&to=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, tooLarge.StatusCode);
    }

    [Fact]
    public async Task Csv_export_has_bom_header_and_injection_prefix()
    {
        await RegisterLoginAsync("report-csv@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = Post("/api/v1/todos", token);
        create.Content = JsonContent.Create(new { title = "=SUM(A1)", priority = "Medium" });
        using HttpResponseMessage todo = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, todo.StatusCode);

        using HttpResponseMessage csv = await Client.GetAsync("/api/v1/reports/todos.csv");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType!.MediaType);
        string body = await csv.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.StartsWith("\uFEFF", body);
        Assert.Contains("Id,Title,Description", body);
        Assert.Contains("'=SUM(A1)", body);
    }

    [Fact]
    public async Task Workspace_dashboard_requires_reports_view()
    {
        Guid ownerId = await RegisterLoginAsync("report-ws-owner@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        Guid workspaceId = await SeedWorkspaceAsync(ownerId);

        using HttpResponseMessage dashboard = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);

        await RegisterLoginAsync("report-ws-outsider@example.com");
        using HttpResponseMessage hidden = await Client.GetAsync($"/api/v1/workspaces/{workspaceId}/dashboard");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
    }

    private async Task<HttpResponseMessage> CreateTodoAsync(string token, string title)
    {
        using HttpRequestMessage request = Post("/api/v1/todos", token);
        request.Content = JsonContent.Create(new { title, priority = "Medium" });
        return await Client.SendAsync(request);
    }

    private async Task<Guid> SeedWorkspaceAsync(Guid ownerId)
    {
        Guid workspaceId = Guid.CreateVersion7();
        await using AppDbContext db = DbFixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspaces (id, name, owner_user_id, created_at, updated_at) VALUES ({0}, 'Reports', {1}, now(), now())",
            new object[] { workspaceId, ownerId },
            TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync(
            "INSERT INTO app.workspace_members (id, workspace_id, user_id, role, status, joined_at) VALUES ({0}, {1}, {2}, 'Owner', 'Active', now())",
            new object[] { Guid.CreateVersion7(), workspaceId, ownerId },
            TestContext.Current.CancellationToken);
        return workspaceId;
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static Guid IdOf(Uri location) =>
        Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);
}
