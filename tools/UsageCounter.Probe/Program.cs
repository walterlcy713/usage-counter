// Headless soak runner for "Does /usage polling log the user out?".
// Polls Claude Usage the way UsageCounter will (cache first, spawn `claude -p "/usage"` when stale)
// and appends one JSON line per poll to %LOCALAPPDATA%\UsageCounter\logs\soak-<date>.jsonl.
//
//   UsageCounter.Probe --codex-once
//   UsageCounter.Probe --once
//   UsageCounter.Probe [--interval-minutes 15] [--max-cache-minutes 15] [--hours 8]

using System.Text.Json;
using System.Text.Json.Serialization;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Codex;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Usage;

if (args.Contains("--codex-once"))
    return CodexOnce();

var interval = TimeSpan.FromMinutes(Option("--interval-minutes", 15));
var maxCacheAge = TimeSpan.FromMinutes(Option("--max-cache-minutes", 15));
var runFor = TimeSpan.FromHours(Option("--hours", 8));
var once = args.Contains("--once");

var logDir = AppPaths.LogsDir;
Directory.CreateDirectory(logDir);

var stateFile = ClaudePaths.GlobalStateFile();
var command = new ClaudeUsageCommand(AppPaths.ClaudeProbeCwd, TimeSpan.FromSeconds(20));
var poller = new ClaudeUsagePoller(stateFile, command, maxCacheAge);
var jsonOptions = new JsonSerializerOptions
{
    Converters = { new JsonStringEnumConverter() },
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
};

var startAccount = ClaudeUsageCache.Read(stateFile).AccountUuid;
var deadline = DateTimeOffset.Now + runFor;
Console.WriteLine($"UsageCounter.Probe: state={stateFile} cli={ClaudePaths.FindCli() ?? "<not found>"} interval={interval} until={deadline:O}");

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
        authBefore = report.AuthBefore,
        authAfter = report.AuthAfter,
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

    if (report.Command?.Outcome == UsageCommandOutcome.SignedOutDuringPoll)
    {
        // The spawn signed the CLI out (decision 020): never poll again in this run.
        Log(new { at = DateTimeOffset.Now, stopped = "claude CLI was signed out during /usage; probe stopped" });
        break;
    }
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

// One JSON line with the newest Codex Snapshot, for comparison with tools/codex-latest.mjs.
static int CodexOnce()
{
    var snapshot = new CodexRolloutReader(CodexPaths.Home(null)).Refresh();
    var line = snapshot is null
        ? "null"
        : JsonSerializer.Serialize(new
        {
            observedAt = Iso(snapshot.ObservedAt),
            windows = snapshot.Windows.Select(w => new
            {
                id = w.Id,
                usedPercent = w.UsedPercent,
                resetsAt = w.ResetsAt is { } r ? Iso(r) : null,
                lengthMinutes = w.LengthMinutes,
            }),
        });
    Console.WriteLine(line);
    return 0;

    static string Iso(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
}
