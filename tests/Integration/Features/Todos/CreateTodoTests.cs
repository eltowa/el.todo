using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using Integration.Fixtures;

using Xunit;

namespace Integration.Features.Todos;

[Collection("Postgres")]
public sealed class CreateTodoTests(PostgresApiFixture fixture) : TodoTestBase(fixture)
{
    [Fact]
    public async Task CreateAcceptsTitleAndDescriptionMaximumsAndRejectsAdjacentInvalidLengths()
    {
        await RegisterLoginAsync("create-boundaries@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        using HttpRequestMessage valid = new(HttpMethod.Post, "/api/v1/todos");
        valid.Headers.Add("X-XSRF-TOKEN", antiforgery);
        valid.Content = JsonContent.Create(new
        {
            title = new string('t', 200),
            description = new string('d', 10_000),
            priority = "Medium"
        });
        using HttpResponseMessage validResponse = await Client.SendAsync(valid);
        Assert.Equal(HttpStatusCode.Created, validResponse.StatusCode);
        Assert.NotNull(validResponse.Headers.Location);

        using HttpRequestMessage invalidTitle = new(HttpMethod.Post, "/api/v1/todos");
        invalidTitle.Headers.Add("X-XSRF-TOKEN", antiforgery);
        invalidTitle.Content = JsonContent.Create(new { title = new string('t', 201), priority = "Medium" });
        using HttpResponseMessage invalidTitleResponse = await Client.SendAsync(invalidTitle);
        Assert.Equal(HttpStatusCode.BadRequest, invalidTitleResponse.StatusCode);

        using HttpRequestMessage invalidDescription = new(HttpMethod.Post, "/api/v1/todos");
        invalidDescription.Headers.Add("X-XSRF-TOKEN", antiforgery);
        invalidDescription.Content = JsonContent.Create(new
        {
            title = "Valid",
            description = new string('d', 10_001),
            priority = "Medium"
        });
        using HttpResponseMessage invalidDescriptionResponse = await Client.SendAsync(invalidDescription);
        Assert.Equal(HttpStatusCode.BadRequest, invalidDescriptionResponse.StatusCode);
    }

    [Fact]
    public async Task CreateRequiresAuthenticationButNotAntiforgery()
    {
        using HttpResponseMessage unauthenticated = await Client.PostAsJsonAsync("/api/v1/todos",
            new { title = "Private", priority = "Low" });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        await RegisterLoginAsync("create-no-csrf@example.com");
        using HttpResponseMessage created = await Client.PostAsJsonAsync("/api/v1/todos",
            new { title = "No CSRF header", priority = "Low" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    [Fact]
    public async Task CreateRejectsNumericAndOutOfRangeEnums()
    {
        await RegisterLoginAsync("create-enums@example.com");
        string antiforgery = await IssueAntiforgeryTokenAsync();

        foreach (string json in new[]
        {
            """{"title":"Numeric","priority":999}""",
            """{"title":"Numeric","priority":1}"""
        })
        {
            using HttpRequestMessage request = new(HttpMethod.Post, "/api/v1/todos");
            request.Headers.Add("X-XSRF-TOKEN", antiforgery);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    private sealed record ProblemResponse(string Code, string CorrelationId);
}
