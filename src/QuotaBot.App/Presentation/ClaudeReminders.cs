using QuotaBot.Core.Settings;

namespace QuotaBot.App.Presentation;

/// <summary>
/// The reminders to turn on Claude usage polling (spec §3.2, decision 020). They apply only while polling is
/// off and the Claude Snapshot is older than 60 minutes or missing. The Robot hint is rate-limited to once per
/// 24 h and the first-run intro to once ever, both persisted in <c>hints</c> through <paramref name="update"/>.
/// </summary>
public sealed class ClaudeReminders(Func<AppSettings> settings, Action<Action<AppSettings>> update, Func<DateTimeOffset> clock)
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan RobotHintEvery = TimeSpan.FromHours(24);

    /// <param name="claudeObservedAt">When the shown Claude Snapshot was observed; null when there is none.</param>
    public bool Active(DateTimeOffset? claudeObservedAt) =>
        !settings().Providers.ClaudeCode.Polling
        && (claudeObservedAt is not { } observed || clock() - observed > StaleAfter);

    /// <summary>True (and persisted) when the Robot should say the reminder now.</summary>
    public bool TryTakeRobotHint(DateTimeOffset? claudeObservedAt)
    {
        if (!Active(claudeObservedAt))
            return false;
        var now = clock();
        if (settings().Hints.LastPollingHintAt is { } last && now - last < RobotHintEvery)
            return false;
        update(s => s.Hints.LastPollingHintAt = now);
        return true;
    }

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
