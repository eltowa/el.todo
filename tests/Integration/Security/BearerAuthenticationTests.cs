using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Microsoft.AspNetCore.Mvc.Testing;

using Xunit;

namespace Integration.Security;

[Collection("Postgres")]
[Trait("Category", "Security")]
public sealed class BearerAuthenticationTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task BearerTokenAuthenticatesStateChangingRoutesWithoutCookiesOrAntiforgery()
    {
        LoginResponse tokens = await RegisterLoginWithTokensAsync("bearer-lifecycle@example.com");

        using HttpClient bearer = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);

        using HttpResponseMessage currentUser = await bearer.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, currentUser.StatusCode);

        using HttpResponseMessage created = await bearer.PostAsJsonAsync("/api/v1/todos",
            new { title = "Bearer todo", priority = "Low" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri todo = created.Headers.Location!;

        using HttpResponseMessage detail = await bearer.GetAsync(todo);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        string etag = detail.Headers.ETag!.ToString();

        using HttpRequestMessage update = new(HttpMethod.Patch, todo);
        update.Headers.TryAddWithoutValidation("If-Match", etag);
        update.Content = JsonContent.Create(new { title = "Updated without CSRF" });
        using HttpResponseMessage updated = await bearer.SendAsync(update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        using HttpResponseMessage completed = await bearer.PostAsync($"{todo}/complete", null);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);

        using HttpResponseMessage reopened = await bearer.PostAsync($"{todo}/reopen", null);
        Assert.Equal(HttpStatusCode.OK, reopened.StatusCode);

        using HttpResponseMessage deleted = await bearer.DeleteAsync(todo);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using HttpResponseMessage restored = await bearer.PostAsync($"{todo}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);

        using HttpResponseMessage logout = await bearer.PostAsync("/api/v1/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using HttpResponseMessage afterLogout = await bearer.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.Unauthorized, afterLogout.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenRotatesAndRejectsThePreviousToken()
    {
        LoginResponse tokens = await RegisterLoginWithTokensAsync("bearer-refresh@example.com");

        using HttpResponseMessage first = await Client.PostAsJsonAsync("/api/v1/auth/refresh",
            new { refreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        LoginResponse rotated = (await first.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.NotEqual(tokens.RefreshToken, rotated.RefreshToken);
        Assert.NotEqual(tokens.AccessToken, rotated.AccessToken);

        using HttpResponseMessage reused = await Client.PostAsJsonAsync("/api/v1/auth/refresh",
            new { refreshToken = tokens.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, reused.StatusCode);

        using HttpClient bearer = Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rotated.AccessToken);
        using HttpResponseMessage currentUser = await bearer.GetAsync("/api/v1/me");
        Assert.Equal(HttpStatusCode.OK, currentUser.StatusCode);
    }

    [Fact]
    public async Task AnonymousIdentityEndpointsDoNotNeedAntiforgery()
    {
        const string email = "anonymous-no-csrf@example.com";
        using HttpResponseMessage registered = await Client.PostAsJsonAsync("/api/v1/auth/register",
            new { email, password = "Strong Password 123", displayName = "No CSRF Needed" });
        Assert.Equal(HttpStatusCode.Created, registered.StatusCode);

        using HttpResponseMessage forgot = await Client.PostAsJsonAsync("/api/v1/auth/forgot-password",
            new { email });
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);
    }

    private async Task<LoginResponse> RegisterLoginWithTokensAsync(string email)
    {
        await RegisterLoginAsync(email);
        using HttpResponseMessage login = await Client.PostAsJsonAsync("/api/v1/auth/login",
            new { email, password = "Strong Password 123", persistent = false });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return (await login.Content.ReadFromJsonAsync<LoginResponse>())!;
    }

    private sealed record LoginResponse(
        string AccessToken,
        string RefreshToken,
        DateTimeOffset ExpiresAt,
        bool Persistent);
}
