namespace UsageCounter.Core.Usage;

public enum Provider
{
    ClaudeCode,
    Codex,
    AntigravityGemini,
    AntigravityClaude,
}

/// <summary>How a Snapshot was obtained — kept so a fresher, more direct source can win.</summary>
public enum SnapshotSource
{
    StatusLine,
    ClaudeUsageCache,
    ClaudeUsageCommand,
    CodexRollout,
    AntigravityUsageCommand,
}

/// <param name="Id">Stable key, e.g. <c>five_hour</c>, <c>seven_day</c>, <c>seven_day_sonnet</c>.</param>
/// <param name="UsedPercent">0–100 (may exceed 100 for spend limits).</param>
/// <param name="LengthMinutes">Window length, e.g. 300 or 10080; null when unknown.</param>
public sealed record Window(string Id, double UsedPercent, DateTimeOffset? ResetsAt, int? LengthMinutes = null)
{
    /// <summary>Length of the well-known Claude Window ids: <c>five_hour</c> 300, <c>seven_day*</c> 10080.</summary>
    public static int? KnownLength(string id) =>
        id == "five_hour" ? 300 : id == "seven_day" || id.StartsWith("seven_day_", StringComparison.Ordinal) ? 10080 : null;
}

public sealed record Snapshot(
    Provider Provider,
    DateTimeOffset ObservedAt,
    SnapshotSource Source,
    IReadOnlyList<Window> Windows);
