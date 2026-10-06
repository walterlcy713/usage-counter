using System.Globalization;
using QuotaBot.App.Localization;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Presentation;

/// <summary>
/// One speech Bubble, shown 4 s, or 6 s when it has more than one line or a line longer than
/// <paramref name="LongLine"/> characters (42 in English, 22 in Chinese: the copy's one-line limits).
/// </summary>
public sealed record Bubble(IReadOnlyList<string> Lines, int LongLine = 42)
{
    public string Text => string.Join("\n", Lines);

    public TimeSpan Duration => TimeSpan.FromSeconds(Lines.Count > 1 || Lines.Any(l => l.Length > LongLine) ? 6 : 4);
}

/// <summary>
/// Picks what the Robot says (<c>docs/bubble-copy.md</c>): the hover status summary, the most important
/// event line, and idle chatter by Mood with a weekly reminder every third time. Pure: the clock and
/// <see cref="Random"/> are injected. <c>views</c> arguments are the shown Providers (Connected and visible),
/// the same set the Mood comes from.
/// </summary>
public sealed class BubbleEngine(Loc loc, Func<DateTimeOffset> clock, Random random)
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(60);

    private TimeSpan? _interval;
    private DateTimeOffset _nextIdle;
    private int _idleCount;
    private string? _lastIdleKey;

    /// <summary>Idle chatter interval; null is Off. Setting it restarts the countdown.</summary>
    public TimeSpan? Interval
    {
        get => _interval;
        set
        {
            if (value == _interval)
                return;
            _interval = value;
            if (value is { } v)
                _nextIdle = clock() + v;
        }
    }

    /// <summary><c>robot.bubbleIntervalMinutes</c> (0 = off), or the <c>--bubble-every-seconds</c> override.</summary>
    public static TimeSpan? IntervalFrom(int minutes, int? overrideSeconds) =>
        overrideSeconds is > 0 ? TimeSpan.FromSeconds(overrideSeconds.Value)
        : minutes > 0 ? TimeSpan.FromMinutes(minutes)
        : null;

    // ---------------- hover ----------------

    public Bubble Hover(IReadOnlyList<ProviderView> views)
    {
        var now = clock();
        var lines = new List<string>();
        foreach (var view in views)
        {
            if (view.StripWindow is not { } window)
                continue;
            var name = Name(view.Provider);
            var label = Format.WindowLabel(loc, window);
            lines.Add(window.IsReset ? loc.Format("BubbleHoverFresh", name, label)
                : window.ResetsAt is null ? loc.Format("BubbleHoverNoReset", name, label, Pct(window.UsedPercent))
                : loc.Format("BubbleHoverLine", name, label, Pct(window.UsedPercent), Format.CardReset(loc, window, now)));
        }
        foreach (var view in views)
        {
            if (view.Provider == Provider.Codex && now - view.ObservedAt > StaleAfter)
                lines.Add(loc.Format("BubbleHoverCodexStale", Format.Duration(loc, now - view.ObservedAt, compact: false)));
        }
        return lines.Count == 0 ? Make(loc["BubbleNoData"]) : new Bubble(lines, LongLine);
    }

    private int LongLine => loc.Language == "zh-Hant" ? 22 : 42;

    private Bubble Make(string line) => new([line], LongLine);

    // ---------------- polling reminder ----------------

    /// <summary>The Robot's reminder to turn on Claude usage polling (bubble-copy §4).</summary>
    /// <param name="claudeObservedAt">The Claude Snapshot's time; null when there is none.</param>
    public Bubble PollingHint(DateTimeOffset? claudeObservedAt) => claudeObservedAt is { } observed
        ? Make(loc.Format("BubblePollingHint", Format.Duration(loc, clock() - observed, compact: false)))
        : Make(loc["ClaudeNoDataNotice"]);

    // ---------------- events ----------------

    private static int Rank(UsageEvent e) => e switch
    {
        AlertCrossed => 0,
        ResetOccurred => 1,
        UsageStep => 2,
        Connected => 3,
        LoggedOut => 4,
        _ => 5,
    };

    /// <summary>The Bubble for the most important event of a batch (Alert &gt; Reset &gt; +10% &gt; Connected &gt; LoggedOut).</summary>
    /// <param name="shown">The shown Providers; events from other Providers make no Bubble.</param>
    public Bubble? ForEvents(IReadOnlyList<UsageEvent> events, IReadOnlyList<ProviderView> views, IReadOnlyCollection<Provider> shown)
    {
        foreach (var e in events.Where(e => shown.Contains(e.Provider)).OrderBy(Rank))
        {
            if (EventLine(e, views) is { } line)
                return Make(line);
        }
        return null;
    }

    /// <summary>The event's line; also the toast body for Alerts and Resets.</summary>
    public string? EventLine(UsageEvent e, IReadOnlyList<ProviderView> views)
    {
        var name = Name(e.Provider);
        return e switch
        {
            AlertCrossed a => loc.Format("BubbleAlert", name, Label(views, a.Provider, a.WindowId), a.ThresholdPercent),
            ResetOccurred r => loc.Format("BubbleReset", name, Label(views, r.Provider, r.WindowId)),
            UsageStep s => loc.Format("BubbleStep", name, Label(views, s.Provider, s.WindowId), s.StepPercent),
            Connected => loc.Format("BubbleConnected", name),
            LoggedOut => loc["BubbleLoggedOut"],
            _ => null,
        };
    }

    // ---------------- idle ----------------

    /// <summary>
    /// An idle Bubble when the interval has elapsed; null when Off, not yet due, or another Bubble is still
    /// visible (<paramref name="visibleUntil"/>): idle chatter never replaces a Bubble, it waits for it to end.
    /// </summary>
    public Bubble? IdleIfDue(Mood mood, IReadOnlyList<ProviderView> views, DateTimeOffset? visibleUntil = null)
    {
        var now = clock();
        if (_interval is not { } interval || now < _nextIdle || (visibleUntil is { } until && now < until))
            return null;
        _nextIdle = now + interval;
        return Idle(mood, views);
    }

    /// <summary>Picks the next idle line now; null when there is nothing sensible to say (no usable Window).</summary>
    public Bubble? Idle(Mood mood, IReadOnlyList<ProviderView> views)
    {
        if (mood == Mood.Sleep || views.Count == 0)
        {
            _idleCount++;
            return Make(loc["BubbleNoData"]);
        }
        if (Driver(views) is null)
            return null;
        _idleCount++;
        if (_idleCount % 3 == 0 && Weekly(views) is { } weekly)
            return Make(weekly);

        var candidates = Chatter(mood, views);
        if (candidates.Count == 0)
        {
            _idleCount--;
            return null;
        }
        var pool = candidates.Where(c => c.Key != _lastIdleKey).ToList();
        if (pool.Count == 0)
            pool = candidates;
        var (key, text) = pool[random.Next(pool.Count)];
        _lastIdleKey = key;
        return Make(text);
    }

    private List<(string Key, string Text)> Chatter(Mood mood, IReadOnlyList<ProviderView> views)
    {
        var now = clock();
        var lines = new List<(string, string)>();
        var driver = Driver(views);
        var other = driver is null ? null : views.FirstOrDefault(v => v.Provider != driver.Value.View.Provider);
        var otherUsed = other?.StripWindow?.UsedPercent;

        void Add(string key, params object[] args) => lines.Add((key, args.Length == 0 ? loc[key] : loc.Format(key, args)));

        switch (mood)
        {
            case Mood.Sweat:
                if (driver is var (dv, dw))
                {
                    Add("BubbleSweat1", Name(dv.Provider), Format.WindowLabel(loc, dw), Pct(dw.UsedPercent));
                    if (dw.ResetsAt is not null && !dw.IsReset)
                        Add("BubbleSweat2", Format.CardReset(loc, dw, now));
                }
                Add("BubbleSweat3");
                if (other is not null && otherUsed < 50)
                    Add("BubbleSweatOther", Name(other.Provider));
                break;
            case Mood.Panic:
                if (driver is var (pv, pw) && pw.ResetsAt is { } resetsAt && !pw.IsReset)
                {
                    Add("BubblePanic1", Pct(pw.UsedPercent), Format.CardReset(loc, pw, now));
                    Add("BubblePanic2", Format.ResetAt(loc, resetsAt.ToOffset(now.Offset)));
                }
                if (other is not null && otherUsed < 80)
                    Add("BubblePanicOther", Name(other.Provider));
                break;
        }
        if (mood == Mood.Chill)
        {
            if (driver is var (cv, cw))
                Add("BubbleChill1", Name(cv.Provider), Format.WindowLabel(loc, cw), Pct(cw.UsedPercent));
            Add("BubbleChill2");
            Add("BubbleChill3");
            Add("BubbleChill4");
        }
        return lines;
    }

    private string? Weekly(IReadOnlyList<ProviderView> views)
    {
        var best = views
            .SelectMany(v => v.Windows
                .Where(w => w.Kind == WindowKind.Week && w.Model is null && !w.IsReset && w.ResetsAt > clock())
                .Select(w => (View: v, Window: w)))
            .OrderByDescending(x => x.Window.UsedPercent)
            .FirstOrDefault();
        if (best.View is null)
            return null;
        var name = Name(best.View.Provider);
        if (best.Window.UsedPercent >= 70)
            return loc.Format("BubbleWeeklyPace", name, Pct(best.Window.UsedPercent));
        var resetAt = Format.ResetAt(loc, best.Window.ResetsAt!.Value.ToOffset(clock().Offset));
        return loc.Format("BubbleWeekly", name, Pct(best.Window.UsedPercent), resetAt);
    }

    /// <summary>The Provider and Window behind the Mood: the highest general 5-hour Usage (else the Strip Window).</summary>
    private static (ProviderView View, WindowView Window)? Driver(IReadOnlyList<ProviderView> views)
    {
        var pick = views
            .Select(v => (View: v, Window: v.Windows.FirstOrDefault(w => w.Kind == WindowKind.FiveHour && w.Model is null) ?? v.StripWindow))
            .Where(x => x.Window is not null)
            .OrderByDescending(x => x.Window!.UsedPercent)
            .FirstOrDefault();
        return pick.View is null ? null : (pick.View, pick.Window!);
    }

    /// <summary>Always a formatted Window label, never a raw id (a Window missing from the views is classified from its id).</summary>
    private string Label(IReadOnlyList<ProviderView> views, Provider provider, string windowId)
    {
        var window = views.FirstOrDefault(v => v.Provider == provider)?.Windows.FirstOrDefault(w => w.Id == windowId);
        if (window is not null)
            return Format.WindowLabel(loc, window);
        if (windowId == "five_hour")
            return loc["Label5h"];
        if (windowId.StartsWith("seven_day", StringComparison.Ordinal))
        {
            var model = windowId.Length > "seven_day_".Length ? windowId["seven_day_".Length..] : null;
            return model is null ? loc["LabelWeek"] : $"{loc["LabelWeek"]} · {char.ToUpperInvariant(model[0])}{model[1..]}";
        }
        return loc["LabelWindow"];
    }

    private string Name(Provider provider) => loc[provider == Provider.ClaudeCode ? "ProviderClaude" : "ProviderCodex"];

    private static string Pct(double used) => Math.Round(used).ToString("0", CultureInfo.InvariantCulture);
}
