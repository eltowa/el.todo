using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class AuthorizationSweepTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task AnotherUserCannotObserveOrMutateAnyPersonalTodoLifecycleState()
    {
        await RegisterLoginAsync("authorization-owner@example.com");
        string ownerAntiforgery = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = CreatePost("/api/v1/todos", ownerAntiforgery);
        create.Content = JsonContent.Create(new { title = "Private todo", priority = "Low" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri todo = created.Headers.Location!;

        using HttpClient other = Factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
            AllowAutoRedirect = false
        });
        await RegisterAndLoginAsync(other, "authorization-other@example.com");
        string otherAntiforgery = await IssueAntiforgeryTokenAsync(other);

        using HttpResponseMessage list = await other.GetAsync("/api/v1/todos");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.DoesNotContain("Private todo", await list.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        using HttpResponseMessage detail = await other.GetAsync(todo);
        Assert.Equal(HttpStatusCode.NotFound, detail.StatusCode);

        using HttpRequestMessage update = new(HttpMethod.Patch, todo);
        update.Headers.Add("X-XSRF-TOKEN", otherAntiforgery);
        update.Headers.Add("If-Match", "W/\"1\"");
        update.Content = JsonContent.Create(new { title = "Stolen update" });
        using HttpResponseMessage updated = await other.SendAsync(update);
        Assert.Equal(HttpStatusCode.NotFound, updated.StatusCode);

        using HttpResponseMessage completed = await other.SendAsync(
            CreatePost($"{todo}/complete", otherAntiforgery));
        Assert.Equal(HttpStatusCode.NotFound, completed.StatusCode);

        using HttpResponseMessage reopened = await other.SendAsync(
            CreatePost($"{todo}/reopen", otherAntiforgery));
        Assert.Equal(HttpStatusCode.NotFound, reopened.StatusCode);

        using HttpRequestMessage foreignDelete = new(HttpMethod.Delete, todo);
        foreignDelete.Headers.Add("X-XSRF-TOKEN", otherAntiforgery);
        using HttpResponseMessage deletedByOther = await other.SendAsync(foreignDelete);
        Assert.Equal(HttpStatusCode.NotFound, deletedByOther.StatusCode);

        using HttpRequestMessage ownerDelete = new(HttpMethod.Delete, todo);
        ownerDelete.Headers.Add("X-XSRF-TOKEN", ownerAntiforgery);
        using HttpResponseMessage deleted = await Client.SendAsync(ownerDelete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using HttpResponseMessage restoredByOther = await other.SendAsync(
            CreatePost($"{todo}/restore", otherAntiforgery));
        Assert.Equal(HttpStatusCode.NotFound, restoredByOther.StatusCode);
    }

    private async Task RegisterAndLoginAsync(HttpClient client, string email)
    {
        using HttpResponseMessage registered = await client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "Other User" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);

        string token = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage login = await client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    private static async Task<string> IssueAntiforgeryTokenAsync(HttpClient client)
    {
        using HttpResponseMessage response = await client.GetAsync("/api/v1/auth/antiforgery");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        Assert.False(string.IsNullOrWhiteSpace(body?.Token));
        return body!.Token;
    }

    private static HttpRequestMessage CreatePost(string path, string antiforgery)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", antiforgery);
        return request;
    }

}
