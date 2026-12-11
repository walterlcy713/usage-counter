using UsageCounter.Core.Settings;

namespace UsageCounter.App.Presentation;

/// <summary>
/// The reminders to turn on Claude usage polling (spec §3.2, decision 020). They apply only while polling is
/// off and the Claude Snapshot is older than 60 minutes or missing. The first-run intro is persisted in <c>hints</c>.
/// </summary>
public sealed class ClaudeReminders(Func<AppSettings> settings, Action<Action<AppSettings>> update, Func<DateTimeOffset> clock)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(60);

    /// <param name="claudeObservedAt">When the shown Claude Snapshot was observed; null when there is none.</param>
    public bool Active(DateTimeOffset? claudeObservedAt) =>
        !settings().Providers.ClaudeCode.Polling
        && (claudeObservedAt is not { } observed || clock() - observed > StaleAfter);

    /// <summary>
    /// True (and persisted) the first time Claude is Connected while the reminder is active: the one-time
    /// intro balloon. With a fresh cache or polling on it waits.
    /// </summary>
    public bool TryTakeIntro(bool claudeConnected, DateTimeOffset? claudeObservedAt)
    {
        if (!claudeConnected || settings().Hints.PollingIntroShown || !Active(claudeObservedAt))
            return false;
        update(s => s.Hints.PollingIntroShown = true);
        return true;
    }
}
