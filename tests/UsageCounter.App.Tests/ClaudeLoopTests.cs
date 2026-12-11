using UsageCounter.App.Services;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Tests;

public sealed class ClaudePollLoopTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));
    private static readonly TimeSpan Gap = TimeSpan.FromMinutes(5);

    private static PollReport Ran(UsageCommandOutcome outcome) =>
        new(PollDecision.RanCommand, null, new UsageCommandResult(outcome, 0, TimeSpan.Zero, [], null), null);

    private static ClaudeUsageCacheState Cache(string? account, DateTimeOffset? observed) =>
        new(account, observed is { } at ? new Snapshot(Provider.ClaudeCode, at, SnapshotSource.ClaudeUsageCache, []) : null);

    /// <summary>An interval wait that only ends on cancellation, so any further poll must come from a resume.</summary>
    private static async Task<bool> Forever(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return true;
    }

    private static Task NoDelay(TimeSpan _, CancellationToken __) => Task.CompletedTask;

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    /// <summary>The loop waits an interval through <c>delay</c>; with the fixed clock that wait is exactly <see cref="Interval"/>.</summary>
    private static ClaudePollLoop Loop(
        Func<CancellationToken, Task<PollReport>> poll,
        Func<ClaudeUsageCacheState> cache,
        Func<CancellationToken, Task<bool>>? wait = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        var intervalWait = wait ?? Forever;
        var gapDelay = delay ?? NoDelay;
        return new(poll, cache, Interval, () => T0, Gap, async (t, ct) =>
        {
            if (t != Interval)
            {
                await gapDelay(t, ct);
                return;
            }
            if (!await intervalWait(ct))
                await Task.Delay(Timeout.Infinite, ct); // "stop" in the old interval-wait shape: wait for the cancel
        });
    }

    private static async Task Until(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("condition not met");
            await Task.Delay(10);
        }
    }

    /// <summary>
    /// S1/B2: a poll right after a long logout pause is followed by a full interval, not by a tick left over
    /// from the pause (the old PeriodicTimer kept one pending tick and polled twice in a row).
    /// </summary>
    [Fact]
    public async Task Poll_after_a_long_logout_pause_is_followed_by_a_full_interval()
    {
        var now = T0;
        var outcomes = new Queue<UsageCommandOutcome>([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok, UsageCommandOutcome.Ok]);
        var polls = 0;
        var waits = new List<TimeSpan>();
        var loop = new ClaudePollLoop(_ => { Interlocked.Increment(ref polls); return Task.FromResult(Ran(outcomes.Dequeue())); },
            () => Cache("u1", T0.AddHours(-1)), Interval, () => now, Gap,
            async (t, ct) => { lock (waits) waits.Add(t); await Task.Delay(Timeout.Infinite, ct); });

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.LoggedOut);
        now = T0.AddHours(2); // a long pause: well past both the gap and an interval
        loop.StateFileChanged();
        await Until(() => { lock (waits) return waits.Count == 1; });
        await Task.Delay(150);
        cts.Cancel();
        await run;

        Assert.Equal(2, polls); // the logout poll and the resume poll, no third
        Assert.Equal([Interval], waits); // the next poll is a full interval after the resume poll
    }

    [Fact]
    public void Min_gap_is_five_minutes_or_a_third_of_the_interval()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), ClaudePollLoop.MinGap(TimeSpan.FromMinutes(15)));
        Assert.Equal(TimeSpan.FromMinutes(20), ClaudePollLoop.MinGap(TimeSpan.FromMinutes(60)));
    }

    [Fact]
    public async Task State_file_change_during_logout_polls_again_after_the_gap()
    {
        var outcomes = new Queue<UsageCommandOutcome>([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok]);
        var polled = new List<UsageCommandOutcome?>();
        var resumed = 0;
        var delays = new List<TimeSpan>();
        var loop = Loop(_ => Task.FromResult(Ran(outcomes.Dequeue())), () => Cache("u1", T0.AddHours(-1)),
            delay: (t, _) => { delays.Add(t); return Task.CompletedTask; });
        loop.Polled += (report, _, _) =>
        {
            lock (polled) polled.Add(report.Command?.Outcome);
        };
        loop.Resumed += () => Interlocked.Increment(ref resumed);

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.LoggedOut);
        loop.StateFileChanged();
        await Until(() => { lock (polled) return polled.Count == 2; });
        cts.Cancel();
        await run;

        Assert.Equal([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok], polled);
        Assert.Equal([Gap], delays);
        Assert.False(loop.LoggedOut);
        Assert.Equal(1, resumed);
    }

    [Fact]
    public async Task Twenty_events_within_one_gap_give_at_most_one_spawn()
    {
        var polls = 0;
        var gapGate = new TaskCompletionSource();
        var delays = 0;
        var loop = Loop(_ => { Interlocked.Increment(ref polls); return Task.FromResult(Ran(UsageCommandOutcome.LoggedOut)); },
            () => Cache("u1", T0.AddHours(-1)),
            delay: async (_, ct) => { Interlocked.Increment(ref delays); await gapGate.Task.WaitAsync(ct); });

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.LoggedOut);
        for (var i = 0; i < 20; i++)
            loop.StateFileChanged();
        await Until(() => Volatile.Read(ref delays) == 1);
        for (var i = 0; i < 20; i++)
            loop.StateFileChanged();
        await Task.Delay(200);
        Assert.Equal(1, Volatile.Read(ref polls)); // still waiting out the gap: no spawn yet
        Assert.Equal(1, Volatile.Read(ref delays));

        gapGate.SetResult();
        await Until(() => Volatile.Read(ref polls) == 2); // the coalesced deferred poll
        await Task.Delay(200);
        cts.Cancel();
        await run;
        Assert.Equal(2, Volatile.Read(ref polls));
    }

    [Fact]
    public async Task Cache_refreshed_after_logout_resumes_with_zero_spawns()
    {
        var polls = 0;
        var cacheRefreshed = false;
        var resumed = new TaskCompletionSource();
        PollReport? cacheHit = null;
        var loop = Loop(_ => { Interlocked.Increment(ref polls); return Task.FromResult(Ran(UsageCommandOutcome.LoggedOut)); },
            () => Volatile.Read(ref cacheRefreshed) ? Cache("u1", T0.AddMinutes(1)) : Cache("u1", T0.AddHours(-1)));
        loop.Polled += (report, _, _) => { if (report.Command is null) cacheHit = report; };
        loop.Resumed += () => resumed.TrySetResult();

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => loop.LoggedOut);
        Volatile.Write(ref cacheRefreshed, true);
        loop.StateFileChanged();
        await resumed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Task.Delay(100);
        cts.Cancel();
        await run;

        Assert.Equal(1, polls); // only the poll that saw the logout
        Assert.False(loop.LoggedOut);
        Assert.Equal(PollDecision.UsedCache, cacheHit!.Decision);
        Assert.NotNull(cacheHit.Snapshot);
    }

    [Fact]
    public async Task Logout_pauses_until_a_change()
    {
        var count = 0;
        var loop = Loop(_ => Task.FromResult(Ran(UsageCommandOutcome.LoggedOut)), () => Cache("u1", T0.AddHours(-1)),
            wait: _ => Task.FromResult(true));
        loop.Polled += (_, _, _) => Interlocked.Increment(ref count);

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Task.Delay(300);
        Assert.Equal(1, Volatile.Read(ref count));
        Assert.True(loop.LoggedOut);
        cts.Cancel();
        await run;
    }

    [Fact]
    public async Task Sent_to_model_stops_the_loop()
    {
        var count = 0;
        var loop = Loop(_ => Task.FromResult(Ran(UsageCommandOutcome.SentToModel)), () => Cache("u1", T0),
            wait: _ => Task.FromResult(true));
        loop.Polled += (_, _, _) => count++;

        await loop.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Polls_each_interval_with_account_and_whole_poll_duration()
    {
        var accounts = new List<string?>();
        var durations = new List<TimeSpan>();
        var waits = 0;
        var loop = Loop(async _ => { await Task.Delay(30); return Ran(UsageCommandOutcome.Ok); }, () => Cache("u1", T0),
            wait: _ => Task.FromResult(++waits < 3));
        loop.Polled += (_, account, duration) => { accounts.Add(account); durations.Add(duration); };

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Until(() => accounts.Count == 3 && waits == 3);
        cts.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["u1", "u1", "u1"], accounts);
        Assert.All(durations, d => Assert.True(d >= TimeSpan.FromMilliseconds(25)));
    }
}
