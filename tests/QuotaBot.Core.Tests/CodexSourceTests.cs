using QuotaBot.Core.Codex;
using QuotaBot.Core.Usage;
using static QuotaBot.Core.Tests.RolloutFixture;

namespace QuotaBot.Core.Tests;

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
}
