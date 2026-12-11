using System.Globalization;

namespace UsageCounter.App;

/// <summary>Runs startup so that any failure is reported and the App can exit instead of lingering.</summary>
internal static class StartupGuard
{
    public static string FallbackLogPath => Path.Combine(Path.GetTempPath(), "UsageCounter-startup-error.log");

    /// <returns>True when <paramref name="body"/> completed.</returns>
    public static bool Run(Action body, Action<Exception> onFailure)
    {
        try
        {
            body();
            return true;
        }
        catch (Exception e)
        {
            onFailure(e);
            return false;
        }
    }

    /// <summary>Used when the regular log was never initialised.</summary>
    public static void WriteFallback(string path, Exception error)
    {
        try
        {
            File.AppendAllText(path,
                $"{DateTimeOffset.Now.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture)} ERROR startup failed: {error}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
