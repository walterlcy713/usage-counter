namespace UsageCounter.Core.Antigravity;

/// <summary>
/// Strips Antigravity host-session variables (language server address, CSRF token, conversation/project IDs)
/// so a spawned <c>agy usage --json</c> runs standalone even when UsageCounter is launched from an Antigravity terminal.
/// </summary>
public static class AntigravityChildEnvironment
{
    public static void Sanitize(IDictionary<string, string?> environment)
    {
        var hostVariables = environment.Keys
            .Where(name => name.StartsWith("ANTIGRAVITY_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var name in hostVariables)
            environment.Remove(name);
    }
}
