// Headless soak runner for "Does /usage polling log the user out?".
// Polls Claude Usage the way QuotaBot will (cache first, spawn `claude -p "/usage"` when stale)
// and appends one JSON line per poll to %LOCALAPPDATA%\QuotaBot\logs\soak-<date>.jsonl.
//
//   QuotaBot.Probe --selftest
//   QuotaBot.Probe --once
//   QuotaBot.Probe [--interval-minutes 15] [--max-cache-minutes 15] [--hours 8]

using System.Text.Json;
using System.Text.Json.Serialization;
using QuotaBot.Core.Claude;
using QuotaBot.Core.Usage;

if (args.Contains("--selftest"))
    return SelfTest.Run();

var interval = TimeSpan.FromMinutes(Option("--interval-minutes", 15));
var maxCacheAge = TimeSpan.FromMinutes(Option("--max-cache-minutes", 15));
var runFor = TimeSpan.FromHours(Option("--hours", 8));
var once = args.Contains("--once");

var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaBot");
var logDir = Path.Combine(appData, "logs");
Directory.CreateDirectory(logDir);

var stateFile = ClaudePaths.GlobalStateFile();
var command = new ClaudeUsageCommand(Path.Combine(appData, "claude-probe-cwd"), TimeSpan.FromSeconds(20));
var poller = new ClaudeUsagePoller(stateFile, command, maxCacheAge);
var jsonOptions = new JsonSerializerOptions
{
    Converters = { new JsonStringEnumConverter() },
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};

var startAccount = ClaudeUsageCache.Read(stateFile).AccountUuid;
var deadline = DateTimeOffset.Now + runFor;
Console.WriteLine($"QuotaBot.Probe: state={stateFile} cli={ClaudePaths.FindCli() ?? "<not found>"} interval={interval} until={deadline:O}");

while (true)
{
    var now = DateTimeOffset.Now;
    PollReport report;
    try
    {
        report = await poller.PollAsync(now, CancellationToken.None);
    }
    catch (Exception e)
    {
        Log(new { at = now, error = e.GetType().Name, message = e.Message });
        report = new PollReport(PollDecision.NotLoggedIn, null, null, null);
    }

    var account = ClaudeUsageCache.Read(stateFile).AccountUuid;
    Log(new
    {
        at = now,
        decision = report.Decision,
        cacheAgeMinutes = report.CacheAgeBefore is { } age ? Math.Round(age.TotalMinutes, 1) : (double?)null,
        command = report.Command is { } c
            ? new { outcome = c.Outcome, exit = c.ExitCode, seconds = Math.Round(c.Duration.TotalSeconds, 2), detail = c.Detail }
            : null,
        snapshot = report.Snapshot is { } s
            ? new { source = s.Source, observedAt = s.ObservedAt, windows = s.Windows }
            : null,
        loggedIn = account is not null,
        sameAccountAsStart = account == startAccount,
    });

    if (once || DateTimeOffset.Now + interval > deadline)
        break;
    await Task.Delay(interval);
}

return 0;

int Option(string name, int fallback)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var value) ? value : fallback;
}

void Log(object entry)
{
    var line = JsonSerializer.Serialize(entry, jsonOptions);
    Console.WriteLine(line);
    File.AppendAllText(Path.Combine(logDir, $"soak-{DateTime.Now:yyyyMMdd}.jsonl"), line + Environment.NewLine);
}

static class SelfTest
{
    public static int Run()
    {
        const string sample = """
            You are currently using your subscription to power your Claude Code usage

            Current session: 7% used · resets Oct 5, 5:19am (Asia/Hong_Kong)
            Current week (all models): 21% used · resets Oct 7, 6:59pm (Asia/Hong_Kong)
            Current week (Sonnet only): 3% used · resets Oct 7, 7pm (Asia/Hong_Kong)
            """;
        var now = new DateTimeOffset(2026, 10, 5, 1, 0, 0, TimeSpan.FromHours(8));
        var windows = UsageTextParser.Parse(sample, now);

        var failures = new List<string>();
        Expect(windows.Count == 3, $"3 windows, got {windows.Count}");
        Expect(windows is [{ Id: "five_hour", UsedPercent: 7 }, ..], "five_hour 7%");
        Expect(windows.ElementAtOrDefault(0)?.ResetsAt == new DateTimeOffset(2026, 10, 5, 5, 20, 0, TimeSpan.FromHours(8)),
            $"five_hour resets 05:20 (statusLine said 05:20:00), got {windows.ElementAtOrDefault(0)?.ResetsAt:O}");
        Expect(windows.ElementAtOrDefault(1) is { Id: "seven_day", UsedPercent: 21 }, "seven_day 21%");
        Expect(windows.ElementAtOrDefault(1)?.ResetsAt == new DateTimeOffset(2026, 10, 7, 19, 0, 0, TimeSpan.FromHours(8)),
            $"seven_day resets 19:00, got {windows.ElementAtOrDefault(1)?.ResetsAt:O}");
        Expect(windows.ElementAtOrDefault(2) is { Id: "seven_day_sonnet", UsedPercent: 3 }, "seven_day_sonnet 3%");
        Expect(windows.ElementAtOrDefault(2)?.ResetsAt == new DateTimeOffset(2026, 10, 7, 19, 1, 0, TimeSpan.FromHours(8)),
            "hour-only reset parses");

        var env = new Dictionary<string, string?>
        {
            ["CLAUDECODE"] = "1", ["CLAUDE_CODE_SESSION_ID"] = "x", ["CLAUDE_CODE_GIT_BASH_PATH"] = "y",
            ["CLAUDE_CONFIG_DIR"] = "z", ["HTTPS_PROXY"] = "p",
        };
        ClaudeChildEnvironment.Sanitize(env);
        Expect(env.Keys.Order().SequenceEqual(["CLAUDE_CODE_GIT_BASH_PATH", "CLAUDE_CONFIG_DIR", "HTTPS_PROXY"]),
            $"host variables stripped, user ones kept: {string.Join(",", env.Keys)}");

        foreach (var failure in failures)
            Console.WriteLine("FAIL " + failure);
        Console.WriteLine(failures.Count == 0 ? "selftest: all passed" : $"selftest: {failures.Count} failed");
        return failures.Count == 0 ? 0 : 1;

        void Expect(bool ok, string what)
        {
            if (!ok) failures.Add(what);
        }
    }
}
