using System.Security.Cryptography;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Services;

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
    private bool _savePending;

    public SettingsService(string path)
    {
        _path = Path.GetFullPath(path);
        _store = new SettingsStore(_path);
        Current = _store.Load();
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

    public string FilePath => _path;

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
            catch (IOException e)
            {
                Warning?.Invoke($"settings save failed: {e.Message}");
            }
        }
    }

    private void OnFileEvent()
    {
        // Editors save in several steps; retry briefly while the file is locked or half-written.
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                lock (_gate)
                {
                    var hash = HashOfFile();
                    if (hash is null || hash == _lastHash)
                        return;
                    _lastHash = hash;
                    Current = _store.Load();
                    _lastHash = HashOfFile();
                }
                Changed?.Invoke();
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(50);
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
