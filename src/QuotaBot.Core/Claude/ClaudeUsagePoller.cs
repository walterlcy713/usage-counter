using QuotaBot.Core.Usage;

namespace QuotaBot.Core.Claude;

public enum PollDecision
{
    /// <summary>Claude Code's cache was fresh enough; nothing was spawned.</summary>
    UsedCache,
    /// <summary>The cache was stale, so <c>/usage</c> was run.</summary>
    RanCommand,
    /// <summary>No OAuth login in the global state file; nothing was spawned.</summary>
    NotLoggedIn,
}

public sealed record PollReport(
    PollDecision Decision,
    TimeSpan? CacheAgeBefore,
    UsageCommandResult? Command,
    Snapshot? Snapshot);

/// <summary>
/// Opt-in Claude usage polling: prefer Claude Code's own cached Usage, and only spawn
/// <c>claude -p "/usage"</c> (which refreshes that cache) when the cache is older than
/// <paramref name="maxCacheAge"/>. Spawns are kept rare because each one may refresh the login.
/// </summary>
public sealed class ClaudeUsagePoller(string stateFile, ClaudeUsageCommand command, TimeSpan maxCacheAge)
{
    public async Task<PollReport> PollAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var before = ClaudeUsageCache.Read(stateFile);
        if (before.AccountUuid is null)
            return new PollReport(PollDecision.NotLoggedIn, null, null, null);

        var cacheAge = now - before.Cached?.ObservedAt;
        if (before.Cached is not null && cacheAge <= maxCacheAge)
            return new PollReport(PollDecision.UsedCache, cacheAge, null, before.Cached);

        var result = await command.RunAsync(cancellationToken);
        return new PollReport(PollDecision.RanCommand, cacheAge, result, SnapshotAfter(result, before.Cached, now));
    }

    /// <summary>
    /// A refreshed cache beats the text: it has exact Reset times, and the run can refresh it
    /// even when the text came back header-only. If the cache was not refreshed, a successful
    /// <c>/usage</c> silently answered from that same cache (its fallback when the endpoint
    /// fails), so the old observation time is the honest one.
    /// </summary>
    private Snapshot? SnapshotAfter(UsageCommandResult result, Snapshot? cachedBefore, DateTimeOffset now)
    {
        var after = ClaudeUsageCache.Read(stateFile).Cached;
        if (after is not null && (cachedBefore is null || after.ObservedAt > cachedBefore.ObservedAt))
            return after;

        if (result.Outcome != UsageCommandOutcome.Ok)
            return null;

        return cachedBefore
            ?? new Snapshot(Provider.ClaudeCode, now, SnapshotSource.ClaudeUsageCommand, result.Windows);
    }
}
