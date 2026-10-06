using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace QuotaBot.Core.Settings;

/// <summary>Loads, migrates, normalizes and atomically saves the settings file.</summary>
public sealed class SettingsStore
{
    public const int CurrentSchemaVersion = 2;

    /// <summary>Step i migrates schema v(i+1) to v(i+2).</summary>
    public static readonly IReadOnlyList<Func<JsonObject, JsonObject>> Migrations = [MigrateV1ToV2];

    /// <summary>
    /// v1 turned Claude usage polling on without asking (decision 020): force it off, clear any consent,
    /// and add the <c>hints</c> defaults. Unknown keys are kept.
    /// </summary>
    private static JsonObject MigrateV1ToV2(JsonObject root)
    {
        if (root["providers"] is JsonObject providers && providers["claudeCode"] is JsonObject claude)
        {
            claude["polling"] = false;
            claude.Remove("pollingConsentAt");
        }
        if (root["hints"] is not JsonObject)
            root["hints"] = new JsonObject { ["pollingIntroShown"] = false, ["lastPollingHintAt"] = null };
        return root;
    }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly int[] Opacities = [50, 70, 85, 100]; // ascending: a tie snaps down
    private static readonly int[] Thresholds = [70, 80, 90, 95];
    private static readonly int[] Scales = [1, 2];
    private static readonly int[] BubbleIntervals = [0, 15, 30, 60];
    private static readonly string[] Languages = ["system", "en", "zh-Hant"];
    private static readonly string[] LogLevels = ["info", "debug"];
    private const int MinClaudePollMinutes = 5;

    private readonly string _path;
    private readonly int _currentVersion;
    private readonly IReadOnlyList<Func<JsonObject, JsonObject>> _migrations;

    public SettingsStore(string path) : this(path, CurrentSchemaVersion, Migrations) { }

    /// <summary>For tests of the migration hook.</summary>
    public SettingsStore(string path, int currentSchemaVersion, IReadOnlyList<Func<JsonObject, JsonObject>> migrations)
    {
        _path = path;
        _currentVersion = currentSchemaVersion;
        _migrations = migrations;
    }

    /// <summary>Values the last <see cref="Load"/> or <see cref="TryRead"/> had to correct, for a WARN log.</summary>
    public IReadOnlyList<string> LastLoadWarnings { get; private set; } = [];

    /// <summary>Set when the last <see cref="Load"/> moved a broken file to <c>.bad</c>, with the reason.</summary>
    public string? LastLoadIssue { get; private set; }

    public AppSettings Load()
    {
        LastLoadIssue = null;
        LastLoadWarnings = [];
        if (!File.Exists(_path))
            return new AppSettings();

        var text = File.ReadAllText(_path);
        try
        {
            return LoadFrom(text);
        }
        catch (Exception e) when (e is not IOException and not UnauthorizedAccessException)
        {
            // Anything wrong with the content (bad JSON, wrong value types, a failing migration):
            // keep the file for the user to inspect and start with defaults.
            File.Move(_path, _path + ".bad", overwrite: true);
            LastLoadIssue = $"settings file unreadable, kept as {Path.GetFileName(_path)}.bad and using defaults: {e.GetType().Name}: {e.Message}";
            return new AppSettings();
        }
    }

    /// <summary>
    /// Reads, migrates and normalises like <see cref="Load"/>, but never moves or writes files —
    /// for live reloads, where the file may be half-written by an editor.
    /// </summary>
    public bool TryRead(out AppSettings settings, out Exception? error)
    {
        settings = new AppSettings();
        error = null;
        LastLoadWarnings = [];
        if (!File.Exists(_path))
            return true;
        try
        {
            settings = Parse(File.ReadAllText(_path), out _, out _);
            return true;
        }
        catch (Exception e) when (e is not IOException and not UnauthorizedAccessException)
        {
            error = e;
            return false;
        }
    }

    private AppSettings Parse(string text, out bool migrated, out int version)
    {
        var root = JsonNode.Parse(text) as JsonObject ?? throw new JsonException("settings root is not an object");

        version = root["schemaVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? Math.Max(1, n) : 1;
        migrated = version < _currentVersion;
        if (migrated)
        {
            for (var step = version; step < _currentVersion; step++)
                root = _migrations[step - 1](root);
            root["schemaVersion"] = _currentVersion;
        }

        var settings = root.Deserialize<AppSettings>(JsonOptions) ?? new AppSettings();
        LastLoadWarnings = Normalize(settings);
        return settings;
    }

    private AppSettings LoadFrom(string text)
    {
        var settings = Parse(text, out var migrated, out var version);
        if (migrated || LastLoadWarnings.Count > 0)
        {
            if (migrated)
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(_path) ?? ".", $"settings.v{version}.json"), text);
            Save(settings);
        }
        return settings;
    }

    public void Save(AppSettings settings)
    {
        var dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(tmp, _path, overwrite: true);
    }

    public const string PollingNeedsConsent = "polling needs consent; turned off";

    /// <summary>Fills null sections with defaults and snaps values into their allowed sets.</summary>
    /// <returns>Corrections worth a WARN (a hand-edited <c>polling: true</c> without consent).</returns>
    public static IReadOnlyList<string> Normalize(AppSettings s)
    {
        var warnings = new List<string>();
        // Hand-edited files may hold "section": null; JSON null bypasses the property initializers.
        s.Placement ??= new();
        s.Providers ??= new();
        s.Providers.ClaudeCode ??= new();
        s.Providers.Codex ??= new();
        s.Robot ??= new();
        s.Alerts ??= new();
        s.Updates ??= new();
        s.Hints ??= new();
        s.Advanced ??= new();
        if (!Languages.Contains(s.Language))
            s.Language = "system";
        if (!LogLevels.Contains(s.Advanced.LogLevel))
            s.Advanced.LogLevel = "info";

        s.Opacity = Opacities.MinBy(o => Math.Abs(o - s.Opacity));
        if (!Thresholds.Contains(s.Alerts.ThresholdPercent))
            s.Alerts.ThresholdPercent = 90;
        if (!Scales.Contains(s.Robot.Scale))
            s.Robot.Scale = 1;
        if (!BubbleIntervals.Contains(s.Robot.BubbleIntervalMinutes))
            s.Robot.BubbleIntervalMinutes = 15;
        if (s.Advanced.ClaudePollMinutes < MinClaudePollMinutes)
            s.Advanced.ClaudePollMinutes = MinClaudePollMinutes;
        // Polling only ever runs after the consent dialog (decision 020).
        if (s.Providers.ClaudeCode.Polling && s.Providers.ClaudeCode.PollingConsentAt is null)
        {
            s.Providers.ClaudeCode.Polling = false;
            warnings.Add(PollingNeedsConsent);
        }
        return warnings;
    }
}
