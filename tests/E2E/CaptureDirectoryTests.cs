using Xunit;

namespace E2E;

/// <summary>Guards the capture-directory ownership rules ported from Playwright.</summary>
[Collection(E2ECollection.Name)]
public sealed class CaptureDirectoryTests
{
    [Fact]
    public void Rejects_outside_capture_markers_and_preserves_the_outside_sentinel_directory()
    {
        string outsideDirectory = Path.Combine(
            TestPaths.RepositoryRoot, "tests", "E2E", $".outside-capture-{Guid.NewGuid()}");
        string markerPath = Path.Combine(outsideDirectory, "emails.jsonl");
        string sentinelPath = Path.Combine(outsideDirectory, "sentinel.txt");
        string externalOwnerToken = Guid.NewGuid().ToString();

        string? previousMarker = Environment.GetEnvironmentVariable(CaptureDirectory.MarkerPathVariable);
        string? previousOwnerToken = Environment.GetEnvironmentVariable(CaptureDirectory.OwnerTokenVariable);

        Directory.CreateDirectory(outsideDirectory);
        File.WriteAllText(markerPath, string.Empty);
        File.WriteAllText(sentinelPath, "preserve");
        Environment.SetEnvironmentVariable(CaptureDirectory.MarkerPathVariable, markerPath);
        Environment.SetEnvironmentVariable(CaptureDirectory.OwnerTokenVariable, externalOwnerToken);

        try
        {
            Assert.Throws<InvalidOperationException>(() => CaptureDirectory.Resolve(markerPath, externalOwnerToken));
            Assert.Throws<InvalidOperationException>(() => CaptureDirectory.RemoveFromEnvironment());
            Assert.True(Directory.Exists(outsideDirectory));
            Assert.Equal("preserve", File.ReadAllText(sentinelPath));
        }
        finally
        {
            Environment.SetEnvironmentVariable(CaptureDirectory.MarkerPathVariable, previousMarker);
            Environment.SetEnvironmentVariable(CaptureDirectory.OwnerTokenVariable, previousOwnerToken);
            Directory.Delete(outsideDirectory, recursive: true);
        }
    }

    [Fact]
    public void Removes_a_direct_per_run_capture_directory_owned_by_this_run()
    {
        CaptureRun captureRun = CaptureDirectory.Resolve(null, null);
        CaptureDirectory.Remove(captureRun.CapturePath, captureRun.OwnerToken);
        Assert.False(Directory.Exists(captureRun.Directory));
    }
}
