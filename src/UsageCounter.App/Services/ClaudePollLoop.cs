using System.Diagnostics;
using UsageCounter.Core.Claude;

namespace UsageCounter.App.Services;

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
/// The Claude polling loop: poll, then wait until a full interval after that poll (through the injected
/// clock and delay, so a poll right after a resume is never followed by a leftover tick). After a
/// <c>LoggedOut</c> outcome it pauses.
/// The pause is armed when the logout is detected, so a /login during the same interval is not missed.
/// On a state-file change during the pause it first re-reads Claude Code's cache (no spawn). Only if
/// that cache was not refreshed after the logout does it poll again, and never sooner than the minimum
/// gap after the previous poll; changes during that wait coalesce into one deferred poll. Polls run
/// one at a time, and the state file is always read off the calling thread.
/// After a <c>CliSignedOut</c> or <c>AuthUnknown</c> pre-check it waits for a sign-in instead of a full
/// interval (spec §3.2): a credentials-file change or a <see cref="StateFileChanged"/> (debounced 2 s), or a
/// 60 s fallback, runs <paramref name="checkAuth"/>. SignedIn raises <see cref="SignedIn"/> and polls at once;
/// the same answer that started the wait keeps waiting; any other answer ends the wait with a normal poll,
/// whose pre-check decides what comes next (it may re-enter the wait, which again needs a trigger).
/// </summary>
/// <param name="interval">The time from one poll to the next.</param>
/// <param name="checkAuth">The gated <c>claude auth status</c>; null keeps the plain interval wait.</param>
/// <param name="watchSignIn">Starts the change-only credentials watcher; disposed as soon as the waiting state ends.</param>
internal sealed class ClaudePollLoop(
    Func<CancellationToken, Task<PollReport>> poll,
    Func<ClaudeUsageCacheState> readCache,
    TimeSpan interval,
    Func<DateTimeOffset> clock,
    TimeSpan minGap,
    Func<TimeSpan, CancellationToken, Task> delay,
    Func<CancellationToken, Task<AuthState>>? checkAuth = null,
    Func<IFileChangeSignal>? watchSignIn = null,
    Action<string>? log = null)
{
    public static readonly TimeSpan SignInDebounce = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan SignInFallback = TimeSpan.FromSeconds(60);

    private TaskCompletionSource<string>? _signInChanged;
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

    /// <summary>Raised when a waiting-for-sign-in check said SignedIn, just before the immediate poll.</summary>
    public event Action? SignedIn;

    public bool LoggedOut { get; private set; }

    /// <summary>The CLI was signed out (or Unknown) and the loop is watching for a sign-in.</summary>
    public bool WaitingForSignIn { get; private set; }

    /// <summary>Called by the state-file watcher (any thread): wakes the logout pause and the sign-in wait.</summary>
    public void StateFileChanged()
    {
        _stateChanged?.TrySetResult();
        Volatile.Read(ref _signInChanged)?.TrySetResult("state");
    }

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
                if (checkAuth is not null && watchSignIn is not null
                    && report.Decision is PollDecision.CliSignedOut or PollDecision.AuthUnknown)
                {
                    await WaitForSignInAsync(report.Decision, checkAuth, watchSignIn, ct);
                    continue; // signed in, or a different answer: poll now
                }
                var untilNext = _lastPoll + interval - clock();
                if (untilNext > TimeSpan.Zero)
                    await delay(untilNext, ct);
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

    /// <summary>
    /// Returns once <c>claude auth status</c> gives an answer other than the one that started the wait (throws on
    /// cancel); SignedIn also raises <see cref="SignedIn"/>. Checks run one at a time: triggers during the debounce
    /// are absorbed into it, and triggers during a check cause one further check. The watcher lives only here.
    /// </summary>
    private async Task WaitForSignInAsync(PollDecision decision, Func<CancellationToken, Task<AuthState>> check,
        Func<IFileChangeSignal> watch, CancellationToken ct)
    {
        var entered = decision == PollDecision.CliSignedOut ? AuthState.SignedOut : AuthState.Unknown;
        AuthState auth;
        Volatile.Write(ref _signInChanged, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));
        using (var signal = watch())
        {
            signal.Changed += source => Volatile.Read(ref _signInChanged)?.TrySetResult(source);
            WaitingForSignIn = true;
            log?.Invoke($"waiting for sign-in: entered after {decision} (watching credentials and state files, " +
                $"fallback every {SignInFallback.TotalSeconds:0}s)");
            try
            {
                while (true)
                {
                    var source = await NextSignInTriggerAsync(ct);
                    auth = await check(ct);
                    log?.Invoke($"waiting for sign-in: trigger={source} auth={auth}");
                    if (auth != entered)
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                log?.Invoke("waiting for sign-in: left (polling stopped)");
                throw;
            }
            finally
            {
                WaitingForSignIn = false;
                Volatile.Write(ref _signInChanged, null);
            }
        }
        if (auth != AuthState.SignedIn)
        {
            log?.Invoke($"waiting for sign-in: left (auth now {auth}); polling now");
            return;
        }
        log?.Invoke("waiting for sign-in: left (signed in); polling now");
        SignedIn?.Invoke();
    }

    /// <returns>The trigger's source: a watched file's name, or "fallback".</returns>
    private async Task<string> NextSignInTriggerAsync(CancellationToken ct)
    {
        var changed = Volatile.Read(ref _signInChanged)!.Task;
        using var fallbackCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var fallback = delay(SignInFallback, fallbackCts.Token);
        var first = await Task.WhenAny(changed, fallback);
        fallbackCts.Cancel();
        ct.ThrowIfCancellationRequested();
        if (first != changed)
            return "fallback"; // a pending file event stays armed for the next round

        await delay(SignInDebounce, ct);
        // Re-arm after the debounce: triggers during it were absorbed; any during the check make one more round.
        Volatile.Write(ref _signInChanged, new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously));
        return changed.Result;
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
        _lastPoll = clock(); // the cache hit stands in for a poll: the next one is a full interval later
        var report = new PollReport(PollDecision.UsedCache, clock() - cache.Cached.ObservedAt, null, cache.Cached);
        Polled?.Invoke(report, cache.AccountUuid, stopwatch.Elapsed);
        Resumed?.Invoke();
        return true;
    }
}
