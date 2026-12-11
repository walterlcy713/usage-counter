using System.Text.Json;
using UsageCounter.Core.Antigravity;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Tests;

public sealed class AntigravityUsageParserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Parses_both_pools_and_orders_five_hour_before_weekly()
    {
        const string json = """
        {
          "status": "SUCCESS",
          "command": {
            "name": "usage",
            "data": {
              "groups": [
                {
                  "name": "Gemini Models",
                  "buckets": [
                    { "id": "gemini-weekly", "window": "weekly", "remaining_fraction": 0.947, "reset_time": "2026-12-16T18:29:33Z" },
                    { "id": "gemini-5h", "window": "5h", "remaining_fraction": 0.815, "reset_time": "2026-12-10T23:29:33Z" }
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "buckets": [
                    { "id": "3p-weekly", "window": "weekly", "remaining_fraction": 1 },
                    { "id": "3p-5h", "window": "5h", "remaining_fraction": 1 }
                  ]
                }
              ]
            }
          }
        }
        """;

        var snapshots = AntigravityUsageParser.Parse(json, Now);

        Assert.Equal(2, snapshots.Count);

        var gemini = snapshots[0];
        Assert.Equal(Provider.AntigravityGemini, gemini.Provider);
        Assert.Equal(SnapshotSource.AntigravityUsageCommand, gemini.Source);
        Assert.Equal(["five_hour", "seven_day"], gemini.Windows.Select(w => w.Id));
        Assert.Equal(18.5, gemini.Windows[0].UsedPercent, 2);
        Assert.Equal(300, gemini.Windows[0].LengthMinutes);
        Assert.Equal(DateTimeOffset.Parse("2026-12-10T23:29:33Z"), gemini.Windows[0].ResetsAt);
        Assert.Equal(5.3, gemini.Windows[1].UsedPercent, 2);
        Assert.Equal(10080, gemini.Windows[1].LengthMinutes);

        var claude = snapshots[1];
        Assert.Equal(Provider.AntigravityClaude, claude.Provider);
        Assert.Equal(["five_hour", "seven_day"], claude.Windows.Select(w => w.Id));
        Assert.All(claude.Windows, w =>
        {
            Assert.Equal(0, w.UsedPercent);
            Assert.Null(w.ResetsAt);
        });
    }

    [Fact]
    public void Skips_empty_or_non_success_output()
    {
        Assert.Empty(AntigravityUsageParser.Parse("", Now));
        Assert.Empty(AntigravityUsageParser.Parse("""{"status":"ERROR"}""", Now));
        Assert.ThrowsAny<JsonException>(() => AntigravityUsageParser.Parse("not json", Now));
    }

    [Fact]
    public void Command_classify_detects_logged_out_and_invalid_json()
    {
        var loggedOut = AntigravityUsageCommand.Classify(1, TimeSpan.FromSeconds(1), "", "Not logged in. Please sign in.", Now);
        Assert.Equal(AntigravityCommandOutcome.LoggedOut, loggedOut.Outcome);

        var badJson = AntigravityUsageCommand.Classify(0, TimeSpan.FromSeconds(1), "not json", "", Now);
        Assert.Equal(AntigravityCommandOutcome.Failed, badJson.Outcome);
    }

    [Fact]
    public void Child_environment_strips_antigravity_host_variables_only()
    {
        var env = new Dictionary<string, string?>
        {
            ["ANTIGRAVITY_LS_ADDRESS"] = "127.0.0.1:1234",
            ["ANTIGRAVITY_CSRF_TOKEN"] = "secret",
            ["ANTIGRAVITY_CONVERSATION_ID"] = "abc",
            ["PATH"] = "C:\\Windows",
            ["HTTPS_PROXY"] = "http://127.0.0.1:7890",
        };

        AntigravityChildEnvironment.Sanitize(env);

        Assert.False(env.ContainsKey("ANTIGRAVITY_LS_ADDRESS"));
        Assert.False(env.ContainsKey("ANTIGRAVITY_CSRF_TOKEN"));
        Assert.False(env.ContainsKey("ANTIGRAVITY_CONVERSATION_ID"));
        Assert.Equal("C:\\Windows", env["PATH"]);
        Assert.Equal("http://127.0.0.1:7890", env["HTTPS_PROXY"]);
    }
}
