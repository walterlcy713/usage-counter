using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Antigravity;

/// <summary>
/// Keeps Antigravity Snapshots current automatically: runs <c>agy usage --json</c> at startup,
/// on a periodic poll interval, and shortly after local <c>brain/*.jsonl</c> activity (debounced with a cooldown).
/// </summary>
public sealed class AntigravitySource : IDisposable
{
    private static readonly TimeSpan ActivityDebounce = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ActivityCooldown = TimeSpan.FromSeconds(60);

    private readonly IReadOnlyList<string> _brainDirs;
    private readonly Func<CancellationToken, Task<AntigravityCommandResult>> _run;
    private readonly TimeProvider _time;
    private readonly TimeSpan _pollInterval;
    private readonly TimeSpan _cooldown;
    private readonly TimeSpan _debounceDelay;

    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly Lock _gate = new();
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly HashSet<string> _watchedDirs = new(StringComparer.OrdinalIgnoreCase);
    private ITimer? _debounce;
    private ITimer? _poll;
    private DateTimeOffset? _lastCompletedAt;
    private volatile bool _disposed;

    public AntigravitySource(string home, TimeProvider time, TimeSpan pollInterval, string? cliPathOverride = null)
        : this(
            AntigravityPaths.BrainDirs(home),
            ct => new AntigravityUsageCommand(TimeSpan.FromSeconds(15), cliPathOverride).RunAsync(time.GetUtcNow(), ct),
            time,
            pollInterval)
    { }

    internal AntigravitySource(
        IReadOnlyList<string> brainDirs,
        Func<CancellationToken, Task<AntigravityCommandResult>> run,
        TimeProvider time,
        TimeSpan pollInterval,
        TimeSpan? debounceDelay = null,
        TimeSpan? cooldown = null)
    {
        _brainDirs = brainDirs;
        _run = run;
        _time = time;
        _pollInterval = pollInterval;
        _debounceDelay = debounceDelay ?? ActivityDebounce;
        _cooldown = cooldown ?? ActivityCooldown;
    }

    public event Action<AntigravityCommandResult>? Refreshed;
    public event Action<Exception>? RefreshFailed;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _poll is not null)
                return;
            _debounce = _time.CreateTimer(_ => _ = RefreshAsync(fromActivity: true), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _poll = _time.CreateTimer(_ => _ = RefreshAsync(fromActivity: false), null, TimeSpan.Zero, _pollInterval);
        }
    }

    private void EnsureWatchers()
    {
        foreach (var dir in _brainDirs)
        {
            if (_disposed || _watchedDirs.Contains(dir) || !Directory.Exists(dir))
                continue;
            try
            {
                var watcher = new FileSystemWatcher(dir, "*.jsonl")
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                };
                watcher.Changed += OnFileEvent;
                watcher.Created += OnFileEvent;
                watcher.Renamed += OnFileEvent;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
                _watchedDirs.Add(dir);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
            {
                // Periodic poll still covers us; retry EnsureWatchers on the next refresh.
            }
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            if (!_disposed)
                _debounce?.Change(_debounceDelay, Timeout.InfiniteTimeSpan);
        }
    }

    internal async Task RefreshAsync(bool fromActivity)
    {
        if (_disposed)
            return;

        if (!await _refreshGate.WaitAsync(0))
            return;

        try
        {
            if (_disposed)
                return;

            lock (_gate)
                EnsureWatchers();

            if (fromActivity && _lastCompletedAt is { } last && _time.GetUtcNow() - last < _cooldown)
                return;

            var result = await _run(CancellationToken.None);
            if (_disposed)
                return;

            _lastCompletedAt = _time.GetUtcNow();
            foreach (var subscriber in Refreshed?.GetInvocationList() ?? [])
            {
                try
                {
                    ((Action<AntigravityCommandResult>)subscriber)(result);
                }
                catch (Exception e)
                {
                    ReportFailure(e);
                }
            }
        }
        catch (Exception e)
        {
            ReportFailure(e);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private void ReportFailure(Exception error)
    {
        foreach (var handler in RefreshFailed?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action<Exception>)handler)(error);
            }
            catch
            {
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            foreach (var watcher in _watchers)
                watcher.Dispose();
            _watchers.Clear();
            _debounce?.Dispose();
            _poll?.Dispose();
        }
    }
}
