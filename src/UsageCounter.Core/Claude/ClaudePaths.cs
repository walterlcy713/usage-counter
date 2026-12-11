namespace UsageCounter.Core.Claude;

public static class ClaudePaths
{
    /// <summary>
    /// Claude Code keeps its global state file at <c>~/.claude.json</c>, or inside
    /// <c>CLAUDE_CONFIG_DIR</c> when that is set.
    /// <c>configDirOverride</c> (settings.advanced.claudeConfigDir) wins over both.
    /// </summary>
    public static string GlobalStateFile(string? configDirOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(configDirOverride))
            return Path.Combine(configDirOverride, ".claude.json");

        var configDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(configDir))
            return Path.Combine(configDir, ".claude.json");

        return Path.Combine(UserProfile(), ".claude.json");
    }

    /// <summary>
    /// The CLI's credentials file, <c>&lt;config dir&gt;\.credentials.json</c>: the config dir is
    /// <paramref name="configDirOverride"/>, else <c>CLAUDE_CONFIG_DIR</c>, else <c>~/.claude</c>.
    /// The path only: UsageCounter watches it for changes and never opens it.
    /// </summary>
    public static string CredentialsFile(string? configDirOverride = null)
    {
        if (!string.IsNullOrWhiteSpace(configDirOverride))
            return Path.Combine(configDirOverride, ".credentials.json");

        var configDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(configDir))
            return Path.Combine(configDir, ".credentials.json");

        return Path.Combine(UserProfile(), ".claude", ".credentials.json");
    }

    /// <summary>
    /// Finds the real <c>claude.exe</c>. Process.Start without a shell cannot run the npm
    /// <c>claude.cmd</c> shim, so for npm installs we resolve the binary behind it.
    /// </summary>
    public static string? FindCli()
    {
        var pathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dir in pathDirs)
        {
            var exe = Path.Combine(dir, "claude.exe");
            if (File.Exists(exe))
                return exe;

            if (File.Exists(Path.Combine(dir, "claude.cmd")))
            {
                var npmExe = Path.Combine(dir, "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe");
                if (File.Exists(npmExe))
                    return npmExe;
            }
        }

        var nativeInstall = Path.Combine(UserProfile(), ".local", "bin", "claude.exe");
        return File.Exists(nativeInstall) ? nativeInstall : null;
    }

    private static string UserProfile() =>
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
}
