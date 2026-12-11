using System.Globalization;

namespace UsageCounter.App;

/// <summary>Minimal thread-safe file logger: <c>usagecounter-yyyyMMdd.log</c>, kept for 7 days.</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string? _dir;

    public static bool DebugEnabled { get; set; }

    public static bool IsInitialized => _dir is not null;

    public static void Init(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        _dir = dir;
        foreach (var file in System.IO.Directory.EnumerateFiles(dir, "usagecounter-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < DateTime.Now.AddDays(-7))
                    File.Delete(file);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);
    public static void Error(string message) => Write("ERROR", message);

    public static void Debug(string message)
    {
        if (DebugEnabled)
            Write("DEBUG", message);
    }

    private static void Write(string level, string message)
    {
        if (_dir is null)
            return;
        var now = DateTimeOffset.Now;
        var line = $"{now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture)} {level} {message}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                File.AppendAllText(Path.Combine(_dir, $"usagecounter-{now:yyyyMMdd}.log"), line);
            }
            catch (IOException) { }
        }
    }
}
