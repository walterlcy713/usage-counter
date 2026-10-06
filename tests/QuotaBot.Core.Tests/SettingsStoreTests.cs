using System.Text.Json.Nodes;
using QuotaBot.Core.Settings;

namespace QuotaBot.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quotabot-tests", Guid.NewGuid().ToString("N"));
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public SettingsStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Missing_file_gives_defaults_without_writing()
    {
        var s = new SettingsStore(SettingsPath).Load();

        Assert.False(File.Exists(SettingsPath));
        Assert.Equal(2, s.SchemaVersion);
        Assert.Equal(View.Card, s.View);
        Assert.Null(s.Placement.Monitor);
        Assert.Equal(Anchor.TopRight, s.Placement.Anchor);
        Assert.Equal((24, 24), (s.Placement.OffsetX, s.Placement.OffsetY));
        Assert.True(s.AlwaysOnTop);
        Assert.False(s.ClickThrough);
        Assert.Equal(85, s.Opacity);
        Assert.Equal(Theme.System, s.Theme);
        Assert.Equal("system", s.Language);
        Assert.True(s.Providers.ClaudeCode.Visible);
        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.Null(s.Providers.ClaudeCode.PollingConsentAt);
        Assert.False(s.Hints.PollingIntroShown);
        Assert.Null(s.Hints.LastPollingHintAt);
        Assert.True(s.Providers.Codex.Visible);
        Assert.Equal(1, s.Robot.Scale);
        Assert.Equal(15, s.Robot.BubbleIntervalMinutes);
        Assert.Equal(90, s.Alerts.ThresholdPercent);
        Assert.True(s.Alerts.Toast);
        Assert.False(s.Alerts.ResetToast);
        Assert.True(s.Updates.AutoCheck);
        Assert.Equal(15, s.Advanced.ClaudePollMinutes);
        Assert.Null(s.Advanced.ClaudeConfigDir);
        Assert.Null(s.Advanced.CodexHome);
        Assert.Equal("info", s.Advanced.LogLevel);
    }

    [Fact]
    public void Save_writes_camel_case_atomically_and_round_trips()
    {
        var store = new SettingsStore(SettingsPath);
        var s = store.Load();
        s.View = View.Robot;
        s.Placement.Anchor = Anchor.BottomLeft;
        s.Theme = Theme.Light;
        s.Language = "zh-Hant";

        store.Save(s);

        Assert.False(File.Exists(SettingsPath + ".tmp"));
        var json = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal("robot", (string?)json["view"]);
        Assert.Equal("bottomLeft", (string?)json["placement"]!["anchor"]);
        Assert.Equal("light", (string?)json["theme"]);
        Assert.Equal(15, (int?)json["advanced"]!["claudePollMinutes"]);
        Assert.True(json["placement"]!.AsObject().ContainsKey("monitor"));

        var back = store.Load();
        Assert.Equal(View.Robot, back.View);
        Assert.Equal(Anchor.BottomLeft, back.Placement.Anchor);
        Assert.Equal("zh-Hant", back.Language);
    }

    [Fact]
    public void Save_replaces_an_existing_file_and_a_stale_tmp()
    {
        File.WriteAllText(SettingsPath, "{}");
        File.WriteAllText(SettingsPath + ".tmp", "garbage");
        var store = new SettingsStore(SettingsPath);

        store.Save(new AppSettings { Opacity = 50 });

        Assert.Equal(50, store.Load().Opacity);
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void Corrupt_file_moves_to_bad_and_gives_defaults()
    {
        File.WriteAllText(SettingsPath + ".bad", "older bad");
        File.WriteAllText(SettingsPath, "{ \"view\": ");

        var s = new SettingsStore(SettingsPath).Load();

        Assert.Equal(View.Card, s.View);
        Assert.False(File.Exists(SettingsPath));
        Assert.Equal("{ \"view\": ", File.ReadAllText(SettingsPath + ".bad"));
    }

    [Fact]
    public void Unknown_keys_survive_at_every_level()
    {
        File.WriteAllText(SettingsPath, """
            { "schemaVersion": 1, "view": "strip", "future": {"a": [1,2]},
              "placement": {"anchor": "bottomRight", "snap": true},
              "providers": {"claudeCode": {"visible": false, "x": 1}, "codex": {"visible": true, "y": "z"}, "gemini": {"visible": true}},
              "robot": {"hat": "red"}, "alerts": {"sound": 1}, "updates": {"channel": "beta"}, "advanced": {"trace": true} }
            """);
        var store = new SettingsStore(SettingsPath);

        var s = store.Load();
        store.Save(s);

        Assert.Equal(View.Strip, s.View);
        Assert.False(s.Providers.ClaudeCode.Visible);
        var json = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal(2, (int?)json["future"]!["a"]![1]);
        Assert.True((bool?)json["placement"]!["snap"]);
        Assert.Equal(1, (int?)json["providers"]!["claudeCode"]!["x"]);
        Assert.Equal("z", (string?)json["providers"]!["codex"]!["y"]);
        Assert.True((bool?)json["providers"]!["gemini"]!["visible"]);
        Assert.Equal("red", (string?)json["robot"]!["hat"]);
        Assert.Equal(1, (int?)json["alerts"]!["sound"]);
        Assert.Equal("beta", (string?)json["updates"]!["channel"]);
        Assert.True((bool?)json["advanced"]!["trace"]);
    }

    [Theory]
    [InlineData(93, 100)]
    [InlineData(92, 85)]
    [InlineData(60, 50)]
    [InlineData(61, 70)]
    [InlineData(0, 50)]
    [InlineData(400, 100)]
    public void Opacity_snaps_to_nearest_allowed(int stored, int expected)
    {
        File.WriteAllText(SettingsPath, $$"""{"opacity": {{stored}}}""");
        Assert.Equal(expected, new SettingsStore(SettingsPath).Load().Opacity);
    }

    [Fact]
    public void Normalize_replaces_values_outside_the_allowed_sets()
    {
        File.WriteAllText(SettingsPath, """
            {"alerts": {"thresholdPercent": 85}, "robot": {"scale": 3, "bubbleIntervalMinutes": 20}, "advanced": {"claudePollMinutes": 2}}
            """);
        var s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(90, s.Alerts.ThresholdPercent);
        Assert.Equal(1, s.Robot.Scale);
        Assert.Equal(15, s.Robot.BubbleIntervalMinutes);
        Assert.Equal(5, s.Advanced.ClaudePollMinutes);

        File.WriteAllText(SettingsPath, """
            {"alerts": {"thresholdPercent": 70}, "robot": {"scale": 2, "bubbleIntervalMinutes": 0}, "advanced": {"claudePollMinutes": 30}}
            """);
        s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(70, s.Alerts.ThresholdPercent);
        Assert.Equal(2, s.Robot.Scale);
        Assert.Equal(0, s.Robot.BubbleIntervalMinutes);
        Assert.Equal(30, s.Advanced.ClaudePollMinutes);
    }

    [Fact]
    public void Migration_steps_run_in_order_back_up_the_old_file_and_save()
    {
        const string original = """{"schemaVersion": 1, "view": "strip", "oldName": 70}""";
        File.WriteAllText(SettingsPath, original);
        var steps = new List<Func<JsonObject, JsonObject>>
        {
            o => { o["alerts"] = new JsonObject { ["thresholdPercent"] = o["oldName"]!.GetValue<int>() }; o.Remove("oldName"); return o; },
            o => { o["view"] = "robot"; return o; },
        };

        var s = new SettingsStore(SettingsPath, currentSchemaVersion: 3, migrations: steps).Load();

        Assert.Equal(3, s.SchemaVersion);
        Assert.Equal(View.Robot, s.View);
        Assert.Equal(70, s.Alerts.ThresholdPercent);
        Assert.Equal(original, File.ReadAllText(Path.Combine(_dir, "settings.v1.json")));
        var saved = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal(3, (int?)saved["schemaVersion"]);
        Assert.Null(saved["oldName"]);
    }

    [Fact]
    public void Current_version_has_no_migration_and_no_backup()
    {
        Assert.Equal(2, SettingsStore.CurrentSchemaVersion);
        File.WriteAllText(SettingsPath, """{"schemaVersion": 2, "providers": {"claudeCode": {"polling": true, "pollingConsentAt": "2026-10-07T09:00:00+08:00"}}}""");
        var s = new SettingsStore(SettingsPath).Load();
        Assert.True(s.Providers.ClaudeCode.Polling);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.v1.json")));
        Assert.False(File.Exists(Path.Combine(_dir, "settings.v2.json")));
    }

    [Fact]
    public void App_paths_live_under_local_app_data()
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaBot");
        Assert.Equal(root, AppPaths.Root);
        Assert.Equal(Path.Combine(root, "settings.json"), AppPaths.SettingsFile);
        Assert.Equal(Path.Combine(root, "logs"), AppPaths.LogsDir);
        Assert.Equal(Path.Combine(root, "claude-probe-cwd"), AppPaths.ClaudeProbeCwd);
    }

    [Fact]
    public void Schema_version_zero_counts_as_one()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 0, "view": "strip"}""");
        var s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(View.Strip, s.View);
        Assert.False(File.Exists(SettingsPath + ".bad"));
    }

    [Fact]
    public void Null_sub_objects_get_defaults()
    {
        File.WriteAllText(SettingsPath, """
            {"alerts": null, "placement": null, "providers": {"claudeCode": null, "codex": null}, "robot": null, "updates": null, "advanced": null, "language": null}
            """);
        var s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(90, s.Alerts.ThresholdPercent);
        Assert.Equal(Anchor.TopRight, s.Placement.Anchor);
        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.True(s.Providers.Codex.Visible);
        Assert.Equal(1, s.Robot.Scale);
        Assert.True(s.Updates.AutoCheck);
        Assert.Equal("info", s.Advanced.LogLevel);
        Assert.Equal("system", s.Language);
        Assert.False(File.Exists(SettingsPath + ".bad"));

        File.WriteAllText(SettingsPath, """{"providers": null}""");
        Assert.True(new SettingsStore(SettingsPath).Load().Providers.Codex.Visible);
    }

    [Fact]
    public void Wrong_value_type_moves_to_bad()
    {
        File.WriteAllText(SettingsPath, """{"opacity": "high"}""");
        var s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(85, s.Opacity);
        Assert.True(File.Exists(SettingsPath + ".bad"));
        Assert.False(File.Exists(SettingsPath));
    }

    [Fact]
    public void Throwing_migration_moves_to_bad()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 1}""");
        var s = new SettingsStore(SettingsPath, 2, [_ => throw new InvalidOperationException("boom")]).Load();
        Assert.Equal(View.Card, s.View);
        Assert.True(File.Exists(SettingsPath + ".bad"));
    }

    [Theory]
    [InlineData("en", "debug", "en", "debug")]
    [InlineData("zh-Hant", "info", "zh-Hant", "info")]
    [InlineData("fr", "trace", "system", "info")]
    public void Language_and_log_level_are_normalized(string language, string logLevel, string expectedLanguage, string expectedLogLevel)
    {
        File.WriteAllText(SettingsPath, "{\"language\": \"" + language + "\", \"advanced\": {\"logLevel\": \"" + logLevel + "\"}}");
        var s = new SettingsStore(SettingsPath).Load();
        Assert.Equal(expectedLanguage, s.Language);
        Assert.Equal(expectedLogLevel, s.Advanced.LogLevel);
    }

    [Fact]
    public void Load_of_corrupt_file_reports_the_issue()
    {
        File.WriteAllText(SettingsPath, "{ not json");
        var store = new SettingsStore(SettingsPath);

        store.Load();

        Assert.NotNull(store.LastLoadIssue);
        Assert.Contains(".bad", store.LastLoadIssue);
    }

    [Fact]
    public void Load_of_good_file_has_no_issue()
    {
        File.WriteAllText(SettingsPath, """{"opacity": 70}""");
        var store = new SettingsStore(SettingsPath);
        Assert.Equal(70, store.Load().Opacity);
        Assert.Null(store.LastLoadIssue);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"opacity\": ")]
    [InlineData("{\n  // comment\n  \"opacity\": 70\n}")]
    public void TryRead_rejects_bad_content_without_touching_files(string content)
    {
        File.WriteAllText(SettingsPath, content);

        var ok = new SettingsStore(SettingsPath).TryRead(out _, out var error);

        Assert.False(ok);
        Assert.NotNull(error);
        Assert.False(File.Exists(SettingsPath + ".bad"));
        Assert.Equal(content, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void TryRead_normalises_good_content()
    {
        File.WriteAllText(SettingsPath, """{"opacity": 72}""");

        Assert.True(new SettingsStore(SettingsPath).TryRead(out var s, out var error));
        Assert.Null(error);
        Assert.Equal(70, s.Opacity);
    }

    [Fact]
    public void TryRead_does_not_write_migrations()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 1, "opacity": 50}""");
        var store = new SettingsStore(SettingsPath, 2, [root => root]);

        Assert.True(store.TryRead(out var s, out _));
        Assert.Equal(2, s.SchemaVersion);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.v1.json")));
        Assert.Contains("\"schemaVersion\": 1", File.ReadAllText(SettingsPath));
    }

    // ---------------- v1 -> v2 (decision 020) ----------------

    [Fact]
    public void V1_file_migrates_to_v2_with_polling_off_and_hints_and_a_backup()
    {
        const string v1 = """
            {"schemaVersion": 1, "view": "strip",
             "providers": {"claudeCode": {"visible": true, "polling": true, "pollingConsentAt": "2026-10-01T00:00:00+08:00", "keep": 1}}}
            """;
        File.WriteAllText(SettingsPath, v1);

        var s = new SettingsStore(SettingsPath).Load();

        Assert.Equal(2, s.SchemaVersion);
        Assert.Equal(View.Strip, s.View);
        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.Null(s.Providers.ClaudeCode.PollingConsentAt);
        Assert.False(s.Hints.PollingIntroShown);
        Assert.Null(s.Hints.LastPollingHintAt);
        Assert.Equal(v1, File.ReadAllText(Path.Combine(_dir, "settings.v1.json")));
        var saved = JsonNode.Parse(File.ReadAllText(SettingsPath))!;
        Assert.Equal(2, (int?)saved["schemaVersion"]);
        Assert.False((bool)saved["providers"]!["claudeCode"]!["polling"]!);
        Assert.Null(saved["providers"]!["claudeCode"]!["pollingConsentAt"]);
        Assert.Equal(1, (int?)saved["providers"]!["claudeCode"]!["keep"]);
        Assert.False((bool)saved["hints"]!["pollingIntroShown"]!);
    }

    [Fact]
    public void V1_file_without_schema_version_or_providers_migrates()
    {
        File.WriteAllText(SettingsPath, """{"opacity": 70, "providers": null, "hints": {"pollingIntroShown": true}}""");

        var s = new SettingsStore(SettingsPath).Load();

        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.True(s.Hints.PollingIntroShown);
        Assert.True(File.Exists(Path.Combine(_dir, "settings.v1.json")));
    }

    [Fact]
    public void TryRead_migrates_v1_in_memory_only()
    {
        const string v1 = """{"schemaVersion": 1, "providers": {"claudeCode": {"polling": true}}}""";
        File.WriteAllText(SettingsPath, v1);

        Assert.True(new SettingsStore(SettingsPath).TryRead(out var s, out _));
        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.Equal(v1, File.ReadAllText(SettingsPath));
        Assert.False(File.Exists(Path.Combine(_dir, "settings.v1.json")));
    }

    [Fact]
    public void Hand_edited_polling_without_consent_is_turned_off_saved_and_reported()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 2, "providers": {"claudeCode": {"polling": true}}}""");
        var store = new SettingsStore(SettingsPath);

        var s = store.Load();

        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.Contains("polling needs consent; turned off", store.LastLoadWarnings);
        Assert.False((bool)JsonNode.Parse(File.ReadAllText(SettingsPath))!["providers"]!["claudeCode"]!["polling"]!);
    }

    [Fact]
    public void TryRead_turns_off_polling_without_consent_and_reports_it()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 2, "providers": {"claudeCode": {"polling": true}}}""");
        var store = new SettingsStore(SettingsPath);

        Assert.True(store.TryRead(out var s, out _));
        Assert.False(s.Providers.ClaudeCode.Polling);
        Assert.Contains("polling needs consent; turned off", store.LastLoadWarnings);
    }

    [Fact]
    public void Polling_with_consent_stays_on_without_warning()
    {
        File.WriteAllText(SettingsPath, """{"schemaVersion": 2, "providers": {"claudeCode": {"polling": true, "pollingConsentAt": "2026-10-07T09:00:00+08:00"}}}""");
        var store = new SettingsStore(SettingsPath);

        Assert.True(store.Load().Providers.ClaudeCode.Polling);
        Assert.Empty(store.LastLoadWarnings);
    }

    [Fact]
    public void V2_round_trips_consent_and_hints()
    {
        var at = new DateTimeOffset(2026, 10, 7, 9, 30, 0, TimeSpan.FromHours(8));
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings
        {
            Providers = new() { ClaudeCode = new() { Polling = true, PollingConsentAt = at } },
            Hints = new() { PollingIntroShown = true, LastPollingHintAt = at },
        });

        var s = store.Load();

        Assert.True(s.Providers.ClaudeCode.Polling);
        Assert.Equal(at, s.Providers.ClaudeCode.PollingConsentAt);
        Assert.True(s.Hints.PollingIntroShown);
        Assert.Equal(at, s.Hints.LastPollingHintAt);
    }
}
