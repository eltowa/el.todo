using System.Net;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Reporting;

/// <summary>Covers the not-found and authorization branches of the reporting endpoints.</summary>
[Collection("Postgres")]
[Trait("Category", "Reporting")]
public sealed class ReportingErrorTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Unknown_workspace_reports_are_not_found()
    {
        await RegisterLoginAsync("report-err@example.com");
        Guid missing = Guid.CreateVersion7();

        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/workspaces/{missing}/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/api/v1/workspaces/{missing}/reports/member-summary")).StatusCode);
    }

    [Fact]
    public async Task Personal_reports_succeed_for_the_owner()
    {
        await RegisterLoginAsync("report-personal@example.com");

        using HttpResponseMessage dashboard = await Client.GetAsync("/api/v1/dashboard");
        Assert.Equal(HttpStatusCode.OK, dashboard.StatusCode);

        using HttpResponseMessage trends = await Client.GetAsync("/api/v1/dashboard/trends");
        Assert.Equal(HttpStatusCode.OK, trends.StatusCode);

        using HttpResponseMessage csv = await Client.GetAsync("/api/v1/reports/todos.csv");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
    }
}
