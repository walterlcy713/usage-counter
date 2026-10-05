using System.Windows.Media;
using QuotaBot.App.Localization;
using QuotaBot.Core.Settings;
using QuotaBot.Core.Tracking;
using QuotaBot.Core.Usage;

namespace QuotaBot.App.Presentation;

public enum RingLevel { Ok, Warn, Hot }

public static class Palette
{
    public static readonly Color Ok = Color.FromRgb(0x4C, 0xC3, 0x8A);
    public static readonly Color Warn = Color.FromRgb(0xF0, 0xB4, 0x29);
    public static readonly Color Hot = Color.FromRgb(0xEF, 0x53, 0x50);
    public static readonly Color Muted = Color.FromRgb(0x8A, 0x8F, 0x98);

    public static readonly SolidColorBrush OkBrush = Frozen(Ok);
    public static readonly SolidColorBrush WarnBrush = Frozen(Warn);
    public static readonly SolidColorBrush HotBrush = Frozen(Hot);
    public static readonly SolidColorBrush MutedBrush = Frozen(Muted);

    public static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>One ring: a Window's Usage, label and time to Reset.</summary>
public sealed record RingVm(double Percent, RingLevel Level, string PercentText, string Label, string ResetText, bool IsReset)
{
    public Brush Brush => Level switch
    {
        RingLevel.Hot => Palette.HotBrush,
        RingLevel.Warn => Palette.WarnBrush,
        _ => Palette.OkBrush,
    };

    public static RingLevel LevelOf(double used) => used >= 80 ? RingLevel.Hot : used >= 50 ? RingLevel.Warn : RingLevel.Ok;

    internal static RingVm From(WindowView window, string label, string resetText) => new(
        window.UsedPercent,
        LevelOf(window.UsedPercent),
        $"{Math.Round(window.UsedPercent, MidpointRounding.AwayFromZero):0}%",
        label,
        resetText,
        window.IsReset);
}

public sealed record ProviderVm(
    string Name,
    bool Stale,
    string StaleTip,
    string AgeText,
    bool LoggedOut,
    string LoggedOutText,
    RingVm? Strip,
    IReadOnlyList<RingVm> Windows)
{
    /// <summary>Claude Code then Codex, keeping those visible in settings and Connected.</summary>
    public static IReadOnlyList<Provider> Shown(AppSettings settings, Func<Provider, bool> connected)
    {
        var shown = new List<Provider>();
        if (settings.Providers.ClaudeCode.Visible && connected(Provider.ClaudeCode))
            shown.Add(Provider.ClaudeCode);
        if (settings.Providers.Codex.Visible && connected(Provider.Codex))
            shown.Add(Provider.Codex);
        return shown;
    }

    public bool HasStrip => Strip is not null;

    /// <summary>Strip line 1; empty for a notice-only block.</summary>
    public string StripPercentText => Strip?.PercentText ?? "";

    /// <summary>The space between "NN%" and the name; empty for a notice-only block so the name lines up.</summary>
    public string StripGap => Strip is null ? "" : " ";

    /// <summary>Strip line 2: time to Reset, or "/login" for a notice-only block.</summary>
    public string StripLine2 => Strip?.ResetText ?? "/login";

    /// <param name="noticeOnly">
    /// Providers that are Connected but logged out with no Snapshot yet: they get a header-and-notice
    /// block with no rings. Ignored for a Provider that has a view.
    /// </param>
    public static IReadOnlyList<ProviderVm> Build(Loc loc, IReadOnlyList<ProviderView> views, DateTimeOffset now,
        IReadOnlyList<Provider>? noticeOnly = null)
    {
        var byProvider = views.ToDictionary(v => v.Provider);
        var order = new[] { Provider.ClaudeCode, Provider.Codex };
        var result = new List<ProviderVm>();
        foreach (var provider in order)
        {
            if (byProvider.TryGetValue(provider, out var view))
                result.Add(FromView(loc, view, now));
            else if (noticeOnly?.Contains(provider) == true)
                result.Add(new ProviderVm(NameOf(loc, provider), false, loc["StaleTip"], "", true, loc["LoggedOutNotice"], null, []));
        }
        return result;
    }

    private static string NameOf(Loc loc, Provider provider) =>
        loc[provider == Provider.ClaudeCode ? "ProviderClaude" : "ProviderCodex"];

    private static ProviderVm FromView(Loc loc, ProviderView view, DateTimeOffset now) => new(
        NameOf(loc, view.Provider),
        view.ShowStaleMarker,
        loc["StaleTip"],
        Format.Age(loc, now - view.ObservedAt),
        view.LoggedOut,
        loc["LoggedOutNotice"],
        view.StripWindow is { } strip ? RingVm.From(strip, Format.WindowLabel(loc, strip), Format.StripReset(loc, strip, now)) : null,
        view.Windows.Select(w => RingVm.From(w, Format.WindowLabel(loc, w), Format.CardReset(loc, w, now))).ToList());
}
