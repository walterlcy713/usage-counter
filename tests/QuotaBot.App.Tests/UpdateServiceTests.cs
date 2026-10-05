using QuotaBot.App.Services;

namespace QuotaBot.App.Tests;

public sealed class UpdateServiceTests
{
    private sealed class FakeUpdater : IUpdater
    {
        public bool IsInstalled { get; set; } = true;
        public string? Available { get; set; }
        public Exception? CheckError { get; set; }
        public int Checks { get; private set; }
        public int Downloads { get; private set; }
        public int Applies { get; private set; }

        public Task<string?> CheckForUpdatesAsync()
        {
            Checks++;
            return CheckError is { } e ? Task.FromException<string?>(e) : Task.FromResult(Available);
        }

        public Task DownloadUpdatesAsync()
        {
            Downloads++;
            return Task.CompletedTask;
        }

        public void ApplyUpdatesAndRestart() => Applies++;
    }

    /// <summary>Records each requested delay; the n-th wait completes when released.</summary>
    private sealed class FakeDelays
    {
        private readonly List<TaskCompletionSource> _waits = [];
        public List<TimeSpan> Requested { get; } = [];

        public Task Delay(TimeSpan span, CancellationToken ct)
        {
            lock (_waits)
            {
                Requested.Add(span);
                var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                ct.Register(() => tcs.TrySetCanceled());
                _waits.Add(tcs);
                return tcs.Task;
            }
        }

        public void Release(int index)
        {
            lock (_waits)
                _waits[index].TrySetResult();
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public async Task Not_configured_never_checks()
    {
        var delays = new FakeDelays();
        using var service = new UpdateService(null, () => true, delays.Delay);
        service.Start();
        Assert.Equal(UpdateState.NotConfigured, service.State);
        Assert.False(service.IsConfigured);
        Assert.Equal(UpdateState.NotConfigured, await service.CheckNowAsync());
        Assert.Empty(delays.Requested);
    }

    [Fact]
    public async Task Not_installed_never_checks()
    {
        var updater = new FakeUpdater { IsInstalled = false };
        var delays = new FakeDelays();
        using var service = new UpdateService(updater, () => true, delays.Delay);
        service.Start();
        Assert.Equal(UpdateState.NotInstalled, service.State);
        Assert.True(service.IsConfigured);
        Assert.Equal(UpdateState.NotInstalled, await service.CheckNowAsync());
        Assert.Equal(0, updater.Checks);
        Assert.Empty(delays.Requested);
    }

    [Fact]
    public async Task Auto_check_runs_after_10_s_then_every_24_h()
    {
        var updater = new FakeUpdater();
        var delays = new FakeDelays();
        using var service = new UpdateService(updater, () => true, delays.Delay);
        service.Start();
        Assert.Equal([TimeSpan.FromSeconds(10)], delays.Requested);
        delays.Release(0);
        await Until(() => delays.Requested.Count == 2);
        Assert.Equal(1, updater.Checks);
        Assert.Equal(TimeSpan.FromHours(24), delays.Requested[1]);
        Assert.Equal(UpdateState.UpToDate, service.State);
        delays.Release(1);
        await Until(() => updater.Checks == 2);
    }

    [Fact]
    public async Task Auto_check_respects_the_setting()
    {
        var updater = new FakeUpdater();
        var delays = new FakeDelays();
        using var service = new UpdateService(updater, () => false, delays.Delay);
        service.Start();
        delays.Release(0);
        await Until(() => delays.Requested.Count == 2);
        Assert.Equal(0, updater.Checks);
        Assert.Equal(UpdateState.Idle, service.State);
    }

    [Fact]
    public async Task Check_now_reports_up_to_date()
    {
        var updater = new FakeUpdater();
        using var service = new UpdateService(updater, () => false, new FakeDelays().Delay);
        Assert.Equal(UpdateState.UpToDate, await service.CheckNowAsync());
        Assert.Equal(0, updater.Downloads);
    }

    [Fact]
    public async Task Update_found_downloads_then_is_ready_and_restart_applies()
    {
        var updater = new FakeUpdater { Available = "0.2.0" };
        using var service = new UpdateService(updater, () => false, new FakeDelays().Delay);
        var states = new List<UpdateState>();
        service.StateChanged += () => states.Add(service.State);

        Assert.Equal(UpdateState.ReadyToRestart, await service.CheckNowAsync());
        Assert.Equal("0.2.0", service.ReadyVersion);
        Assert.Equal(1, updater.Downloads);
        Assert.Equal([UpdateState.Checking, UpdateState.Downloading, UpdateState.ReadyToRestart], states);

        // Already downloaded: a further check doesn't download again.
        Assert.Equal(UpdateState.ReadyToRestart, await service.CheckNowAsync());
        Assert.Equal(1, updater.Downloads);

        service.RestartToUpdate();
        Assert.Equal(1, updater.Applies);
    }

    [Fact]
    public async Task Failure_is_reported_not_thrown()
    {
        var updater = new FakeUpdater { CheckError = new System.Net.Http.HttpRequestException("offline") };
        using var service = new UpdateService(updater, () => false, new FakeDelays().Delay);
        Assert.Equal(UpdateState.Failed, await service.CheckNowAsync());
        updater.CheckError = null;
        Assert.Equal(UpdateState.UpToDate, await service.CheckNowAsync());
    }

    [Fact]
    public void Restart_without_a_ready_update_does_nothing()
    {
        var updater = new FakeUpdater();
        using var service = new UpdateService(updater, () => false, new FakeDelays().Delay);
        service.RestartToUpdate();
        Assert.Equal(0, updater.Applies);
    }
}
