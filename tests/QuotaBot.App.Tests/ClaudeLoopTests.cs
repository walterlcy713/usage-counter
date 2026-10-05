using QuotaBot.App.Services;
using QuotaBot.Core.Claude;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Tests;

public sealed class ClaudeConnectionTests
{
    [Fact]
    public void Connected_when_cli_account_and_polling() =>
        Assert.Equal((true, null), ClaudeConnection.Decide(true, "u1", true, UsageCommandOutcome.Ok));

    [Fact]
    public void Cli_missing() =>
        Assert.Equal((false, "claude CLI not found"), ClaudeConnection.Decide(false, "u1", true, null));

    [Fact]
    public void Cli_not_found_outcome_wins() =>
        Assert.Equal((false, "claude CLI not found"), ClaudeConnection.Decide(true, "u1", true, UsageCommandOutcome.CliNotFound));

    [Fact]
    public void No_account_is_not_logged_in() =>
        Assert.Equal((false, "not logged in"), ClaudeConnection.Decide(true, null, true, null));

    [Fact]
    public void Polling_off() =>
        Assert.Equal((false, "Claude usage polling is off"), ClaudeConnection.Decide(true, "u1", false, null));

    [Fact]
    public void Logged_out_with_account_stays_connected() =>
        Assert.Equal((true, null), ClaudeConnection.Decide(true, "u1", true, UsageCommandOutcome.LoggedOut));

    [Fact]
    public void Sent_to_model_disables() =>
        Assert.Equal((false, "disabled after unexpected model call"), ClaudeConnection.Decide(true, "u1", true, UsageCommandOutcome.SentToModel));
}

public sealed class ClaudePollLoopTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));

    private static PollReport Ran(UsageCommandOutcome outcome) =>
        new(PollDecision.RanCommand, null, new UsageCommandResult(outcome, 0, TimeSpan.Zero, [], null), null);

    private static ClaudeUsageCacheState Cache(string? account, DateTimeOffset? observed) =>
        new(account, observed is { } at ? new Snapshot(Provider.ClaudeCode, at, SnapshotSource.ClaudeUsageCache, []) : null);

    /// <summary>An interval wait that only ends on cancellation — any further poll must come from a resume.</summary>
    private static async Task<bool> Forever(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        return true;
    }

    [Fact]
    public async Task State_file_change_during_logout_resumes_polling_at_once()
    {
        var outcomes = new Queue<UsageCommandOutcome>([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok]);
        var polled = new List<UsageCommandOutcome?>();
        var secondPoll = new TaskCompletionSource();
        ClaudePollLoop? loop = null;
        loop = new ClaudePollLoop(
            _ => Task.FromResult(Ran(outcomes.Dequeue())),
            () => Cache("u1", T0.AddHours(-1)),
            Forever,
            () => T0);
        loop.Polled += (report, _) =>
        {
            polled.Add(report.Command?.Outcome);
            if (polled.Count == 1)
                loop.StateFileChanged(); // the user ran /login while we were paused
            else
                secondPoll.TrySetResult();
        };

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await secondPoll.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        await run;

        Assert.Equal([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok], polled);
        Assert.False(loop.LoggedOut);
    }

    [Fact]
    public async Task Refreshed_cache_after_logout_resumes_without_a_file_event()
    {
        var outcomes = new Queue<UsageCommandOutcome>([UsageCommandOutcome.LoggedOut, UsageCommandOutcome.Ok]);
        var count = 0;
        var secondPoll = new TaskCompletionSource();
        var loop = new ClaudePollLoop(
            _ => Task.FromResult(Ran(outcomes.Dequeue())),
            () => Cache("u1", T0.AddMinutes(1)),
            Forever,
            () => T0);
        loop.Polled += (_, _) =>
        {
            if (++count == 2)
                secondPoll.TrySetResult();
        };

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await secondPoll.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        await run;
        Assert.Equal(2, count);
    }

    [Fact]
    public async Task Logout_pauses_until_a_change()
    {
        var count = 0;
        var loop = new ClaudePollLoop(
            _ => Task.FromResult(Ran(UsageCommandOutcome.LoggedOut)),
            () => Cache("u1", T0.AddHours(-1)),
            _ => Task.FromResult(true),
            () => T0);
        loop.Polled += (_, _) => count++;

        using var cts = new CancellationTokenSource();
        var run = loop.RunAsync(cts.Token);
        await Task.Delay(300);
        Assert.Equal(1, count);
        Assert.True(loop.LoggedOut);
        cts.Cancel();
        await run;
    }

    [Fact]
    public async Task Sent_to_model_stops_the_loop()
    {
        var count = 0;
        var loop = new ClaudePollLoop(
            _ => Task.FromResult(Ran(UsageCommandOutcome.SentToModel)),
            () => Cache("u1", T0),
            _ => Task.FromResult(true),
            () => T0);
        loop.Polled += (_, _) => count++;

        await loop.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Polls_each_interval_and_passes_the_account()
    {
        var accounts = new List<string?>();
        var waits = 0;
        var loop = new ClaudePollLoop(
            _ => Task.FromResult(Ran(UsageCommandOutcome.Ok)),
            () => Cache("u1", T0),
            _ => Task.FromResult(++waits < 3),
            () => T0);
        loop.Polled += (_, account) => accounts.Add(account);

        await loop.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["u1", "u1", "u1"], accounts);
    }
}
