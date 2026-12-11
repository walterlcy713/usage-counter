using System.Security.Cryptography;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Services;

/// <summary>
/// The live settings: tray changes go through <see cref="Update"/> (saved after 300 ms of quiet),
/// and external edits of the file are picked up by a watcher. Our own writes are recognised by
/// content hash and ignored. <see cref="Changed"/> may be raised on a pool thread.
/// </summary>
public sealed class SettingsService : IDisposable
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(300);

    private readonly string _path;
    private readonly SettingsStore _store;
    private readonly FileSystemWatcher? _watcher;
    private readonly Timer _saveTimer;
    private readonly object _gate = new();
    private string? _lastHash;
    private string? _lastRejectedHash;
    private bool _savePending;

    public SettingsService(string path)
    {
        _path = Path.GetFullPath(path);
        _store = new SettingsStore(_path);
        Current = _store.Load();
        LoadIssue = _store.LastLoadIssue;
        LoadWarnings = _store.LastLoadWarnings;
        _lastHash = HashOfFile();
        _saveTimer = new Timer(_ => Flush());

        var dir = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(dir);
        _watcher = new FileSystemWatcher(dir, Path.GetFileName(_path))
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        _watcher.Changed += (_, _) => OnFileEvent();
        _watcher.Created += (_, _) => OnFileEvent();
        _watcher.Renamed += (_, _) => OnFileEvent();
        _watcher.EnableRaisingEvents = true;
    }

    /// <summary>Set when the file was unreadable at startup and was moved to <c>.bad</c>.</summary>
    public string? LoadIssue { get; }

    /// <summary>Values corrected at startup (e.g. polling without consent), for WARN logs; already saved.</summary>
    public IReadOnlyList<string> LoadWarnings { get; }

    public AppSettings Current { get; private set; }

    public event Action? Changed;

    /// <summary>Raised with a message when a reload fails; the caller logs it.</summary>
    public event Action<string>? Warning;

    public void Update(Action<AppSettings> mutate)
    {
        lock (_gate)
        {
            var next = Clone(Current);
            mutate(next);
            SettingsStore.Normalize(next);
            Current = next;
            _savePending = true;
            _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
        }
        Changed?.Invoke();
    }

    /// <summary>Writes a pending save now (also used at shutdown).</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (!_savePending)
                return;
            _savePending = false;
            try
            {
                _store.Save(Current);
                _lastHash = HashOfFile();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Warning?.Invoke($"settings save failed: {e.Message}");
            }
        }
    }

    private void OnFileEvent()
    {
        // Retry briefly while an editor still holds the file locked. Invalid content (half-written,
        // JSONC comments, wrong types) is not retried: Current is kept until the next change event.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                lock (_gate)
                {
                    var hash = HashOfFile();
                    if (hash is null || hash == _lastHash)
                        return;
                    if (!_store.TryRead(out var next, out var error))
                    {
                        if (hash != _lastRejectedHash)
                        {
                            _lastRejectedHash = hash;
                            Warning?.Invoke($"settings reload skipped, keeping current settings: {error?.GetType().Name}: {error?.Message}");
                        }
                        return;
                    }
                    _lastHash = hash;
                    Current = next;
                    if (_store.LastLoadWarnings.Count > 0)
                    {
                        // Write the corrected values back, so the file shows what is in effect.
                        _savePending = true;
                        _saveTimer.Change(SaveDelay, Timeout.InfiniteTimeSpan);
                    }
                }
                foreach (var warning in _store.LastLoadWarnings)
                    Warning?.Invoke($"settings: {warning}");
                Changed?.Invoke();
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
            catch (UnauthorizedAccessException e)
            {
                Warning?.Invoke($"settings reload failed: {e.Message}");
                return;
            }
        }
        Warning?.Invoke("settings reload failed: file stayed locked");
    }

    private string? HashOfFile()
    {
        if (!File.Exists(_path))
            return null;
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(_path)));
    }

    private static AppSettings Clone(AppSettings settings) =>
        System.Text.Json.JsonSerializer.Deserialize<AppSettings>(
            System.Text.Json.JsonSerializer.Serialize(settings, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;

    public void Dispose()
    {
        _watcher?.Dispose();
        _saveTimer.Dispose();
        Flush();
    }
}
