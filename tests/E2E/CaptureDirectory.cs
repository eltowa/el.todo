using System.Text.RegularExpressions;

namespace E2E;

/// <summary>
/// Owns the per-run email-capture directory used by the E2E AppHost. A run
/// directory is only ever created, reused or removed when it is a direct,
/// canonical child of the capture root and is owned by the current run's random
/// token. This prevents a stale or hostile marker from deleting an unrelated
/// directory. Ported from the former Playwright TypeScript helper.
/// </summary>
internal static class CaptureDirectory
{
    public const string MarkerPathVariable = "E2E_CAPTURE_MARKER_PATH";
    public const string OwnerTokenVariable = "E2E_CAPTURE_OWNER_TOKEN";
    public const string ApiPathVariable = "TODO_E2E_EMAIL_CAPTURE_PATH";

    private const string OwnerFileName = ".e2e-owner";
    private const string CaptureFileName = "emails.jsonl";

    private static readonly Regex RunDirectoryName = new(
        "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static string Root => Path.Combine(TestPaths.RepositoryRoot, "tests", "E2E", ".e2e-capture");

    /// <summary>Reuses a validated run when markers are supplied, otherwise creates one.</summary>
    public static CaptureRun Resolve(string? capturePath, string? ownerToken)
    {
        if (capturePath is null && ownerToken is null)
        {
            return Create();
        }

        if (string.IsNullOrEmpty(capturePath) || string.IsNullOrEmpty(ownerToken))
        {
            throw new InvalidOperationException("Both E2E capture markers are required.");
        }

        Validate(capturePath, ownerToken);
        return new CaptureRun(Path.GetDirectoryName(capturePath)!, capturePath, ownerToken);
    }

    public static void Remove(string capturePath, string ownerToken)
    {
        string directory = Validate(capturePath, ownerToken);
        Directory.Delete(directory, recursive: true);
    }

    /// <summary>Removes the capture run named by the marker environment variables, if any.</summary>
    public static void RemoveFromEnvironment()
    {
        string? capturePath = Environment.GetEnvironmentVariable(MarkerPathVariable);
        string? ownerToken = Environment.GetEnvironmentVariable(OwnerTokenVariable);
        if (capturePath is null && ownerToken is null)
        {
            return;
        }

        if (string.IsNullOrEmpty(capturePath) || string.IsNullOrEmpty(ownerToken))
        {
            throw new InvalidOperationException("Both E2E capture markers are required for teardown.");
        }

        Remove(capturePath, ownerToken);
    }

    private static CaptureRun Create()
    {
        string root = EnsureRoot();
        string directory = Path.Combine(root, Guid.NewGuid().ToString());
        Directory.CreateDirectory(directory);
        SetMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        string capturePath = Path.Combine(directory, CaptureFileName);
        string ownerToken = Guid.NewGuid().ToString();
        string ownerPath = Path.Combine(directory, OwnerFileName);
        try
        {
            File.WriteAllText(ownerPath, ownerToken);
            SetMode(ownerPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.WriteAllText(capturePath, string.Empty);
            SetMode(capturePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch
        {
            Directory.Delete(directory, recursive: true);
            throw;
        }

        return new CaptureRun(directory, capturePath, ownerToken);
    }

    private static string Validate(string capturePath, string ownerToken)
    {
        string root = EnsureRoot();
        if (!Path.IsPathFullyQualified(capturePath) || Path.GetFullPath(capturePath) != capturePath)
        {
            throw new InvalidOperationException("The capture marker must be an absolute canonical path.");
        }

        string directory = Path.GetDirectoryName(capturePath)!;
        if (Path.GetFileName(capturePath) != CaptureFileName
            || Path.GetDirectoryName(directory) != root
            || !RunDirectoryName.IsMatch(Path.GetFileName(directory)))
        {
            throw new InvalidOperationException(
                "The capture marker must be in a direct per-run child of the canonical capture root.");
        }

        var directoryInfo = new DirectoryInfo(directory);
        if (!directoryInfo.Exists || IsLink(directoryInfo) || ResolveLink(directory) != directory)
        {
            throw new InvalidOperationException("The capture run directory is not a canonical directory.");
        }

        string ownerPath = Path.Combine(directory, OwnerFileName);
        var ownerInfo = new FileInfo(ownerPath);
        var captureInfo = new FileInfo(capturePath);
        if (!ownerInfo.Exists
            || IsLink(ownerInfo)
            || !captureInfo.Exists
            || IsLink(captureInfo)
            || File.ReadAllText(ownerPath) != ownerToken)
        {
            throw new InvalidOperationException("The capture directory is not owned by this E2E run.");
        }

        return directory;
    }

    private static string EnsureRoot()
    {
        Directory.CreateDirectory(Root);
        SetMode(Root, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var info = new DirectoryInfo(Root);
        if (!info.Exists || IsLink(info) || ResolveLink(Root) != Root)
        {
            throw new InvalidOperationException("The canonical E2E capture root is not a real directory.");
        }

        return Root;
    }

    private static bool IsLink(FileSystemInfo info) => (info.Attributes & FileAttributes.ReparsePoint) != 0;

    private static string ResolveLink(string path) =>
        new DirectoryInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? path;

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, mode);
        }
    }
}

internal sealed record CaptureRun(string Directory, string CapturePath, string OwnerToken);
