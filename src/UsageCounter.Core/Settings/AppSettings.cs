using System.Text.Json;
using System.Text.Json.Serialization;

namespace UsageCounter.Core.Settings;

public enum Anchor { TopLeft, TopRight, BottomLeft, BottomRight }

public enum Theme { System, Dark, Light }

// Every level keeps unknown keys in Extra, so a downgrade doesn't wipe newer settings.

/// <summary>The settings file, schema v2 (<c>docs/settings.md</c>).</summary>
public sealed record AppSettings
{
    public int SchemaVersion { get; set; } = SettingsStore.CurrentSchemaVersion;
    public PlacementSettings Placement { get; set; } = new();
    public bool AlwaysOnTop { get; set; } = true;
    public bool ClickThrough { get; set; }
    public int Opacity { get; set; } = 85;
    public Theme Theme { get; set; } = Theme.System;
    /// <summary><c>system</c>, <c>en</c> or <c>zh-Hant</c>.</summary>
    public string Language { get; set; } = "system";
    public ProvidersSettings Providers { get; set; } = new();
    public AlertSettings Alerts { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();
    public HintSettings Hints { get; set; } = new();
    public AdvancedSettings Advanced { get; set; } = new();

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record PlacementSettings
{
    /// <summary>Monitor device name; null = primary.</summary>
    public string? Monitor { get; set; }
    public Anchor Anchor { get; set; } = Anchor.TopRight;
    /// <summary>Distance from the anchor corner of the work area, in DIPs.</summary>
    public int OffsetX { get; set; } = 24;
    public int OffsetY { get; set; } = 24;

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record ProvidersSettings
{
    public ClaudeCodeSettings ClaudeCode { get; set; } = new();
    public CodexSettings Codex { get; set; } = new();
    public AntigravitySettings AntigravityGemini { get; set; } = new();
    public AntigravitySettings AntigravityClaude { get; set; } = new();

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record ClaudeCodeSettings
{
    public bool Visible { get; set; } = true;
    /// <summary>Opt-in (decision 020); turning it on shows the consent dialog only when no consent is recorded.</summary>
    public bool Polling { get; set; }
    /// <summary>When the user accepted the consent dialog; null = never, or cleared by an auto-disable.</summary>
    public DateTimeOffset? PollingConsentAt { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record CodexSettings
{
    public bool Visible { get; set; } = true;

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record AntigravitySettings
{
    public bool Visible { get; set; } = true;

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record AlertSettings
{
    public int ThresholdPercent { get; set; } = 90;
    public bool Toast { get; set; } = true;
    public bool ResetToast { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

public sealed record UpdateSettings
{
    public bool AutoCheck { get; set; } = true;

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>One-time reminder about the Claude data source.</summary>
public sealed record HintSettings
{
    /// <summary>The first-run tray balloon about where Claude numbers come from was shown.</summary>
    public bool PollingIntroShown { get; set; }

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}

/// <summary>File-only settings with no tray item.</summary>
public sealed record AdvancedSettings
{
    public int ClaudePollMinutes { get; set; } = 15;
    public string? ClaudeConfigDir { get; set; }
    public string? CodexHome { get; set; }
    public int AntigravityPollMinutes { get; set; } = 15;
    public string? AntigravityCliPath { get; set; }
    public string? AntigravityHome { get; set; }
    /// <summary><c>info</c> or <c>debug</c>.</summary>
    public string LogLevel { get; set; } = "info";

    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }
}
