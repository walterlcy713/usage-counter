using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Codex;

/// <summary>
/// Keeps <see cref="Latest"/> current: a debounced <see cref="FileSystemWatcher"/> on the Codex home
/// plus a periodic rescan (the watcher can miss events, and the home may appear later).
/// </summary>
public sealed class CodexSource : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private readonly string? _home;
    private readonly Func<Snapshot?> _read;
    private readonly TimeProvider _time;
    private readonly TimeSpan _rescanInterval;

    // One refresh at a time, including the event raise, so subscribers see ObservedAt only increase.
    private readonly Lock _refresh = new();
    private readonly Lock _gate = new();
    private FileSystemWatcher? _watcher;
    private ITimer? _debounce;
    private ITimer? _rescan;
    private volatile bool _disposed;

    public CodexSource(string home, TimeProvider time, TimeSpan rescanInterval)
        : this(new CodexRolloutReader(home).Refresh, time, rescanInterval) => _home = home;

    internal CodexSource(Func<Snapshot?> read, TimeProvider time, TimeSpan rescanInterval)
    {
        _read = read;
        _time = time;
        _rescanInterval = rescanInterval;
    }

    public Snapshot? Latest { get; private set; }

    /// <summary>
    /// The last reader/refresh failure; cleared by the next successful refresh.
    /// Subscriber exceptions never land here (see <see cref="RefreshFailed"/>).
    /// </summary>
    public Exception? LastError { get; private set; }

    /// <summary>
    /// Raised only when <see cref="Latest"/>'s ObservedAt advances. Each subscriber is called
    /// separately; one that throws doesn't stop the others, and its exception goes to
    /// <see cref="RefreshFailed"/>. <see cref="Latest"/> advances regardless.
    /// </summary>
    public event Action<Snapshot>? SnapshotChanged;

    /// <summary>
    /// Raised with each reader/refresh exception and each exception a <see cref="SnapshotChanged"/>
    /// subscriber throws. Exceptions thrown by its own handlers are swallowed.
    /// </summary>
    public event Action<Exception>? RefreshFailed;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _rescan is not null)
                return;
            _debounce = _time.CreateTimer(_ => RefreshNow(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _rescan = _time.CreateTimer(_ => RefreshNow(), null, TimeSpan.Zero, _rescanInterval);
        }
    }

    private void EnsureWatcher()
    {
        if (_home is null || _watcher is not null || _disposed || !Directory.Exists(_home))
            return;
        try
        {
            var watcher = new FileSystemWatcher(_home, "*.jsonl")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            watcher.Changed += OnFileEvent;
            watcher.Created += OnFileEvent;
            watcher.Renamed += OnFileEvent;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
            // The periodic rescan still covers us; retry on the next one.
        }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        lock (_gate)
        {
            if (!_disposed)
                _debounce?.Change(Debounce, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Rescans now; timer callbacks land here. Never throws.</summary>
    internal void RefreshNow()
    {
        lock (_refresh)
        {
            if (_disposed)
                return;
            Snapshot? next;
            try
            {
                lock (_gate)
                    EnsureWatcher();
                next = _read();
                LastError = null;
            }
            catch (Exception e)
            {
                LastError = e;
                ReportFailure(e);
                return;
            }

            if (next is null || (Latest is not null && next.ObservedAt <= Latest.ObservedAt))
                return;
            Latest = next;
            foreach (var subscriber in SnapshotChanged?.GetInvocationList() ?? [])
            {
                try
                {
                    ((Action<Snapshot>)subscriber)(next);
                }
                catch (Exception e)
                {
                    ReportFailure(e);
                }
            }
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
                // A failing failure handler has nowhere left to report to.
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _watcher?.Dispose();
            _debounce?.Dispose();
            _rescan?.Dispose();
        }
    }
}
