namespace UsageCounter.Core.Settings;

/// <summary>Per-user data outside Velopack's <c>current\</c> folder, so it survives updates.</summary>
public static class AppPaths
{
    public static string Root { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UsageCounter");

    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string LogsDir => Path.Combine(Root, "logs");
    public static string ClaudeProbeCwd => Path.Combine(Root, "claude-probe-cwd");
}
