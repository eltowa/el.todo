using System.Diagnostics;

using Microsoft.Playwright;

using Xunit;

namespace E2E;

[CollectionDefinition(Name)]
public sealed class E2ECollection : ICollectionFixture<AppHostFixture>
{
    public const string Name = "E2E AppHost";
}

/// <summary>
/// Starts (or reuses) the Aspire AppHost, owns the per-run email-capture
/// directory, and exposes a Playwright API request context rooted at the API.
/// </summary>
public sealed class AppHostFixture : IAsyncLifetime
{
    private const string AppHostUrl = "https://localhost:7141";

    private IPlaywright? _playwright;
    private Process? _appHost;

    public IAPIRequestContext Request { get; private set; } = null!;
    public string CapturePath { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        CaptureRun captureRun = CaptureDirectory.Resolve(
            Environment.GetEnvironmentVariable(CaptureDirectory.MarkerPathVariable),
            Environment.GetEnvironmentVariable(CaptureDirectory.OwnerTokenVariable));
        CapturePath = captureRun.CapturePath;
        Environment.SetEnvironmentVariable(CaptureDirectory.MarkerPathVariable, captureRun.CapturePath);
        Environment.SetEnvironmentVariable(CaptureDirectory.OwnerTokenVariable, captureRun.OwnerToken);
        // The AppHost forwards this to the API as IdentityEmailCapture__Path and selects the E2E environment.
        Environment.SetEnvironmentVariable(CaptureDirectory.ApiPathVariable, captureRun.CapturePath);

        if (!await IsAppHostReadyAsync())
        {
            _appHost = StartAppHost();
            await WaitForAppHostAsync();
        }

        _playwright = await Microsoft.Playwright.Playwright.CreateAsync();
        Request = await _playwright.APIRequest.NewContextAsync(new APIRequestNewContextOptions
        {
            BaseURL = AppHostUrl,
            IgnoreHTTPSErrors = true,
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (Request is not null)
        {
            await Request.DisposeAsync();
        }

        _playwright?.Dispose();

        if (_appHost is not null)
        {
            try
            {
                _appHost.Kill(entireProcessTree: true);
                _appHost.WaitForExit(10_000);
            }
            catch
            {
                // Best effort: the process may already have exited.
            }

            _appHost.Dispose();
        }

        CaptureDirectory.RemoveFromEnvironment();
    }

    private static Process StartAppHost()
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = TestPaths.RepositoryRoot,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add("run");
        startInfo.ArgumentList.Add("--project");
        startInfo.ArgumentList.Add(Path.Combine(TestPaths.RepositoryRoot, "src", "AppHost", "AppHost.csproj"));
        startInfo.ArgumentList.Add("--no-launch-profile");
        return Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to start the Aspire AppHost.");
    }

    private static async Task WaitForAppHostAsync()
    {
        DateTime deadline = DateTime.UtcNow.AddMinutes(3);
        while (DateTime.UtcNow < deadline)
        {
            if (await IsAppHostReadyAsync())
            {
                return;
            }

            await Task.Delay(TimeSpan.FromSeconds(2));
        }

        throw new TimeoutException("The Aspire AppHost did not become ready within 3 minutes.");
    }

    private static async Task<bool> IsAppHostReadyAsync()
    {
        try
        {
            using var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback =
                    HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
            using HttpResponseMessage response = await client.GetAsync(
                $"{AppHostUrl}/api/v1/auth/antiforgery");
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}
