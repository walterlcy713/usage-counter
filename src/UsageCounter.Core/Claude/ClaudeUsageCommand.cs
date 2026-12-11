using System.Diagnostics;
using System.Text.Json;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Claude;

public enum UsageCommandOutcome
{
    Ok,
    /// <summary>The CLI is logged in without a subscription, so it printed a cost block instead.</summary>
    NoSubscription,
    /// <summary>Header only, no rows — typically the usage endpoint is rate limited and nothing is cached.</summary>
    Unavailable,
    LoggedOut,
    /// <summary>The CLI treated <c>/usage</c> as a prompt and called the model — must never happen silently.</summary>
    SentToModel,
    CliNotFound,
    Timeout,
    Failed,
    /// <summary>
    /// <c>claude auth status</c> said signed in before the spawn and signed out after it (decision 020):
    /// the run signed the CLI out, so polling turns itself off.
    /// </summary>
    SignedOutDuringPoll,
}

public sealed record UsageCommandResult(
    UsageCommandOutcome Outcome,
    int? ExitCode,
    TimeSpan Duration,
    IReadOnlyList<Window> Windows,
    string? Detail);

/// <summary>
/// Runs <c>claude -p "/usage"</c> — a local command that prints account-level Usage without a
/// model request. Claude Code fetches the numbers with its own login; UsageCounter never sees a token.
/// </summary>
public sealed class ClaudeUsageCommand(string workingDirectory, TimeSpan timeout, string? configDirOverride = null)
{
    private static readonly string[] LoggedOutMarkers =
        ["Not logged in", "Please run /login", "Invalid API key", "OAuth token has expired", "authentication_error"];

    public async Task<UsageCommandResult> RunAsync(CancellationToken cancellationToken)
    {
        var cli = ClaudePaths.FindCli();
        if (cli is null)
            return new UsageCommandResult(UsageCommandOutcome.CliNotFound, null, TimeSpan.Zero, [], null);

        Directory.CreateDirectory(workingDirectory);
        var startInfo = new ProcessStartInfo(cli)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in (string[])["-p", "/usage", "--output-format", "json", "--no-session-persistence"])
            startInfo.ArgumentList.Add(arg);
        BuildEnvironment(startInfo.Environment, configDirOverride);

        cancellationToken.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        using var process = Process.Start(startInfo)!;
        // Once started, the CLI is never killed on cancel: killing it mid-refresh may corrupt its
        // credentials. It finishes, or is killed only when its own timeout runs out.
        process.StandardInput.Close();
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutSource = new CancellationTokenSource(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            return new UsageCommandResult(UsageCommandOutcome.Timeout, null, stopwatch.Elapsed, [], null);
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        return Classify(process.ExitCode, stopwatch.Elapsed, stdout, stderr);
    }

    /// <summary>Strips host-session variables, then points the child at the configured config dir.</summary>
    internal static void BuildEnvironment(IDictionary<string, string?> environment, string? configDirOverride)
    {
        ClaudeChildEnvironment.Sanitize(environment);
        if (!string.IsNullOrWhiteSpace(configDirOverride))
            environment["CLAUDE_CONFIG_DIR"] = configDirOverride;
    }

    private static UsageCommandResult Classify(int exitCode, TimeSpan duration, string stdout, string stderr)
    {
        string? text = null;
        var turns = 0;
        try
        {
            using var envelope = JsonDocument.Parse(stdout);
            var root = envelope.RootElement;
            text = root.TryGetProperty("result", out var result) ? result.GetString() : null;
            turns = root.TryGetProperty("num_turns", out var n) && n.TryGetInt32(out var t) ? t : 0;
        }
        catch (JsonException)
        {
            text = stdout;
        }

        var combined = $"{text}\n{stderr}";
        var detail = FirstLine(text) ?? FirstLine(stderr);

        if (turns > 0)
            return new UsageCommandResult(UsageCommandOutcome.SentToModel, exitCode, duration, [], detail);
        if (LoggedOutMarkers.Any(marker => combined.Contains(marker, StringComparison.OrdinalIgnoreCase)))
            return new UsageCommandResult(UsageCommandOutcome.LoggedOut, exitCode, duration, [], detail);
        if (exitCode != 0 || text is null)
            return new UsageCommandResult(UsageCommandOutcome.Failed, exitCode, duration, [], detail);

        var windows = UsageTextParser.Parse(text, DateTimeOffset.Now);
        if (windows.Count > 0)
            return new UsageCommandResult(UsageCommandOutcome.Ok, exitCode, duration, windows, detail);

        var outcome = text.Contains("subscription", StringComparison.OrdinalIgnoreCase)
            || text.Contains("overages", StringComparison.OrdinalIgnoreCase)
            ? UsageCommandOutcome.Unavailable
            : UsageCommandOutcome.NoSubscription;
        return new UsageCommandResult(outcome, exitCode, duration, [], detail);
    }

    private static string? FirstLine(string? text) =>
        text?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
}
