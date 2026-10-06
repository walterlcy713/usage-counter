using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuotaBot.App.Presentation;

public sealed record RobotAnimation
{
    public int Frames { get; init; }
    public bool Loop { get; init; }
    public bool HoldLast { get; init; }
    public IReadOnlyList<string> MoodVariants { get; init; } = [];
}

/// <summary><c>assets/robot/robot.json</c>: frame size, fps and the animations (<c>docs/robot-art-brief.md</c>).</summary>
public sealed record RobotManifest
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public int FrameSize { get; init; } = 96;
    public int Fps { get; init; } = 8;

    [JsonPropertyName("animations")]
    public Dictionary<string, RobotAnimation> Animations { get; init; } = [];

    public static RobotManifest Parse(string json) =>
        JsonSerializer.Deserialize<RobotManifest>(json, Options) ?? throw new JsonException("robot.json is empty");

    public static RobotManifest Load(string path) => Parse(File.ReadAllText(path));

    public static string AssetDir => Path.Combine(AppContext.BaseDirectory, "assets", "robot");

    /// <summary>The strip file for an animation, or its mood variant (<c>hover@idle_sweat.png</c>).</summary>
    public static string StripFile(string animation, string? variant) =>
        variant is null ? animation + ".png" : $"{animation}@{variant}.png";
}
