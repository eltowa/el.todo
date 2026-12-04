namespace AppHost.Tests.Fixtures;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppHostCollection : ICollectionFixture<AppHostFixture>
{
    public const string Name = nameof(AppHostCollection);
}