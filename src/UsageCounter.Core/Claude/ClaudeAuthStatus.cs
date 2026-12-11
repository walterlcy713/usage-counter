using System.Diagnostics;
using System.Text.Json;
using UsageCounter.Core.Settings;

namespace UsageCounter.Core.Claude;

public enum AuthState { SignedIn, SignedOut, Unknown }

/// <summary>
/// Runs <c>claude auth status</c>: local, no network request, prints <c>{"loggedIn": …}</c> as JSON.
/// The safety pre-check and post-check around every <c>/usage</c> spawn (decision 020). Never reads tokens.
/// </summary>
public static class ClaudeAuthStatus
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);

    public static async Task<AuthState> CheckAsync(string cliPath, string? configDirOverride, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(cliPath)
        {
            WorkingDirectory = AppPaths.ClaudeProbeCwd,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in (string[])["auth", "status", "--json"])
            startInfo.ArgumentList.Add(arg);
        ClaudeUsageCommand.BuildEnvironment(startInfo.Environment, configDirOverride);

        Process? process;
        try
        {
            Directory.CreateDirectory(AppPaths.ClaudeProbeCwd);
            cancellationToken.ThrowIfCancellationRequested();
            process = Process.Start(startInfo);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return AuthState.Unknown;
        }
        if (process is null)
            return AuthState.Unknown;

        using (process)
        {
            process.StandardInput.Close();
            // Like the /usage spawn, a started CLI is not killed on cancel, only on its own timeout.
            var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
            var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);
            using var timeoutSource = new CancellationTokenSource(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return Parse(null, "");
            }
            await stderrTask;
            return Parse(process.ExitCode, await stdoutTask);
        }
    }

    /// <summary>
    /// <c>loggedIn: false</c> is SignedOut whatever the exit code (the CLI exits 1 when signed out).
    /// <c>loggedIn: true</c> counts only with exit code 0. A timeout (null exit code) or anything
    /// unparseable is Unknown.
    /// </summary>
    public static AuthState Parse(int? exitCode, string stdout)
    {
        if (exitCode is null)
            return AuthState.Unknown;
        try
        {
            using var doc = JsonDocument.Parse(stdout);
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("loggedIn", out var loggedIn))
                return AuthState.Unknown;
            return loggedIn.ValueKind switch
            {
                JsonValueKind.False => AuthState.SignedOut,
                JsonValueKind.True when exitCode == 0 => AuthState.SignedIn,
                _ => AuthState.Unknown,
            };
        }
        catch (JsonException)
        {
            return AuthState.Unknown;
        }
    }
}
