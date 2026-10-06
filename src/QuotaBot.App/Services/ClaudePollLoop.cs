using System.Diagnostics;
using QuotaBot.Core.Claude;

namespace QuotaBot.App.Services;

/// <summary>Is Claude Code Connected (spec §3.2)?</summary>
public static class ClaudeConnection
{
    /// <summary>
    /// Connected iff the global state file has an OAuth account (decision 020). Polling, the CLI and the
    /// last <c>/usage</c> outcome no longer matter: the cache source works without them.
    /// </summary>
    public static (bool Connected, string? Reason) Decide(string? accountUuid) =>
        accountUuid is null ? (false, "not logged in") : (true, null);
}

/// <summary>
/// The Claude polling loop: poll, then wait an interval. After a <c>LoggedOut</c> outcome it pauses.
/// The pause is armed when the logout is detected, so a /login during the same interval is not missed.
/// On a state-file change during the pause it first re-reads Claude Code's cache (no spawn). Only if
/// that cache was not refreshed after the logout does it poll again, and never sooner than the minimum
/// gap after the previous poll; changes during that wait coalesce into one deferred poll. Polls run
/// one at a time, and the state file is always read off the calling thread.
/// </summary>
internal sealed class ClaudePollLoop(
    Func<CancellationToken, Task<PollReport>> poll,
    Func<ClaudeUsageCacheState> readCache,
    Func<CancellationToken, Task<bool>> waitInterval,
    Func<DateTimeOffset> clock,
    TimeSpan minGap,
    Func<TimeSpan, CancellationToken, Task> delay)
{
    private TaskCompletionSource? _stateChanged;
    private DateTimeOffset _loggedOutAt;
    private DateTimeOffset _lastPoll = DateTimeOffset.MinValue;

    /// <summary>max(5 min, interval / 3): the least time between polls while logged out.</summary>
    public static TimeSpan MinGap(TimeSpan pollInterval) =>
        TimeSpan.FromTicks(Math.Max(TimeSpan.FromMinutes(5).Ticks, pollInterval.Ticks / 3));

    /// <summary>
    /// Raised after every poll, and after a cache-hit resume as a <c>UsedCache</c> report. Carries the
    /// account read back from the state file and the whole poll's duration (cache read plus any spawn).
    /// </summary>
    public event Action<PollReport, string?, TimeSpan>? Polled;

    /// <summary>Raised when a logout pause ends, by a cache hit or by a poll that was not LoggedOut.</summary>
    public event Action? Resumed;

    public bool LoggedOut { get; private set; }

    /// <summary>Called by the state-file watcher (any thread).</summary>
    public void StateFileChanged() => _stateChanged?.TrySetResult();

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                var stopwatch = Stopwatch.StartNew();
                _lastPoll = clock();
                var report = await poll(ct);
                var outcome = report.Command?.Outcome;
                // A sign-out during the poll must reach the hub even after a cancel (B1), so the account
                // read can neither throw nor be cancelled.
                var account = await Task.Run(() => TryReadAccount(readCache));
                stopwatch.Stop();
                if (ct.IsCancellationRequested)
                {
                    if (outcome == UsageCommandOutcome.SignedOutDuringPoll)
                        Polled?.Invoke(report, account, stopwatch.Elapsed);
                    return;
                }

                var wasLoggedOut = LoggedOut;
                if (outcome == UsageCommandOutcome.LoggedOut)
                {
                    LoggedOut = true;
                    _loggedOutAt = clock();
                    _stateChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                else
                {
                    LoggedOut = false;
                }

                Polled?.Invoke(report, account, stopwatch.Elapsed);
                if (wasLoggedOut && !LoggedOut)
                    Resumed?.Invoke();
                // SentToModel and SignedOutDuringPoll end polling; CliNotFound pauses it until settings change.
                if (outcome is UsageCommandOutcome.SentToModel or UsageCommandOutcome.SignedOutDuringPoll or UsageCommandOutcome.CliNotFound)
                    return;

                if (LoggedOut && await WaitForLoginAsync(ct))
                    continue; // poll now
                if (!await waitInterval(ct))
                    return;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string? TryReadAccount(Func<ClaudeUsageCacheState> readCache) => TryRead(readCache)?.AccountUuid;

    private static ClaudeUsageCacheState? TryRead(Func<ClaudeUsageCacheState> readCache)
    {
        try
        {
            return readCache();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
            or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <returns>True to poll now; false when the pause ended on a cache hit.</returns>
    private async Task<bool> WaitForLoginAsync(CancellationToken ct)
    {
        var changed = _stateChanged!;
        if (await TryResumeFromCacheAsync(ct))
            return false;
        await changed.Task.WaitAsync(ct);
        // Re-arm first, so later events coalesce into this round.
        _stateChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (await TryResumeFromCacheAsync(ct))
            return false;

        var wait = _lastPoll + minGap - clock();
        if (wait > TimeSpan.Zero)
        {
            await delay(wait, ct);
            if (await TryResumeFromCacheAsync(ct))
                return false;
        }
        return true;
    }

    private async Task<bool> TryResumeFromCacheAsync(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        // An unreadable (half-written) state file is not a resume; wait for the next change.
        var cache = await Task.Run(() => TryRead(readCache), ct);
        ct.ThrowIfCancellationRequested();
        if (cache is null || cache.AccountUuid is null || cache.Cached is null || cache.Cached.ObservedAt <= _loggedOutAt)
            return false;

        LoggedOut = false;
        var report = new PollReport(PollDecision.UsedCache, clock() - cache.Cached.ObservedAt, null, cache.Cached);
        Polled?.Invoke(report, cache.AccountUuid, stopwatch.Elapsed);
        Resumed?.Invoke();
        return true;
    }
}
