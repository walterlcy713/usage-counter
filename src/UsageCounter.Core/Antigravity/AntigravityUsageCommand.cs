using System.Diagnostics;
using System.Text.Json;
using UsageCounter.Core.Usage;

namespace UsageCounter.Core.Antigravity;

public enum AntigravityCommandOutcome
{
    Ok,
    LoggedOut,
    CliNotFound,
    Timeout,
    Failed,
}

public sealed record AntigravityCommandResult(
    AntigravityCommandOutcome Outcome,
    int? ExitCode,
    TimeSpan Duration,
    IReadOnlyList<Snapshot> Snapshots,
    string? Detail);

/// <summary>
/// Runs <c>agy usage --json</c> — a built-in CLI subcommand that returns quota pools without starting a model turn.
/// </summary>
public sealed class AntigravityUsageCommand(TimeSpan timeout, string? cliPathOverride = null)
{
    private static readonly string[] LoggedOutMarkers =
        ["not logged in", "please log in", "sign in", "unauthenticated", "unauthorized", "login required"];

    public async Task<AntigravityCommandResult> RunAsync(DateTimeOffset observedAt, CancellationToken cancellationToken)
    {
        var cli = AntigravityPaths.FindCli(cliPathOverride);
        if (cli is null)
            return new AntigravityCommandResult(AntigravityCommandOutcome.CliNotFound, null, TimeSpan.Zero, [], null);

        var startInfo = new ProcessStartInfo(cli)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add("usage");
        startInfo.ArgumentList.Add("--json");
        AntigravityChildEnvironment.Sanitize(startInfo.Environment);

        cancellationToken.ThrowIfCancellationRequested();
        var stopwatch = Stopwatch.StartNew();
        using var process = Process.Start(startInfo)!;
        process.StandardInput.Close();
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            return new AntigravityCommandResult(AntigravityCommandOutcome.Timeout, null, stopwatch.Elapsed, [], null);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            throw;
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        return Classify(process.ExitCode, stopwatch.Elapsed, stdout, stderr, observedAt);
    }

    internal static AntigravityCommandResult Classify(int exitCode, TimeSpan duration, string stdout, string stderr, DateTimeOffset observedAt)
    {
        var combined = $"{stdout}\n{stderr}";
        var detail = FirstLine(stderr) ?? FirstLine(stdout);

        if (LoggedOutMarkers.Any(m => combined.Contains(m, StringComparison.OrdinalIgnoreCase)))
            return new AntigravityCommandResult(AntigravityCommandOutcome.LoggedOut, exitCode, duration, [], detail);

        if (exitCode != 0)
            return new AntigravityCommandResult(AntigravityCommandOutcome.Failed, exitCode, duration, [], detail);

        try
        {
            var snapshots = AntigravityUsageParser.Parse(stdout, observedAt);
            return snapshots.Count > 0
                ? new AntigravityCommandResult(AntigravityCommandOutcome.Ok, exitCode, duration, snapshots, null)
                : new AntigravityCommandResult(AntigravityCommandOutcome.Failed, exitCode, duration, [], detail ?? "no quota groups in output");
        }
        catch (JsonException e)
        {
            return new AntigravityCommandResult(AntigravityCommandOutcome.Failed, exitCode, duration, [], e.Message);
        }
    }

    private static string? FirstLine(string? text) =>
        text?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
}
