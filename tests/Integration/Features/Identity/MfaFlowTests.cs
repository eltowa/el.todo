using System.Net;
using System.Net.Http.Json;

using Integration.Features.Todos;
using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Identity;

/// <summary>Covers the MFA setup/enable/disable error and success branches.</summary>
[Collection("Postgres")]
[Trait("Category", "Mfa")]
public sealed class MfaFlowTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task Mfa_setup_and_error_branches()
    {
        await RegisterLoginAsync("mfa-flow@example.com");
        string token = await IssueAntiforgeryTokenAsync();

        // Wrong password is rejected.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/me/mfa/setup", token, new { password = "wrong" })).StatusCode);
        // Correct password returns a shared key.
        using HttpResponseMessage setup = await PostJsonAsync("/api/v1/me/mfa/setup", token, new { password = "Strong Password 123" });
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        string setupJson = await setup.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("sharedKey", setupJson);

        // Enabling with an invalid code fails.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/me/mfa/enable", token, new { code = "000000" })).StatusCode);

        // Recovery codes require MFA to be enabled first.
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync("/api/v1/me/mfa/recovery-codes", token, new { password = "Strong Password 123" })).StatusCode);

        // Disabling MFA when it is not enabled fails.
        using HttpResponseMessage disable = await DeleteJsonAsync("/api/v1/me/mfa", token, new { password = "Strong Password 123", code = "000000" });
        Assert.True(disable.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> DeleteJsonAsync(string path, string token, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, path);
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Content = JsonContent.Create(body);
        return await Client.SendAsync(request);
    }
}
