using QuotaBot.App.Localization;
using QuotaBot.Core.Claude;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Services;

/// <summary>Turning Claude usage polling on goes through the consent dialog; turning it off is immediate.</summary>
public static class PollingConsent
{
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
            logError($"claude CLI was signed out during a /usage poll (auth status {report.AuthBefore} -> {report.AuthAfter}; " +
                $"{report.Command.Detail}); Claude usage polling turned off and consent cleared");
            AutoDisable(update, toast, loc);
        }
        return !cancelled;
    }

    /// <summary>The Card notice a poll leaves behind, or null when the poll clears any notice.</summary>
    public static string? NoticeKeyFor(PollDecision decision, UsageCommandOutcome? outcome) => (decision, outcome) switch
    {
        (PollDecision.CliSignedOut, _) => "ClaudeCliSignedOutNotice",
        (_, UsageCommandOutcome.CliNotFound) => "ClaudeCliNotFoundNotice",
        (_, UsageCommandOutcome.SignedOutDuringPoll) => "ClaudePollingAutoDisabled",
        _ => null,
    };
}
