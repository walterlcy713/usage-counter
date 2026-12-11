using System.Windows.Media;
using UsageCounter.App.Localization;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Presentation;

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
    /// <summary>Links (the detail bar's "Turn on polling"): readable on both the dark and the light panel.</summary>
    public static readonly SolidColorBrush LinkBrush = Frozen(Color.FromRgb(0x4A, 0x9E, 0xE8));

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

/// <summary>Claude state the tracker does not know (decision 020).</summary>
/// <param name="Shown">Claude Code is Connected and visible.</param>
/// <param name="Remind">The polling reminder is active (<see cref="ClaudeReminders.Active"/>).</param>
/// <param name="NoticeKey">A polling notice (CLI signed out, CLI not found, auto-disabled), or null.</param>
public sealed record ClaudeExtras(bool Shown, bool Remind, string? NoticeKey);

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
    /// <summary>Providers in display order, keeping those visible in settings and Connected.</summary>
    public static IReadOnlyList<Provider> Shown(AppSettings settings, Func<Provider, bool> connected)
    {
        var shown = new List<Provider>();
        if (settings.Providers.ClaudeCode.Visible && connected(Provider.ClaudeCode))
            shown.Add(Provider.ClaudeCode);
        if (settings.Providers.Codex.Visible && connected(Provider.Codex))
            shown.Add(Provider.Codex);
        if (settings.Providers.AntigravityGemini.Visible && connected(Provider.AntigravityGemini))
            shown.Add(Provider.AntigravityGemini);
        if (settings.Providers.AntigravityClaude.Visible && connected(Provider.AntigravityClaude))
            shown.Add(Provider.AntigravityClaude);
        return shown;
    }

    /// <summary>Longer display name for the hover detail bar; falls back to <see cref="Name"/> when identical.</summary>
    public string CardName { get; init; } = Name;

    /// <summary>Inner concentric ring (general weekly Window when distinct from the outer ring).</summary>
    public RingVm? InnerRing { get; init; }

    /// <summary>Compact two-window reset line shown below the percentages in the strip pill.</summary>
    public string CompactResetLine { get; init; } = "";

    /// <summary>All windows formatted for the hover detail bar, including per-model sub-windows (e.g. Sonnet).</summary>
    public string DetailWindowsSummary { get; init; } = "";

    public bool HasStrip => Strip is not null;
    public bool HasInnerRing => InnerRing is not null;
    public double OuterPercent => Strip?.Percent ?? 0;
    public Brush OuterBrush => Strip?.Brush ?? Palette.MutedBrush;
    public double InnerPercent => InnerRing?.Percent ?? 0;
    public Brush InnerBrush => InnerRing?.Brush ?? Palette.MutedBrush;
    public string InnerPercentText => InnerRing?.PercentText ?? "";
    public string SlashText => HasInnerRing ? "/" : "";

    /// <summary>The Claude polling hint line and ⏳ tooltip; empty when there is none.</summary>
    public string Hint { get; init; } = "";

    /// <summary>The clickable "Turn on polling" text after the hint; empty when the hint has no link.</summary>
    public string HintLink { get; init; } = "";

    public bool HasHint => Hint.Length > 0;
    public bool HasHintLink => HintLink.Length > 0;

    /// <summary>The Strip ⏳ marker: either a Codex stale marker or a Claude polling hint.</summary>
    public bool HasStripHint => (HasHint && HasStrip) || Stale || LoggedOut;

    /// <summary>Tooltip for the ⏳ marker in the strip pill.</summary>
    public string StripHintTip => LoggedOut ? LoggedOutText : Stale ? StaleTip : Hint;

    /// <summary>Strip line 2 of a notice-only block.</summary>
    public string StripNotice { get; init; } = "/login";

    /// <summary>Strip line 1; empty for a notice-only block.</summary>
    public string StripPercentText => Strip?.PercentText ?? "";

    /// <summary>The space between percentages and the name; empty for a notice-only block so the name lines up.</summary>
    public string StripGap => Strip is null ? "" : " ";

    /// <summary>Strip line 2: compact reset summary, or notice for a notice-only block.</summary>
    public string StripLine2 => Strip is null ? StripNotice : CompactResetLine;

    /// <summary>Status or notice text shown in the hover detail bar.</summary>
    public string DetailStatus => LoggedOut ? LoggedOutText : Stale ? StaleTip : Hint;
    public bool HasDetailStatus => DetailStatus.Length > 0;
    public bool HasDetailWindows => DetailWindowsSummary.Length > 0;
    public bool HasAgeText => AgeText.Length > 0;

    public static IReadOnlyList<ProviderVm> Build(Loc loc, IReadOnlyList<ProviderView> views, DateTimeOffset now,
        IReadOnlyList<Provider>? noticeOnly = null, ClaudeExtras? claude = null)
    {
        var byProvider = views.ToDictionary(v => v.Provider);
        var order = new[] { Provider.ClaudeCode, Provider.Codex, Provider.AntigravityGemini, Provider.AntigravityClaude };
        var result = new List<ProviderVm>();
        foreach (var provider in order)
        {
            ProviderVm? vm = null;
            if (byProvider.TryGetValue(provider, out var view))
                vm = FromView(loc, view, now);
            else if (noticeOnly?.Contains(provider) == true)
                vm = new ProviderVm(NameOf(loc, provider), false, loc["StaleTip"], "", true, loc["LoggedOutNotice"], null, [])
                {
                    CardName = CardNameOf(loc, provider),
                };
            else if (provider == Provider.ClaudeCode && claude is { Shown: true })
                vm = new ProviderVm(NameOf(loc, provider), false, loc["StaleTip"], "", false, "", null, [])
                {
                    CardName = CardNameOf(loc, provider),
                    StripNotice = "/usage",
                };

            if (vm is not null && provider == Provider.ClaudeCode && claude is not null)
                vm = WithClaudeExtras(loc, vm, claude);
            if (vm is not null)
                result.Add(vm);
        }
        return result;
    }

    private static ProviderVm WithClaudeExtras(Loc loc, ProviderVm vm, ClaudeExtras claude)
    {
        if (claude.NoticeKey is { } notice && !vm.LoggedOut)
            vm = vm with { LoggedOut = true, LoggedOutText = loc[notice] };
        if (vm.Strip is null && !vm.LoggedOut)
            vm = vm with { Hint = loc[claude.Remind ? "ClaudeNoDataNotice" : "ClaudeWaitingNotice"] };
        else if (claude.Remind && vm.Strip is not null)
            vm = vm with { Hint = loc["ClaudeStaleHint"] };
        if (claude.Remind && vm.HasHint)
            vm = vm with { HintLink = loc["PollingLink"] };
        return vm;
    }

    public static string NameOf(Loc loc, Provider provider) => provider switch
    {
        Provider.ClaudeCode => loc["ProviderClaude"],
        Provider.Codex => loc["ProviderCodex"],
        Provider.AntigravityGemini => loc["ProviderAgyGemini"],
        Provider.AntigravityClaude => loc["ProviderAgyClaude"],
        _ => provider.ToString(),
    };

    private static string CardNameOf(Loc loc, Provider provider) => provider switch
    {
        Provider.AntigravityGemini => loc["ProviderAntigravityGemini"],
        Provider.AntigravityClaude => loc["ProviderAntigravityClaude"],
        _ => NameOf(loc, provider),
    };

    private static ProviderVm FromView(Loc loc, ProviderView view, DateTimeOffset now)
    {
        var strip = view.StripWindow is { } sw
            ? RingVm.From(sw, Format.WindowLabel(loc, sw), Format.StripReset(loc, sw, now))
            : null;

        var weekView = view.Windows.FirstOrDefault(w => w.Kind == WindowKind.Week && w.Model is null && w.Id != view.StripWindow?.Id);
        var inner = weekView is not null
            ? RingVm.From(weekView, Format.WindowLabel(loc, weekView), Format.CardReset(loc, weekView, now))
            : null;

        var windows = view.Windows
            .Select(w => RingVm.From(w, Format.WindowLabel(loc, w), Format.CardReset(loc, w, now)))
            .ToList();

        var compactReset = "";
        if (strip is not null)
        {
            if (weekView is not null)
            {
                var weekCompact = weekView.IsReset ? loc["Reset"]
                    : weekView.ResetsAt is null ? "—"
                    : Format.Duration(loc, weekView.ResetsAt.Value - now, compact: true);
                compactReset = $"{strip.ResetText} · {loc["LabelWeekShort"]} {weekCompact}";
            }
            else
            {
                compactReset = strip.ResetText;
            }
        }

        var detailWindows = string.Join(" · ", windows.Select(w => $"{w.Label} {w.PercentText} ({w.ResetText})"));

        return new ProviderVm(
            NameOf(loc, view.Provider),
            view.ShowStaleMarker,
            loc["StaleTip"],
            Format.Age(loc, now - view.ObservedAt),
            view.LoggedOut,
            loc["LoggedOutNotice"],
            strip,
            windows)
        {
            CardName = CardNameOf(loc, view.Provider),
            InnerRing = inner,
            CompactResetLine = compactReset,
            DetailWindowsSummary = detailWindows,
        };
    }
}
