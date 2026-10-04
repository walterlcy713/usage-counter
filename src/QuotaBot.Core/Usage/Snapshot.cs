namespace QuotaBot.Core.Usage;

public enum Provider
{
    ClaudeCode,
    Codex,
}

/// <summary>How a Snapshot was obtained — kept so a fresher, more direct source can win.</summary>
public enum SnapshotSource
{
    StatusLine,
    ClaudeUsageCache,
    ClaudeUsageCommand,
    CodexRollout,
}

/// <param name="Id">Stable key, e.g. <c>five_hour</c>, <c>seven_day</c>, <c>seven_day_sonnet</c>.</param>
/// <param name="UsedPercent">0–100 (may exceed 100 for spend limits).</param>
public sealed record Window(string Id, double UsedPercent, DateTimeOffset? ResetsAt);

public sealed record Snapshot(
    Provider Provider,
    DateTimeOffset ObservedAt,
    SnapshotSource Source,
    IReadOnlyList<Window> Windows);
