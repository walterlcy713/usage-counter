using UsageCounter.App.Localization;
using UsageCounter.Core.Claude;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Services;

/// <summary>Turning Claude usage polling on shows the consent dialog only when no consent is recorded; turning it off is immediate.</summary>
public static class PollingConsent
{
    /// <summary>
    /// The dialog is shown only when no consent is recorded: first use, or after an auto-disable cleared it.
    /// Turning polling off from the tray keeps the consent, so turning it on again needs no dialog.
    /// </summary>
    public static bool NeedsDialog(AppSettings settings) => settings.Providers.ClaudeCode.PollingConsentAt is null;

    /// <summary>Turning polling on (tray or Card link): the dialog when <see cref="NeedsDialog"/>, else at once.</summary>
    /// <param name="showDialog">Shows the consent dialog; true for "Turn on".</param>
    /// <returns>True when the dialog was shown.</returns>
    public static bool RequestOn(AppSettings settings, Action<Action<AppSettings>> update, Func<bool> showDialog, DateTimeOffset now)
    {
        if (!NeedsDialog(settings))
        {
            update(s => s.Providers.ClaudeCode.Polling = true);
            return false;
        }
        Apply(showDialog(), update, now);
        return true;
    }

    /// <param name="accepted">The dialog's result: only "Turn on" enables polling and records the consent.</param>
    public static void Apply(bool accepted, Action<Action<AppSettings>> update, DateTimeOffset now)
    {
        if (!accepted)
            return;
        update(s =>
        {
            s.Providers.ClaudeCode.Polling = true;
            s.Providers.ClaudeCode.PollingConsentAt = now;
        });
    }

    /// <summary>Consent paragraph 1, with the configured poll interval.</summary>
    public static string Body1(Loc loc, int minutes) => loc.Format("ConsentBody1", minutes);

    public static void TurnOff(Action<Action<AppSettings>> update) =>
        update(s => s.Providers.ClaudeCode.Polling = false);
}

/// <summary>The safety rules around Claude usage polling (decision 020): notices and the auto-disable.</summary>
public static class ClaudePollingSafety
{
    /// <summary>
    /// The CLI went from signed in to signed out during a poll: polling off, consent cleared, and a toast
    /// whatever <c>alerts.toast</c> says, because this is a safety notice.
    /// </summary>
    public static void AutoDisable(Action<Action<AppSettings>> update, IToastSink toast, Loc loc)
    {
        update(s =>
        {
            s.Providers.ClaudeCode.Polling = false;
            s.Providers.ClaudeCode.PollingConsentAt = null;
        });
        toast.Show(loc["ClaudePollingAutoDisabled"]);
    }

    /// <summary>Polling runs only when it is on and the consent dialog was accepted.</summary>
    public static bool PollingAllowed(ClaudeCodeSettings claude) => claude.Polling && claude.PollingConsentAt is not null;

    /// <summary>
    /// The safety part of handling a poll report, which runs even after the loop was cancelled or
    /// reconfigured: a sign-out during the poll always auto-disables polling (B1).
    /// </summary>
    /// <returns>True when the rest of the report should be applied (only while not cancelled).</returns>
    public static bool HandleSafety(PollReport report, bool cancelled, Action<Action<AppSettings>> update, IToastSink toast,
        Loc loc, Action<string> logError)
    {
        if (report.Command?.Outcome == UsageCommandOutcome.SignedOutDuringPoll)
        {
            logError($"claude CLI was signed out during a /usage poll (auth status {report.AuthBefore?.ToString() ?? "-"} -> {report.AuthAfter?.ToString() ?? "-"}; " +
                $"{report.Command.Detail}); Claude usage polling turned off and consent cleared");
            AutoDisable(update, toast, loc);
        }
        return !cancelled;
    }

    /// <summary>
    /// Startup: a <c>claude-spawn-inflight</c> marker means the App exited between a spawn and its post-check.
    /// Redo the post-check once (<c>claude auth status</c> is local): signed out is handled like a sign-out during
    /// the poll; signed in clears the marker; unknown keeps it and blocks polling for this session.
    /// </summary>
    /// <returns>False when polling must not run this session.</returns>
    public static async Task<bool> CheckInflightMarkerAsync(string markerPath, Func<CancellationToken, Task<AuthState>> checkAuth,
        Action<Action<AppSettings>> update, IToastSink toast, Loc loc, Action<string> logError, Action<string> logWarn)
    {
        if (!ClaudeSpawnMarker.Exists(markerPath))
            return true;

        AuthState auth;
        try
        {
            auth = await checkAuth(CancellationToken.None);
        }
        catch (Exception)
        {
            auth = AuthState.Unknown;
        }

        switch (auth)
        {
            case AuthState.SignedOut:
                var report = new PollReport(PollDecision.RanCommand, null,
                    new UsageCommandResult(UsageCommandOutcome.SignedOutDuringPoll, null, TimeSpan.Zero, [],
                        "found claude-spawn-inflight at startup: the last /usage spawn had no post-check"),
                    null, null, AuthState.SignedOut);
                HandleSafety(report, cancelled: false, update, toast, loc, logError);
                ClaudeSpawnMarker.Delete(markerPath);
                return true;
            case AuthState.SignedIn:
                ClaudeSpawnMarker.Delete(markerPath);
                return true;
            default:
                logWarn("claude-spawn-inflight found at startup but claude auth status gave no answer; " +
                    "marker kept and Claude usage polling not started this session");
                return false;
        }
    }

    /// <summary>The Card notice a poll leaves behind, or null when the poll clears any notice.</summary>
    public static string? NoticeKeyFor(PollDecision decision, UsageCommandOutcome? outcome) => (decision, outcome) switch
    {
        (_, UsageCommandOutcome.SignedOutDuringPoll) => "ClaudePollingAutoDisabled",
        (PollDecision.CliSignedOut, _) => "ClaudeCliSignedOutNotice",
        (_, UsageCommandOutcome.CliNotFound) => "ClaudeCliNotFoundNotice",
        _ => null,
    };
}
