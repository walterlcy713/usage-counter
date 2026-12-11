using UsageCounter.Core.Antigravity;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Tests;

public sealed class AntigravitySourceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"usagecounter-agy-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class TestTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now += delta;
    }

    [Fact]
    public async Task Refreshes_on_startup_and_respects_activity_cooldown()
    {
        var brainDir = Path.Combine(_tempDir, "antigravity", "brain");
        Directory.CreateDirectory(brainDir);

        var time = new TestTimeProvider(new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero));
        var calls = 0;
        var results = new List<AntigravityCommandResult>();

        using var source = new AntigravitySource(
            [brainDir],
            _ =>
            {
                calls++;
                var snap = new Snapshot(Provider.AntigravityGemini, time.GetUtcNow(), SnapshotSource.AntigravityUsageCommand,
                    [new Window("five_hour", 10 * calls, time.GetUtcNow().AddHours(5), 300)]);
                return Task.FromResult(new AntigravityCommandResult(AntigravityCommandOutcome.Ok, 0, TimeSpan.FromMilliseconds(50), [snap], null));
            },
            time,
            TimeSpan.FromMinutes(15),
            debounceDelay: TimeSpan.FromMilliseconds(50),
            cooldown: TimeSpan.FromSeconds(60));
        source.Refreshed += r => results.Add(r);

        await source.RefreshAsync(fromActivity: false);
        Assert.Equal(1, calls);
        Assert.Single(results);

        // Within 60s cooldown, activity refresh is skipped.
        time.Advance(TimeSpan.FromSeconds(30));
        await source.RefreshAsync(fromActivity: true);
        Assert.Equal(1, calls);

        // After cooldown elapses, activity refresh runs.
        time.Advance(TimeSpan.FromSeconds(31));
        await source.RefreshAsync(fromActivity: true);
        Assert.Equal(2, calls);
        Assert.Equal(2, results.Count);
    }
}
