namespace Framework.Core.Config;

/// <summary>Resolves output folders relative to the repository root, so reports land in one place however the tests are started.</summary>
public static class PathResolver
{
    private static readonly Lazy<string> Root = new(FindRepoRoot);

    /// <summary>The folder that contains AutomationFramework.sln (falls back to the test output folder).</summary>
    public static string RepoRoot => Root.Value;

    public static string Resolve(string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(RepoRoot, path));

    private static string FindRepoRoot()
    {
        var fromEnv = Environment.GetEnvironmentVariable("AF_REPO_ROOT");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;

        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (dir.GetFiles("*.sln").Length > 0 || dir.GetFiles("*.slnx").Length > 0)
                return dir.FullName;
        }

        return AppContext.BaseDirectory;
    }

    /// <summary>Makes a string safe for use as a file name.</summary>
    public static string SafeFileName(string value, int maxLength = 80)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
        return cleaned.Length > maxLength ? cleaned[..maxLength] : cleaned;
    }

    /// <summary>New evidence folder for one scenario attempt: Evidence:OutputDir/&lt;scenario&gt;_&lt;time&gt;_&lt;id&gt; (created on first write).</summary>
    public static string NewArtifactDir(FrameworkSettings settings, string scenarioName) =>
        System.IO.Path.Combine(Resolve(settings.Evidence.OutputDir),
            $"{SafeFileName(scenarioName, 60)}_{DateTime.Now:HHmmss}_{Guid.NewGuid().ToString("N")[..6]}");
}
