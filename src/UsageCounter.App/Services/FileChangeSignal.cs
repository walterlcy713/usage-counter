namespace UsageCounter.App.Services;

/// <summary>
/// Change notifications for a few files, and nothing else: there is deliberately no way to read a watched
/// file through it (the CLI credentials file is watched, never opened).
/// </summary>
public interface IFileChangeSignal : IDisposable
{
    /// <summary>Raised (any thread) with the source name of the file that changed, was created or renamed.</summary>
    event Action<string>? Changed;
}

/// <summary><see cref="IFileChangeSignal"/> over one <see cref="FileSystemWatcher"/> per file, filtered on the file name.</summary>
public sealed class FileChangeSignal : IFileChangeSignal
{
    private readonly List<FileSystemWatcher> _watchers = [];

    /// <param name="files">Each path to watch, with the source name reported for it. Missing folders are skipped.</param>
    public FileChangeSignal(IEnumerable<(string Path, string Source)> files)
    {
        foreach (var (path, source) in files)
        {
            var dir = System.IO.Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
                continue;
            try
            {
                var watcher = new FileSystemWatcher(dir, System.IO.Path.GetFileName(path))
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                };
                watcher.Changed += (_, _) => Changed?.Invoke(source);
                watcher.Created += (_, _) => Changed?.Invoke(source);
                watcher.Renamed += (_, _) => Changed?.Invoke(source);
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch (Exception e) when (e is IOException or ArgumentException)
            {
                Log.Warn($"cannot watch {path}: {e.Message}");
            }
        }
    }

    public event Action<string>? Changed;

    public void Dispose()
    {
        foreach (var watcher in _watchers)
            watcher.Dispose();
        _watchers.Clear();
    }
}
