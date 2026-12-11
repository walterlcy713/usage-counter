using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace UsageCounter.App.Services;

/// <summary>The slice of Velopack's <c>UpdateManager</c> that <see cref="UpdateService"/> uses.</summary>
public interface IUpdater
{
    bool IsInstalled { get; }

    /// <returns>The newer version, or null when up to date.</returns>
    Task<string?> CheckForUpdatesAsync();

    /// <summary>Downloads the update found by the last check.</summary>
    Task DownloadUpdatesAsync();

    void ApplyUpdatesAndRestart();
}

/// <summary>Velopack over GitHub Releases.</summary>
public sealed class VelopackUpdater(string repoUrl) : IUpdater
{
    private readonly UpdateManager _manager = new(new GithubSource(repoUrl, null, false));
    private UpdateInfo? _pending;

    public bool IsInstalled => _manager.IsInstalled;

    public async Task<string?> CheckForUpdatesAsync()
    {
        _pending = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
        return _pending?.TargetFullRelease.Version.ToString();
    }

    public Task DownloadUpdatesAsync() =>
        _pending is null ? Task.CompletedTask : _manager.DownloadUpdatesAsync(_pending);

    public void ApplyUpdatesAndRestart()
    {
        if (_pending is not null)
            _manager.ApplyUpdatesAndRestart(_pending.TargetFullRelease);
    }
}

public enum UpdateState { NotConfigured, NotInstalled, Idle, Checking, UpToDate, Downloading, ReadyToRestart, Failed }

/// <summary>
/// Update checks (spec §5): with a repo URL, an installed app and <c>updates.autoCheck</c>, checks 10 s after
/// start and every 24 h; a found update downloads in the background and waits for "Restart to update".
/// Every transition is logged; nothing is ever thrown out of the service.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private static readonly TimeSpan FirstCheck = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IUpdater? _updater;
    private readonly Func<bool> _autoCheck;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <param name="updater">Null when no repo URL was stamped into the build.</param>
    public UpdateService(IUpdater? updater, Func<bool> autoCheck, Func<TimeSpan, CancellationToken, Task> delay)
    {
        _updater = updater;
        _autoCheck = autoCheck;
        _delay = delay;
        State = updater is null ? UpdateState.NotConfigured
            : SafeIsInstalled(updater) ? UpdateState.Idle
            : UpdateState.NotInstalled;
    }

    /// <summary>The <c>UsageCounterRepoUrl</c> assembly metadata, or null when empty.</summary>
    public static string? RepoUrl(Assembly assembly)
    {
        var value = assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "UsageCounterRepoUrl")?.Value;
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public UpdateState State { get; private set; }

    public string? ReadyVersion { get; private set; }

    public bool IsConfigured => State != UpdateState.NotConfigured;

    /// <summary>Runs before <c>ApplyUpdatesAndRestart</c>: the App's shutdown disposals (tray icon, timers, services).</summary>
    public Action? BeforeRestart { get; init; }

    /// <summary>
    /// Runs when applying the update failed after <see cref="BeforeRestart"/> already shut the App down, so the
    /// App can exit instead of lingering invisibly. Velopack keeps the download for the next start.
    /// </summary>
    public Action<Exception>? AfterRestartFailed { get; init; }

    /// <summary>The resx key for the "Check for updates" balloon after a manual check ended in <paramref name="state"/>.</summary>
    public static string BalloonKey(UpdateState state) => state switch
    {
        UpdateState.Idle or UpdateState.UpToDate => "UpdateUpToDate",
        UpdateState.Checking => "UpdateChecking",
        UpdateState.Downloading => "UpdateDownloading",
        UpdateState.ReadyToRestart => "UpdateReady",
        UpdateState.NotInstalled => "UpdateNotInstalled",
        UpdateState.NotConfigured => "UpdatesNotConfigured",
        UpdateState.Failed => "UpdateFailed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
    };

    /// <summary>Raised on whichever thread made the transition.</summary>
    public event Action? StateChanged;

    public void Start()
    {
        switch (State)
        {
            case UpdateState.NotConfigured:
                Log.Info("update: not configured (no repo URL in this build); checks disabled");
                return;
            case UpdateState.NotInstalled:
                Log.Info("update: not installed (dev build); automatic checks skipped");
                return;
        }
        _ = AutoLoopAsync(_cts.Token);
    }

    private async Task AutoLoopAsync(CancellationToken ct)
    {
        try
        {
            var wait = FirstCheck;
            while (!ct.IsCancellationRequested)
            {
                await _delay(wait, ct).ConfigureAwait(false);
                wait = Interval;
                if (_autoCheck())
                    await CheckNowAsync().ConfigureAwait(false);
                else
                    Log.Info("update: automatic check skipped (updates.autoCheck is off)");
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            Log.Warn($"update loop stopped: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>Checks now; downloads a found update. Returns the resulting state.</summary>
    public async Task<UpdateState> CheckNowAsync()
    {
        if (_updater is null || State is UpdateState.NotConfigured or UpdateState.NotInstalled or UpdateState.ReadyToRestart)
        {
            Log.Info($"update: check not run ({Describe()})");
            return State;
        }
        if (!await _gate.WaitAsync(0).ConfigureAwait(false))
            return State;
        try
        {
            Set(UpdateState.Checking);
            var version = await _updater.CheckForUpdatesAsync().ConfigureAwait(false);
            if (version is null)
            {
                Set(UpdateState.UpToDate);
                return State;
            }
            Log.Info($"update: {version} available; downloading");
            Set(UpdateState.Downloading);
            await _updater.DownloadUpdatesAsync().ConfigureAwait(false);
            ReadyVersion = version;
            Set(UpdateState.ReadyToRestart);
        }
        catch (Exception e)
        {
            Log.Warn($"update check failed: {e.GetType().Name}: {e.Message}");
            Set(UpdateState.Failed);
        }
        finally
        {
            _gate.Release();
        }
        return State;
    }

    public void RestartToUpdate()
    {
        if (_updater is null || State != UpdateState.ReadyToRestart)
            return;
        try
        {
            Log.Info($"update: applying {ReadyVersion} and restarting");
            BeforeRestart?.Invoke();
            _updater.ApplyUpdatesAndRestart();
        }
        catch (Exception e)
        {
            Log.Warn($"update apply failed: {e.GetType().Name}: {e.Message}");
            Set(UpdateState.Failed);
            try
            {
                AfterRestartFailed?.Invoke(e);
            }
            catch (Exception hookError)
            {
                Log.Warn($"update restart-failed handler failed: {hookError.Message}");
            }
        }
    }

    private void Set(UpdateState state)
    {
        State = state;
        Log.Info($"update: {Describe()}");
        try
        {
            StateChanged?.Invoke();
        }
        catch (Exception e)
        {
            Log.Warn($"update state handler failed: {e.Message}");
        }
    }

    private string Describe() => State switch
    {
        UpdateState.NotConfigured => "not configured",
        UpdateState.NotInstalled => "not installed",
        UpdateState.UpToDate => "up to date",
        UpdateState.ReadyToRestart => $"ready to restart ({ReadyVersion})",
        _ => State.ToString().ToLowerInvariant(),
    };

    private static bool SafeIsInstalled(IUpdater updater)
    {
        try
        {
            return updater.IsInstalled;
        }
        catch (Exception e)
        {
            Log.Warn($"update: cannot tell whether installed: {e.Message}");
            return false;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }
}
