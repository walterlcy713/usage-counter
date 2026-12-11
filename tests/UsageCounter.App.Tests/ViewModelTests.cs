using UsageCounter.App.Localization;
using UsageCounter.App.Presentation;
using UsageCounter.Core.Settings;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Tests;

public sealed class ViewModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));
    private static readonly Loc En = MakeLoc();

    private static Loc MakeLoc()
    {
        var loc = new Loc();
        loc.SetLanguage("en");
        return loc;
    }

    [Theory]
    [InlineData(49.9, RingLevel.Ok)]
    [InlineData(50, RingLevel.Warn)]
    [InlineData(79.9, RingLevel.Warn)]
    [InlineData(80, RingLevel.Hot)]
    [InlineData(0, RingLevel.Ok)]
    public void Ring_level_thresholds(double used, RingLevel expected) =>
        Assert.Equal(expected, RingVm.LevelOf(used));

    [Fact]
    public void Maps_tracker_views_with_reset_stale_and_strip_prefix()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now.AddMinutes(-4), SnapshotSource.ClaudeUsageCache,
            [new Window("five_hour", 70, Now.AddMinutes(-12), 300), new Window("seven_day", 52, Now.AddDays(3), 10080)]), Now);
        tracker.Apply(new Snapshot(Provider.Codex, Now.AddMinutes(-75), SnapshotSource.CodexRollout,
            [new Window("seven_day", 23, Now.AddDays(5).AddHours(2), 10080)]), Now);

        var vms = ProviderVm.Build(En, tracker.Views(Now, [Provider.ClaudeCode, Provider.Codex]), Now);

        Assert.Equal(["Claude", "Codex"], vms.Select(v => v.Name));
        var claude = vms[0];
        Assert.True(claude.Strip!.IsReset);
        Assert.Equal("0%", claude.Strip.PercentText);
        Assert.Equal("reset", claude.Strip.ResetText);
        Assert.Equal(RingLevel.Ok, claude.Strip.Level);
        Assert.False(claude.Stale);
        Assert.Equal("updated 4m ago", claude.AgeText);
        Assert.Equal(["5h", "Week"], claude.Windows.Select(w => w.Label));
        Assert.Equal("3d", claude.Windows[1].ResetText);
        Assert.Equal(RingLevel.Warn, claude.Windows[1].Level);

        var codex = vms[1];
        Assert.True(codex.Stale);
        Assert.Equal("Use on other devices may not be counted yet", codex.StaleTip);
        Assert.Equal("7d · 5d2h", codex.Strip!.ResetText);
        Assert.Equal("23%", codex.Strip.PercentText);
    }

    [Fact]
    public void Provider_order_and_visibility()
    {
        var settings = new AppSettings();
        Assert.Equal(
            [Provider.ClaudeCode, Provider.Codex, Provider.AntigravityGemini, Provider.AntigravityClaude],
            ProviderVm.Shown(settings, _ => true));

        settings.Providers.ClaudeCode.Visible = false;
        settings.Providers.AntigravityGemini.Visible = false;
        Assert.Equal([Provider.Codex, Provider.AntigravityClaude], ProviderVm.Shown(settings, _ => true));

        settings.Providers.ClaudeCode.Visible = true;
        Assert.Equal([Provider.ClaudeCode], ProviderVm.Shown(settings, p => p == Provider.ClaudeCode));
    }

    [Fact]
    public void Antigravity_providers_use_short_strip_names_and_long_card_names()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.AntigravityGemini, Now, SnapshotSource.AntigravityUsageCommand,
            [new Window("five_hour", 19, Now.AddHours(4), 300), new Window("seven_day", 5, Now.AddDays(6), 10080)]), Now);
        tracker.Apply(new Snapshot(Provider.AntigravityClaude, Now, SnapshotSource.AntigravityUsageCommand,
            [new Window("five_hour", 0, null, 300), new Window("seven_day", 0, null, 10080)]), Now);

        var vms = ProviderVm.Build(En, tracker.Views(Now, [Provider.AntigravityGemini, Provider.AntigravityClaude]), Now);

        Assert.Equal(["AGY Gemini", "AGY Claude"], vms.Select(v => v.Name));
        Assert.Equal(["Antigravity Gemini", "Antigravity Claude"], vms.Select(v => v.CardName));
        Assert.True(vms[0].HasInnerRing);
        Assert.Equal("5%", vms[0].InnerPercentText);
        Assert.Equal("4h00m · Wk 6d", vms[0].CompactResetLine);
        Assert.Equal("5h 19% (4h 00m) · Week 5% (6d)", vms[0].DetailWindowsSummary);
        Assert.Equal("— · Wk —", vms[1].CompactResetLine);
        Assert.Equal("—", vms[1].Windows[0].ResetText);
    }

    [Fact]
    public void Selected_pill_converter_and_expand_direction_visibilities_work()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.AntigravityGemini, Now, SnapshotSource.AntigravityUsageCommand,
            [new Window("five_hour", 18, Now.AddHours(4), 300)]), Now);
        tracker.Apply(new Snapshot(Provider.AntigravityClaude, Now, SnapshotSource.AntigravityUsageCommand,
            [new Window("five_hour", 40, Now.AddHours(2), 300)]), Now);
        var vms = ProviderVm.Build(En, tracker.Views(Now, [Provider.AntigravityGemini, Provider.AntigravityClaude]), Now);

        var vm = new WidgetVm();
        vm.Set(vms, dark: true, opacity: 85, "Not connected");
        Assert.Equal(System.Windows.Visibility.Collapsed, vm.DetailTopVisibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, vm.DetailBottomVisibility);

        vm.SetExpandUp(false);
        vm.SetHovered(vms[1]);
        Assert.Equal(System.Windows.Visibility.Collapsed, vm.DetailTopVisibility);
        Assert.Equal(System.Windows.Visibility.Visible, vm.DetailBottomVisibility);

        vm.SetExpandUp(true);
        Assert.Equal(System.Windows.Visibility.Visible, vm.DetailTopVisibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, vm.DetailBottomVisibility);

        var fillConverter = new SelectedPillBrushConverter { IsBorder = false };
        var borderConverter = new SelectedPillBrushConverter { IsBorder = true };
        Assert.Same(System.Windows.Media.Brushes.Transparent,
            fillConverter.Convert([vms[0], vm.HoveredProvider!, true], typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotSame(System.Windows.Media.Brushes.Transparent,
            fillConverter.Convert([vms[1], vm.HoveredProvider!, true], typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.NotSame(System.Windows.Media.Brushes.Transparent,
            borderConverter.Convert([vms[1], vm.HoveredProvider!, false], typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Logged_out_without_snapshot_gives_a_notice_only_block()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.Codex, Now, SnapshotSource.CodexRollout, [new Window("five_hour", 10, Now.AddHours(1), 300)]), Now);

        var vms = ProviderVm.Build(En, tracker.Views(Now, [Provider.ClaudeCode, Provider.Codex]), Now,
            noticeOnly: [Provider.ClaudeCode]);

        Assert.Equal(["Claude", "Codex"], vms.Select(v => v.Name));
        var claude = vms[0];
        Assert.True(claude.LoggedOut);
        Assert.Null(claude.Strip);
        Assert.False(claude.HasStrip);
        Assert.Empty(claude.Windows);
        Assert.Equal("", claude.AgeText);
        Assert.Equal("/login", claude.StripLine2);
        Assert.Equal("", claude.StripPercentText);
        Assert.Equal("", claude.StripGap);
        Assert.Equal(" ", vms[1].StripGap);
        Assert.True(vms[1].HasStrip);
        Assert.Equal("10%", vms[1].StripPercentText);
    }

    [Fact]
    public void Notice_only_is_ignored_when_a_snapshot_exists()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache, [new Window("five_hour", 10, Now.AddHours(1), 300)]), Now);

        var vms = ProviderVm.Build(En, tracker.Views(Now, [Provider.ClaudeCode]), Now, noticeOnly: [Provider.ClaudeCode]);

        Assert.Single(vms);
        Assert.True(vms[0].HasStrip);
    }

    [Fact]
    public void Logged_out_is_carried()
    {
        var tracker = new UsageTracker(90);
        tracker.Apply(new Snapshot(Provider.ClaudeCode, Now, SnapshotSource.ClaudeUsageCache, [new Window("five_hour", 10, Now.AddHours(1), 300)]), Now);
        tracker.ReportLoggedOut(Provider.ClaudeCode);

        var vm = ProviderVm.Build(En, tracker.Views(Now, [Provider.ClaudeCode]), Now).Single();

        Assert.True(vm.LoggedOut);
        Assert.Equal("just now", vm.AgeText);
    }
}
