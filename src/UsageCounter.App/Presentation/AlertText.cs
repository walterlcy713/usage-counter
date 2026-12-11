using UsageCounter.App.Localization;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Presentation;

/// <summary>Formats tracker events into Windows toast notification text.</summary>
public static class AlertText
{
    public static string? EventLine(Loc loc, UsageEvent e, IReadOnlyList<ProviderView> views)
    {
        var name = ProviderVm.NameOf(loc, e.Provider);
        return e switch
        {
            AlertCrossed a => loc.Format("BubbleAlert", name, Label(loc, views, a.Provider, a.WindowId), a.ThresholdPercent),
            ResetOccurred r => loc.Format("BubbleReset", name, Label(loc, views, r.Provider, r.WindowId)),
            _ => null,
        };
    }

    private static string Label(Loc loc, IReadOnlyList<ProviderView> views, Provider provider, string windowId)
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
}
