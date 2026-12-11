using UsageCounter.Core.Claude;

namespace UsageCounter.Core.Tests;

/// <summary>The former <c>UsageCounter.Probe --selftest</c> cases.</summary>
public sealed class ClaudeTests
{
    private static readonly TimeSpan Hk = TimeSpan.FromHours(8);

    [Fact]
    public void Usage_text_parses_three_windows_with_rounded_resets_and_lengths()
    {
        const string sample = """
            You are currently using your subscription to power your Claude Code usage

            Current session: 7% used · resets Oct 5, 5:19am (Asia/Hong_Kong)
            Current week (all models): 21% used · resets Oct 7, 6:59pm (Asia/Hong_Kong)
            Current week (Sonnet only): 3% used · resets Oct 7, 7pm (Asia/Hong_Kong)
            """;

        var windows = UsageTextParser.Parse(sample, new DateTimeOffset(2026, 10, 5, 1, 0, 0, Hk));

        Assert.Equal(
            [
                new Usage.Window("five_hour", 7, new DateTimeOffset(2026, 10, 5, 5, 20, 0, Hk), 300),
                new Usage.Window("seven_day", 21, new DateTimeOffset(2026, 10, 7, 19, 0, 0, Hk), 10080),
                new Usage.Window("seven_day_sonnet", 3, new DateTimeOffset(2026, 10, 7, 19, 1, 0, Hk), 10080),
            ],
            windows);
    }

    [Fact]
    public void Child_environment_strips_host_variables_and_keeps_user_ones()
    {
        var env = new Dictionary<string, string?>
        {
            ["CLAUDECODE"] = "1", ["CLAUDE_CODE_SESSION_ID"] = "x", ["CLAUDE_CODE_GIT_BASH_PATH"] = "y",
            ["CLAUDE_CONFIG_DIR"] = "z", ["HTTPS_PROXY"] = "p",
        };

        ClaudeChildEnvironment.Sanitize(env);

        Assert.Equal(["CLAUDE_CODE_GIT_BASH_PATH", "CLAUDE_CONFIG_DIR", "HTTPS_PROXY"], env.Keys.Order());
    }

    [Fact]
    public void Usage_cache_sets_window_lengths()
    {
        var dir = Path.Combine(Path.GetTempPath(), "usagecounter-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, ".claude.json");
        File.WriteAllText(file, """
            {"oauthAccount": {"accountUuid": "u1"},
             "cachedUsageUtilization": {"accountUuid": "u1", "fetchedAtMs": 1791000000000, "utilization": {
               "five_hour": {"utilization": 7, "resets_at": "2026-10-05T05:20:00+08:00"},
               "seven_day": {"utilization": 21, "resets_at": null},
               "seven_day_opus": {"utilization": 1}}}}
            """);
        try
        {
            var cached = ClaudeUsageCache.Read(file).Cached!;
            Assert.Equal([300, 10080, 10080], cached.Windows.Select(w => w.LengthMinutes));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Global_state_file_uses_config_dir_override()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qb-override");
        Assert.Equal(Path.Combine(dir, ".claude.json"), ClaudePaths.GlobalStateFile(dir));
        Assert.Equal(ClaudePaths.GlobalStateFile(), ClaudePaths.GlobalStateFile(null));
    }

    [Fact]
    public void Child_environment_sets_config_dir_override_after_sanitizing()
    {
        var env = new Dictionary<string, string?> { ["CLAUDECODE"] = "1", ["CLAUDE_CONFIG_DIR"] = "old" };

        ClaudeUsageCommand.BuildEnvironment(env, @"C:\cfg");

        Assert.Equal(@"C:\cfg", env["CLAUDE_CONFIG_DIR"]);
        Assert.False(env.ContainsKey("CLAUDECODE"));
    }

    [Fact]
    public void Child_environment_keeps_config_dir_without_override()
    {
        var env = new Dictionary<string, string?> { ["CLAUDE_CONFIG_DIR"] = "old" };

        ClaudeUsageCommand.BuildEnvironment(env, null);

        Assert.Equal("old", env["CLAUDE_CONFIG_DIR"]);
    }
}
