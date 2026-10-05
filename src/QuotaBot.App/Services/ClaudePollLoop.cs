using QuotaBot.Core.Claude;

namespace QuotaBot.App.Services;

/// <summary>Is Claude Code Connected (spec §3.2)?</summary>
public static class ClaudeConnection
{
    /// <param name="lastOutcome">The last <c>/usage</c> outcome; pass SentToModel for the rest of the session once seen.</param>
    public static (bool Connected, string? Reason) Decide(bool cliFound, string? accountUuid, bool pollingOn, UsageCommandOutcome? lastOutcome)
    {
        if (lastOutcome == UsageCommandOutcome.SentToModel)
            return (false, "disabled after unexpected model call");
        if (!pollingOn)
            return (false, "Claude usage polling is off");
        if (!cliFound || lastOutcome == UsageCommandOutcome.CliNotFound)
            return (false, "claude CLI not found");
        if (accountUuid is null)
            return (false, "not logged in");
        // A LoggedOut outcome with the account still present stays Connected, so the Card can show the notice.
        return (true, null);
    }
}

/// <summary>
/// The Claude polling loop: poll, then wait an interval. After a <c>LoggedOut</c> outcome it pauses
/// until Claude Code's state file changes, or until its cache shows a refresh after the logout.
/// The pause is armed when the logout is detected, so a /login during the same interval is not missed.
/// </summary>
internal sealed class ClaudePollLoop(
    Func<CancellationToken, Task<PollReport>> poll,
    Func<ClaudeUsageCacheState> readCache,
    Func<CancellationToken, Task<bool>> waitInterval,
    Func<DateTimeOffset> clock)
{
    private TaskCompletionSource? _stateChanged;
    private DateTimeOffset _loggedOutAt;

    /// <summary>Raised after every poll with the account read back from the state file.</summary>
    public event Action<PollReport, string?>? Polled;

    public bool LoggedOut { get; private set; }

    /// <summary>Called by the state-file watcher (any thread).</summary>
    public void StateFileChanged() => _stateChanged?.TrySetResult();

    public async Task RunAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                var report = await poll(ct);
                ct.ThrowIfCancellationRequested();
                var outcome = report.Command?.Outcome;
                if (outcome == UsageCommandOutcome.LoggedOut && !LoggedOut)
                {
                    LoggedOut = true;
                    _loggedOutAt = clock();
                    _stateChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                else if (outcome is not null && outcome != UsageCommandOutcome.LoggedOut)
                {
                    LoggedOut = false;
                }

                Polled?.Invoke(report, readCache().AccountUuid);
                if (outcome == UsageCommandOutcome.SentToModel)
                    return;

                if (LoggedOut)
                    await WaitForLoginAsync(ct);
                else if (!await waitInterval(ct))
                    return;
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task WaitForLoginAsync(CancellationToken ct)
    {
        var changed = _stateChanged!;
        var cache = readCache();
        if (cache.AccountUuid is null || cache.Cached is null || cache.Cached.ObservedAt <= _loggedOutAt)
            await changed.Task.WaitAsync(ct);
        // Re-arm before the next poll; a LoggedOut outcome again keeps us paused.
        _stateChanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        LoggedOut = false;
    }
}
