using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace QuotaBot.Core.Settings;

/// <summary>Loads, migrates, normalizes and atomically saves the settings file.</summary>
public sealed class SettingsStore
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>Step i migrates schema v(i+1) to v(i+2). Empty while the schema is v1.</summary>
    public static readonly IReadOnlyList<Func<JsonObject, JsonObject>> Migrations = [];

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

    public AppSettings Load()
    {
        if (!File.Exists(_path))
            return new AppSettings();

        var text = File.ReadAllText(_path);
        JsonObject root;
        try
        {
            root = JsonNode.Parse(text) as JsonObject ?? throw new JsonException("settings root is not an object");
        }
        catch (JsonException)
        {
            File.Move(_path, _path + ".bad", overwrite: true);
            return new AppSettings();
        }

        var version = root["schemaVersion"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : 1;
        var migrated = version < _currentVersion;
        if (migrated)
        {
            for (var step = version; step < _currentVersion; step++)
                root = _migrations[step - 1](root);
            root["schemaVersion"] = _currentVersion;
        }

        AppSettings settings;
        try
        {
            settings = root.Deserialize<AppSettings>(JsonOptions) ?? new AppSettings();
        }
        catch (JsonException)
        {
            File.Move(_path, _path + ".bad", overwrite: true);
            return new AppSettings();
        }

        Normalize(settings);
        if (migrated)
        {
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

    public static void Normalize(AppSettings s)
    {
        s.Opacity = Opacities.MinBy(o => Math.Abs(o - s.Opacity));
        if (!Thresholds.Contains(s.Alerts.ThresholdPercent))
            s.Alerts.ThresholdPercent = 90;
        if (!Scales.Contains(s.Robot.Scale))
            s.Robot.Scale = 1;
        if (!BubbleIntervals.Contains(s.Robot.BubbleIntervalMinutes))
            s.Robot.BubbleIntervalMinutes = 15;
        if (s.Advanced.ClaudePollMinutes < MinClaudePollMinutes)
            s.Advanced.ClaudePollMinutes = MinClaudePollMinutes;
    }
}
