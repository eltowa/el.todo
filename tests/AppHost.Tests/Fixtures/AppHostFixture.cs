using Aspire.Hosting;
using Aspire.Hosting.Testing;

namespace AppHost.Tests.Fixtures;

/// <summary>
/// Creates the AppHost model once and starts it on demand so every test in the
/// collection shares the same instance.
/// </summary>
public sealed class AppHostFixture : IAsyncLifetime, IAsyncDisposable
{
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(3);

    private readonly SemaphoreSlim _startupLock = new(1, 1);
    private IDistributedApplicationTestingBuilder? _builder;
    private DistributedApplication? _application;

    public IDistributedApplicationTestingBuilder Builder =>
        _builder ?? throw new InvalidOperationException(
            "The AppHost fixture has not been initialized.");

    public async ValueTask InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(StartupTimeout);

        _builder = await DistributedApplicationTestingBuilder
            .CreateAsync<Projects.AppHost>(timeout.Token);
    }

    public async Task<DistributedApplication> StartApplicationAsync(
        CancellationToken cancellationToken)
    {
        await _startupLock.WaitAsync(cancellationToken);

        try
        {
            if (_application is not null)
            {
                return _application;
            }

            using var timeout =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(StartupTimeout);

            var application = await Builder.BuildAsync(timeout.Token);

            try
            {
                await application.StartAsync(timeout.Token);

                await application.ResourceNotifications
                    .WaitForResourceHealthyAsync("api", timeout.Token);

                _application = application;

                return application;
            }
            catch
            {
                await application.DisposeAsync();
                throw;
            }
        }
        finally
        {
            _startupLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_application is not null)
        {
            await _application.DisposeAsync();
        }

        if (_builder is not null)
        {
            await _builder.DisposeAsync();
        }

        _startupLock.Dispose();
    }
}