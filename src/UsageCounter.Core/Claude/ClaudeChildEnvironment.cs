namespace UsageCounter.Core.Claude;

/// <summary>
/// When UsageCounter itself was started from inside a Claude Code session (a terminal tab in the
/// Desktop app, a dev run), it inherits that session's host variables — session ids, messaging
/// sockets, "host refreshes auth" flags. A spawned CLI must run as a standalone login, so those
/// are removed. The user's own settings (CLAUDE_CONFIG_DIR, proxies, git-bash path) are kept.
/// </summary>
public static class ClaudeChildEnvironment
{
    private static readonly string[] KeptClaudeCodeVariables =
        ["CLAUDE_CODE_GIT_BASH_PATH", "CLAUDE_CODE_USE_BEDROCK", "CLAUDE_CODE_USE_VERTEX"];

    public static void Sanitize(IDictionary<string, string?> environment)
    {
        if (!environment.ContainsKey("CLAUDECODE"))
            return;

        var hostVariables = environment.Keys.Where(IsHostVariable).ToList();
        foreach (var name in hostVariables)
            environment.Remove(name);
    }

    private static bool IsHostVariable(string name)
    {
        if (KeptClaudeCodeVariables.Contains(name, StringComparer.OrdinalIgnoreCase))
            return false;

        return name.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CLAUDE_PID", StringComparison.OrdinalIgnoreCase)
            || name.Equals("CLAUDE_EFFORT", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("CLAUDE_AGENT_SDK_", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("CLAUDE_PREVIEW_", StringComparison.OrdinalIgnoreCase);
    }
}
