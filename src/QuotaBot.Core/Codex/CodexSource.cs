using QuotaBot.Core.Usage;

namespace QuotaBot.Core.Codex;

/// <summary>
/// Keeps <see cref="Latest"/> current: a debounced <see cref="FileSystemWatcher"/> on the Codex home
/// plus a periodic rescan (the watcher can miss events, and the home may appear later).
/// </summary>
public sealed class CodexSource(string home, TimeProvider time, TimeSpan rescanInterval) : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(500);

    private readonly CodexRolloutReader _reader = new(home);
    private readonly Lock _gate = new();
    private FileSystemWatcher? _watcher;
    private ITimer? _debounce;
    private ITimer? _rescan;
    private bool _disposed;

    public Snapshot? Latest { get; private set; }

    /// <summary>Raised only when <see cref="Latest"/>'s ObservedAt advances.</summary>
    public event Action<Snapshot>? SnapshotChanged;

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _rescan is not null)
                return;
            _debounce = time.CreateTimer(_ => Refresh(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _rescan = time.CreateTimer(_ => Refresh(), null, TimeSpan.Zero, rescanInterval);
        }
    }

    private void EnsureWatcher()
    {
        if (_watcher is not null || _disposed || !Directory.Exists(home))
            return;
        try
        {
            var watcher = new FileSystemWatcher(home, "*.jsonl")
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

    private void OnFileEvent(object sender, FileSystemEventArgs e) =>
        _debounce?.Change(Debounce, Timeout.InfiniteTimeSpan);

    private void Refresh()
    {
        Snapshot? changed = null;
        lock (_gate)
        {
            if (_disposed)
                return;
            EnsureWatcher();
            var next = _reader.Refresh();
            if (next is not null && (Latest is null || next.ObservedAt > Latest.ObservedAt))
            {
                Latest = next;
                changed = next;
            }
        }
        if (changed is not null)
            SnapshotChanged?.Invoke(changed);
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
