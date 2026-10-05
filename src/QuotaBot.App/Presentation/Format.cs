using QuotaBot.App.Localization;
using QuotaBot.Core.Tracking;

namespace QuotaBot.App.Presentation;

/// <summary>Text for durations, Window labels and ages (spec §4.2), in the current language.</summary>
public static class Format
{
    public static string Duration(Loc loc, TimeSpan span, bool compact)
    {
        if (span <= TimeSpan.Zero)
            return loc["Reset"];

        var prefix = compact ? "CDur" : "Dur";
        var days = (int)span.TotalDays;
        if (days >= 1)
            return span.Hours == 0 ? loc.Format(prefix + "D", days) : loc.Format(prefix + "DH", days, span.Hours);
        if (span.Hours >= 1)
            return loc.Format(prefix + "HM", span.Hours, span.Minutes);
        return loc.Format(prefix + "M", span.Minutes);
    }

    public static string WindowLabel(Loc loc, WindowView window)
    {
        var label = window.Kind switch
        {
            WindowKind.FiveHour => loc["Label5h"],
            WindowKind.Week => loc["LabelWeek"],
            _ => LengthLabel(loc, window.LengthMinutes ?? 0),
        };
        return window.Model is null ? label : $"{label} · {window.Model}";
    }

    /// <summary>Strip text: compact time to Reset, prefixed with the length for non-5-hour Windows.</summary>
    public static string StripReset(Loc loc, WindowView window, DateTimeOffset now)
    {
        if (window.IsReset || window.ResetsAt is null)
            return loc["Reset"];
        var duration = Duration(loc, window.ResetsAt.Value - now, compact: true);
        if (window.Kind == WindowKind.FiveHour)
            return duration;
        var length = window.Kind == WindowKind.Week ? 10080 : window.LengthMinutes ?? 0;
        return $"{LengthLabel(loc, length)} · {duration}";
    }

    public static string CardReset(Loc loc, WindowView window, DateTimeOffset now) =>
        window.IsReset || window.ResetsAt is null ? loc["Reset"] : Duration(loc, window.ResetsAt.Value - now, compact: false);

    public static string Age(Loc loc, TimeSpan age) =>
        age < TimeSpan.FromMinutes(1) ? loc["JustNow"] : loc.Format("UpdatedAgo", Duration(loc, age, compact: false));

    private static string LengthLabel(Loc loc, int lengthMinutes) =>
        lengthMinutes >= 1440
            ? loc.Format("LabelDays", (int)Math.Round(lengthMinutes / 1440.0))
            : loc.Format("LabelHours", (int)Math.Round(lengthMinutes / 60.0));
}
