using AppHost.Tests.Fixtures;

namespace AppHost.Tests.Topology;

[Collection(AppHostCollection.Name)]
public sealed class AppHostTopologyTests
{
    private readonly AppHostFixture _fixture;

    public AppHostTopologyTests(AppHostFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void AppHost_RegistersExpectedResources()
    {
        var resourceNames = _fixture.Builder.Resources
            .Select(resource => resource.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        Assert.Contains("api", resourceNames);
        Assert.Contains("cache", resourceNames);
        Assert.Contains("postgres", resourceNames);
        Assert.Contains("database", resourceNames);
    }
}