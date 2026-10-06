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

    /// <summary>The Card notice a poll leaves behind, or null when the poll clears any notice.</summary>
    public static string? NoticeKeyFor(PollDecision decision, UsageCommandOutcome? outcome) => (decision, outcome) switch
    {
        (PollDecision.CliSignedOut, _) => "ClaudeCliSignedOutNotice",
        (_, UsageCommandOutcome.CliNotFound) => "ClaudeCliNotFoundNotice",
        (_, UsageCommandOutcome.SignedOutDuringPoll) => "ClaudePollingAutoDisabled",
        _ => null,
    };
}
