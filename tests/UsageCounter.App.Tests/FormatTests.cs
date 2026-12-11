using UsageCounter.App.Localization;
using UsageCounter.App.Presentation;
using UsageCounter.Core.Tracking;

namespace UsageCounter.App.Tests;

public sealed class FormatTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 5, 12, 0, 0, TimeSpan.FromHours(8));

    private static Loc Lang(string language)
    {
        var loc = new Loc();
        loc.SetLanguage(language);
        return loc;
    }

    [Theory]
    [InlineData("en", 3 * 60 + 40, false, "3h 40m")]
    [InlineData("zh-Hant", 3 * 60 + 40, false, "3小時40分")]
    [InlineData("en", 3 * 60 + 40, true, "3h40m")]
    [InlineData("zh-Hant", 3 * 60 + 40, true, "3時40分")]
    [InlineData("en", 2 * 1440 + 14 * 60, false, "2d 14h")]
    [InlineData("zh-Hant", 2 * 1440 + 14 * 60, false, "2日14小時")]
    [InlineData("en", 2 * 1440 + 14 * 60, true, "2d14h")]
    [InlineData("en", 2 * 1440, false, "2d")]
    [InlineData("zh-Hant", 2 * 1440, false, "2日")]
    [InlineData("en", 38, false, "38m")]
    [InlineData("zh-Hant", 38, true, "38分")]
    [InlineData("en", 65, false, "1h 05m")]
    [InlineData("en", 0, false, "reset")]
    [InlineData("zh-Hant", -5, true, "已重置")]
    public void Duration_formats(string lang, int minutes, bool compact, string expected) =>
        Assert.Equal(expected, Format.Duration(Lang(lang), TimeSpan.FromMinutes(minutes), compact));

    [Theory]
    [InlineData("en", "five_hour", WindowKind.FiveHour, 300, null, "5h")]
    [InlineData("zh-Hant", "five_hour", WindowKind.FiveHour, 300, null, "5小時")]
    [InlineData("en", "seven_day", WindowKind.Week, 10080, null, "Week")]
    [InlineData("zh-Hant", "seven_day", WindowKind.Week, 10080, null, "本週")]
    [InlineData("en", "seven_day_sonnet", WindowKind.Week, 10080, "Sonnet", "Week · Sonnet")]
    [InlineData("zh-Hant", "seven_day_sonnet", WindowKind.Week, 10080, "Sonnet", "本週 · Sonnet")]
    [InlineData("en", "w4320", WindowKind.Other, 4320, null, "3d")]
    [InlineData("zh-Hant", "w4320", WindowKind.Other, 4320, null, "3日")]
    [InlineData("en", "w120", WindowKind.Other, 120, null, "2h")]
    public void Window_labels(string lang, string id, WindowKind kind, int length, string? model, string expected) =>
        Assert.Equal(expected, Format.WindowLabel(Lang(lang), new WindowView(id, kind, length, model, 10, Now.AddHours(1), false)));

    [Fact]
    public void Strip_reset_prefixes_non_five_hour_windows()
    {
        var week = new WindowView("seven_day", WindowKind.Week, 10080, null, 23, Now.AddDays(5).AddHours(2), false);
        var five = new WindowView("five_hour", WindowKind.FiveHour, 300, null, 23, Now.AddHours(3).AddMinutes(40), false);

        Assert.Equal("7d · 5d2h", Format.StripReset(Lang("en"), week, Now));
        Assert.Equal("7日 · 5日2時", Format.StripReset(Lang("zh-Hant"), week, Now));
        Assert.Equal("3h40m", Format.StripReset(Lang("en"), five, Now));
        Assert.Equal("reset", Format.StripReset(Lang("en"), five with { IsReset = true, UsedPercent = 0 }, Now));
    }

    [Fact]
    public void Card_reset_text()
    {
        var five = new WindowView("five_hour", WindowKind.FiveHour, 300, null, 23, Now.AddHours(3).AddMinutes(40), false);
        Assert.Equal("3h 40m", Format.CardReset(Lang("en"), five, Now));
        Assert.Equal("已重置", Format.CardReset(Lang("zh-Hant"), five with { IsReset = true }, Now));
        var unstartedFive = new WindowView("five_hour", WindowKind.FiveHour, 300, null, 0, null, false);
        var unstartedWeek = new WindowView("seven_day", WindowKind.Week, 10080, null, 0, null, false);
        Assert.Equal("—", Format.CardReset(Lang("en"), unstartedFive, Now));
        Assert.Equal("—", Format.StripReset(Lang("en"), unstartedFive, Now));
        Assert.Equal("7d", Format.StripReset(Lang("en"), unstartedWeek, Now));
        Assert.Equal("7日", Format.StripReset(Lang("zh-Hant"), unstartedWeek, Now));
    }

    [Theory]
    [InlineData("en", 12, "updated 12m ago")]
    [InlineData("zh-Hant", 12, "12分前更新")]
    [InlineData("en", 0, "just now")]
    [InlineData("zh-Hant", 0, "剛剛更新")]
    [InlineData("en", 95, "updated 1h 35m ago")]
    public void Age(string lang, int minutes, string expected) =>
        Assert.Equal(expected, Format.Age(Lang(lang), TimeSpan.FromMinutes(minutes)));
}
