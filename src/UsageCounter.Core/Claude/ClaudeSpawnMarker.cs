using System.Globalization;

namespace UsageCounter.Core.Claude;

/// <summary>
/// <c>claude-spawn-inflight</c>: exists from just before a <c>/usage</c> spawn until its post-check has been
/// handled. Found at startup, it means the App exited before the post-check, which is then redone once.
/// A null path disables it. Failures to write or delete are ignored: the marker is a safety net, not a lock.
/// </summary>
public static class ClaudeSpawnMarker
{
    public const string FileName = "claude-spawn-inflight";

    public static void Write(string? path, DateTimeOffset now)
    {
        if (path is null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, now.ToString("O", CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static void Delete(string? path)
    {
        if (path is null)
            return;
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static bool Exists(string? path) => path is not null && File.Exists(path);
}
