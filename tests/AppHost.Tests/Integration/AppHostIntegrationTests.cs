using System.Net;

using AppHost.Tests.Fixtures;

namespace AppHost.Tests.Integration;

[Collection(AppHostCollection.Name)]
public sealed class AppHostIntegrationTests
{
    private readonly AppHostFixture _fixture;

    public AppHostIntegrationTests(AppHostFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AppHost_StartsAndApiBecomesHealthy()
    {
        using var timeout =
            new CancellationTokenSource(TimeSpan.FromMinutes(3));

        var app = await _fixture.StartApplicationAsync(timeout.Token);

        using var client = app.CreateHttpClient("api");

        using var response = await client.GetAsync(
            "/health",
            timeout.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}