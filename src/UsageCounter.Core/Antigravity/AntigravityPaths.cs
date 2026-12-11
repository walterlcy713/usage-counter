namespace UsageCounter.Core.Antigravity;

public static class AntigravityPaths
{
    /// <summary>Root directory for Antigravity local state (<c>~/.gemini</c>, or <c>settings.advanced.antigravityHome</c>).</summary>
    public static string Home(string? homeOverride = null) =>
        !string.IsNullOrWhiteSpace(homeOverride)
            ? Path.GetFullPath(homeOverride)
            : Path.Combine(UserProfile(), ".gemini");

    /// <summary>Directories where Antigravity writes conversation brain files (watched for activity only).</summary>
    public static IReadOnlyList<string> BrainDirs(string home) =>
    [
        Path.Combine(home, "antigravity", "brain"),
        Path.Combine(home, "antigravity-cli", "brain"),
    ];

    /// <summary>Finds <c>agy.exe</c> via override, <c>PATH</c>, or standard per-user install locations.</summary>
    public static string? FindCli(string? cliPathOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(cliPathOverride))
            return File.Exists(cliPathOverride) ? cliPathOverride : null;

        var exeName = OperatingSystem.IsWindows() ? "agy.exe" : "agy";
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dir in pathDirs)
        {
            var candidate = Path.Combine(dir, exeName);
            if (File.Exists(candidate))
                return candidate;
        }

        if (OperatingSystem.IsWindows())
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrEmpty(localAppData))
            {
                var agyBin = Path.Combine(localAppData, "agy", "bin", "agy.exe");
                if (File.Exists(agyBin))
                    return agyBin;
            }
        }

        var geminiBin = Path.Combine(UserProfile(), ".gemini", "antigravity", "bin", exeName);
        return File.Exists(geminiBin) ? geminiBin : null;
    }

    private static string UserProfile() =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
