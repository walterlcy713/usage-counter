namespace UsageCounter.Core.Codex;

public static class CodexPaths
{
    /// <summary>The Codex home: the settings override, else <c>CODEX_HOME</c>, else <c>%USERPROFILE%\.codex</c>.</summary>
    public static string Home(string? overrideDir)
    {
        if (!string.IsNullOrEmpty(overrideDir))
            return overrideDir;
        var env = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (!string.IsNullOrEmpty(env))
            return env;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
    }

    public static bool IsConnected(string home) => Directory.Exists(Path.Combine(home, "sessions"));
}
