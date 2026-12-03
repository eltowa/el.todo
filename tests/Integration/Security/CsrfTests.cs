using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class CsrfTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task AuthenticatedStateChangingRoutesRejectMissingAntiforgery()
    {
        await RegisterLoginAsync("csrf-security@example.com");
        string token = await IssueAntiforgeryTokenAsync();
        using HttpRequestMessage create = Post("/api/v1/todos", token);
        create.Content = JsonContent.Create(new { title = "CSRF target", priority = "Low" });
        using HttpResponseMessage created = await Client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri todo = created.Headers.Location!;

        using HttpResponseMessage createWithoutToken = await Client.PostAsJsonAsync("/api/v1/todos",
            new { title = "Missing token", priority = "Low" });
        await AssertAntiforgeryRejected(createWithoutToken);

        using HttpRequestMessage update = new(HttpMethod.Patch, todo);
        update.Headers.Add("If-Match", "W/\"1\"");
        update.Content = JsonContent.Create(new { title = "Updated without token" });
        using HttpResponseMessage updateWithoutToken = await Client.SendAsync(update);
        await AssertAntiforgeryRejected(updateWithoutToken);

        using HttpResponseMessage completeWithoutToken = await Client.PostAsync($"{todo}/complete", null);
        await AssertAntiforgeryRejected(completeWithoutToken);

        using HttpResponseMessage reopenWithoutToken = await Client.PostAsync($"{todo}/reopen", null);
        await AssertAntiforgeryRejected(reopenWithoutToken);

        using HttpResponseMessage deleteWithoutToken = await Client.DeleteAsync(todo);
        await AssertAntiforgeryRejected(deleteWithoutToken);

        using HttpRequestMessage ownerDelete = new(HttpMethod.Delete, todo);
        ownerDelete.Headers.Add("X-XSRF-TOKEN", token);
        using HttpResponseMessage deleted = await Client.SendAsync(ownerDelete);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using HttpResponseMessage restoreWithoutToken = await Client.PostAsync($"{todo}/restore", null);
        await AssertAntiforgeryRejected(restoreWithoutToken);

        using HttpResponseMessage logoutWithoutToken = await Client.PostAsync("/api/v1/auth/logout", null);
        await AssertAntiforgeryRejected(logoutWithoutToken);

        using HttpResponseMessage passwordWithoutToken = await Client.PutAsJsonAsync("/api/v1/me/password",
            new { currentPassword = "Strong Password 123", newPassword = "Another Strong Password 123" });
        await AssertAntiforgeryRejected(passwordWithoutToken);
    }

    [Fact]
    public async Task AnonymousIdentityEndpointsRemainExemptFromAntiforgery()
    {
        const string email = "anonymous-csrf@example.com";
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "No CSRF Needed" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);
        var registration = await registered.Content.ReadFromJsonAsync<RegisterResponse>();
        Assert.NotNull(registration);

        string confirmationToken = Factory.EmailSender.ConfirmationTokenFor(email);
        using HttpResponseMessage confirmed = await Client.PostAsJsonAsync("/api/v1/auth/confirm-email",
            new { userId = registration!.UserId, token = confirmationToken });
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);

        using HttpResponseMessage resetRequested = await Client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email });
        Assert.Equal(HttpStatusCode.Accepted, resetRequested.StatusCode);
    }

    private static HttpRequestMessage Post(string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        return request;
    }

    private static async Task AssertAntiforgeryRejected(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>();
        Assert.Equal("antiforgery_invalid", problem?.Code);
    }

    private sealed record ProblemResponse(string Code);
}
