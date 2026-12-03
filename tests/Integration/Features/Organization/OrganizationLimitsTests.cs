using System.Net;
using System.Net.Http.Json;

using Api.Infrastructure.Persistence;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Integration.Features.Organization;

/// <summary>Covers the organization limits, concurrency and delete-idempotency branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Organization")]
public sealed class OrganizationLimitsTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Category_limit_and_concurrency()
    {
        Guid userId = await RegisterLoginAsync("org-limit@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        await using (AppDbContext db = DbFixture.CreateContext())
        {
            await db.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO app.categories (id, name, scope, owner_user_id, workspace_id, color, created_at, updated_at)
                SELECT gen_random_uuid(), 'Seed ' || g, 'Personal', {0}, NULL, NULL, now(), now()
                FROM generate_series(1, 100) g;
                """,
                new object[] { userId },
                TestContext.Current.CancellationToken);
        }

        // The 101st category is rejected.
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync("/api/v1/categories", token, new { name = "Overflow", workspaceId = (Guid?)null, color = (string?)null })).StatusCode);
    }

    [Fact]
    public async Task Category_update_concurrency_and_delete_idempotency()
    {
        await RegisterLoginAsync("org-conc@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        using HttpResponseMessage created = await PostJsonAsync("/api/v1/categories", token, new { name = "Conc", workspaceId = (Guid?)null, color = (string?)null });
        Guid categoryId = IdOf(created.Headers.Location!);

        // Wrong If-Match -> concurrency conflict.
        using HttpRequestMessage wrong = new(HttpMethod.Patch, $"/api/v1/categories/{categoryId}");
        wrong.Headers.Add("X-XSRF-TOKEN", token);
        wrong.Headers.IfMatch.ParseAdd("W/\"999999\"");
        wrong.Content = JsonContent.Create(new { name = "Conc", color = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, (await Client.SendAsync(wrong)).StatusCode);

        // Delete twice is idempotent.
        using HttpRequestMessage delete = new(HttpMethod.Delete, $"/api/v1/categories/{categoryId}");
        delete.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(delete)).StatusCode);
        using HttpRequestMessage deleteAgain = new(HttpMethod.Delete, $"/api/v1/categories/{categoryId}");
        deleteAgain.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(deleteAgain)).StatusCode);
    }

    [Fact]
    public async Task Workspace_category_and_tag_update_and_delete()
    {
        await RegisterLoginAsync("org-ws@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpResponseMessage workspace = await PostJsonAsync("/api/v1/workspaces", token, new { name = "Org WS2", description = (string?)null });
        Guid workspaceId = IdOf(workspace.Headers.Location!);

        using HttpResponseMessage category = await PostJsonAsync("/api/v1/categories", token, new { name = "TeamCat", workspaceId, color = (string?)null });
        Guid categoryId = IdOf(category.Headers.Location!);
        using HttpResponseMessage tag = await PostJsonAsync("/api/v1/tags", token, new { name = "TeamTag", workspaceId, color = (string?)null });
        Guid tagId = IdOf(tag.Headers.Location!);

        string categoryEtag = await EtagFromListAsync($"/api/v1/categories?workspaceId={workspaceId}", categoryId);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync($"/api/v1/categories/{categoryId}", token, new { name = "TeamCat2", color = (string?)null }, categoryEtag)).StatusCode);
        string tagEtag = await EtagFromListAsync($"/api/v1/tags?workspaceId={workspaceId}", tagId);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync($"/api/v1/tags/{tagId}", token, new { name = "TeamTag2", color = (string?)null }, tagEtag)).StatusCode);

        using HttpRequestMessage deleteCategory = new(HttpMethod.Delete, $"/api/v1/categories/{categoryId}");
        deleteCategory.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(deleteCategory)).StatusCode);
        using HttpRequestMessage deleteTag = new(HttpMethod.Delete, $"/api/v1/tags/{tagId}");
        deleteTag.Headers.Add("X-XSRF-TOKEN", token);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.SendAsync(deleteTag)).StatusCode);
    }

    private async Task<string> EtagFromListAsync(string path, Guid id)
    {
        using HttpResponseMessage response = await Client.GetAsync(path);
        var page = await response.Content.ReadFromJsonAsync<OrgPage>();
        return $"W/\"{page!.Items.First(item => item.Id == id).Version}\"";
    }

    private async Task<HttpResponseMessage> PatchAsync(string path, string token, object body, string ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Headers.IfMatch.ParseAdd(ifMatch);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private static Guid IdOf(Uri location) => Guid.Parse(location.ToString().TrimEnd('/').Split('/')[^1]);

    private sealed record OrgPage(List<OrgItem> Items);
    private sealed record OrgItem(Guid Id, uint Version);
}
