using UsageCounter.Core.Codex;
using UsageCounter.Core.Usage;
using static UsageCounter.Core.Tests.RolloutFixture;

namespace UsageCounter.Core.Tests;

public sealed class CodexSourceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Raises_on_start_and_when_a_newer_line_is_appended()
    {
        using var fx = new RolloutFixture();
        var path = fx.SessionFile("2026/10/01/rollout-a.jsonl");
        Write(path, TokenCount(T0, Slot(10, 300, null)));
        using var source = new CodexSource(fx.Home, TimeProvider.System, TimeSpan.FromMinutes(5));
        var seen = new List<Snapshot>();
        var signal = new SemaphoreSlim(0);
        source.SnapshotChanged += s => { lock (seen) seen.Add(s); signal.Release(); };

        source.Start();
        Assert.True(await signal.WaitAsync(TimeSpan.FromSeconds(10)));

        Append(path, TokenCount(T0.AddMinutes(1), Slot(20, 300, null)) + "\n");
        Assert.True(await signal.WaitAsync(TimeSpan.FromSeconds(10)));

        Assert.Equal([10.0, 20.0], seen.Select(s => s.Windows[0].UsedPercent));
        Assert.Equal(T0.AddMinutes(1), source.Latest!.ObservedAt);
    }

    [Fact]
    public void Missing_home_is_a_no_op()
    {
        using var source = new CodexSource(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), TimeProvider.System, TimeSpan.FromMinutes(5));
        source.Start();
        Assert.Null(source.Latest);
    }

    [Fact]
    public void Survives_a_throwing_refresh_and_keeps_latest()
    {
        var first = new Snapshot(Provider.Codex, T0, SnapshotSource.CodexRollout, []);
        var calls = 0;
        using var source = new CodexSource(() => ++calls == 1 ? first : throw new IOException("boom"), TimeProvider.System, TimeSpan.FromMinutes(5));

        source.RefreshNow();
        source.RefreshNow();

        Assert.Same(first, source.Latest);
        Assert.IsType<IOException>(source.LastError);
    }

    [Fact]
    public async Task Concurrent_refreshes_deliver_in_increasing_order()
    {
        var counter = 0;
        using var source = new CodexSource(
            () => new Snapshot(Provider.Codex, T0.AddSeconds(Interlocked.Increment(ref counter)), SnapshotSource.CodexRollout, []),
            TimeProvider.System, TimeSpan.FromMinutes(5));
        var seen = new List<DateTimeOffset>();
        source.SnapshotChanged += s => { lock (seen) seen.Add(s.ObservedAt); Thread.SpinWait(1000); };

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
                source.RefreshNow();
        })));

        Assert.Equal(1600, seen.Count);
        Assert.Equal(seen.Order(), seen);
    }

    [Fact]
    public void Throwing_subscriber_is_reported_and_others_still_receive()
    {
        var snap = new Snapshot(Provider.Codex, T0, SnapshotSource.CodexRollout, []);
        using var source = new CodexSource(() => snap, TimeProvider.System, TimeSpan.FromMinutes(5));
        var boom = new InvalidOperationException("handler bug");
        var failures = new List<Exception>();
        Snapshot? second = null;
        source.SnapshotChanged += _ => throw boom;
        source.SnapshotChanged += s => second = s;
        source.RefreshFailed += failures.Add;

        source.RefreshNow();

        Assert.Same(snap, second);
        Assert.Equal([boom], failures);
        Assert.Null(source.LastError);
        Assert.Same(snap, source.Latest);
    }

    [Fact]
    public void Reader_error_raises_refresh_failed_and_clears_on_success()
    {
        var calls = 0;
        var boom = new IOException("boom");
        using var source = new CodexSource(
            () => ++calls == 1 ? throw boom : new Snapshot(Provider.Codex, T0, SnapshotSource.CodexRollout, []),
            TimeProvider.System, TimeSpan.FromMinutes(5));
        var failures = new List<Exception>();
        source.RefreshFailed += failures.Add;

        source.RefreshNow();
        Assert.Equal([boom], failures);
        Assert.Same(boom, source.LastError);

        source.RefreshNow();
        Assert.Null(source.LastError);
        Assert.NotNull(source.Latest);
    }

    [Fact]
    public void Throwing_refresh_failed_handler_does_not_break_refresh()
    {
        var calls = 0;
        using var source = new CodexSource(
            () => ++calls == 1 ? throw new IOException("boom") : new Snapshot(Provider.Codex, T0, SnapshotSource.CodexRollout, []),
            TimeProvider.System, TimeSpan.FromMinutes(5));
        source.RefreshFailed += _ => throw new InvalidOperationException("handler of handler");
        source.SnapshotChanged += _ => throw new InvalidOperationException("subscriber");

        source.RefreshNow();
        source.RefreshNow();

        Assert.NotNull(source.Latest);
        Assert.Null(source.LastError);
    }
}
