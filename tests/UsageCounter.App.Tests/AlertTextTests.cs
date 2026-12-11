using UsageCounter.App.Localization;
using UsageCounter.App.Presentation;
using UsageCounter.Core.Tracking;
using UsageCounter.Core.Usage;

namespace UsageCounter.App.Tests;

public sealed class AlertTextTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(8));

    [Fact]
    public void Formats_alert_and_reset_for_all_providers_in_both_languages()
    {
        var en = new Loc();
        en.SetLanguage("en");
        var zh = new Loc();
        zh.SetLanguage("zh-Hant");

        var views = new[]
        {
            new ProviderView(Provider.AntigravityClaude, Now,
                [new WindowView("five_hour", WindowKind.FiveHour, 300, null, 92, Now.AddHours(2), false)],
                null, false, false),
            new ProviderView(Provider.ClaudeCode, Now,
                [new WindowView("seven_day_sonnet", WindowKind.Week, 10080, "Sonnet", 0, Now.AddDays(7), true)],
                null, false, false),
        };

        Assert.Equal("Heads up! AGY Claude 5h passed 90%.",
            AlertText.EventLine(en, new AlertCrossed(Provider.AntigravityClaude, "five_hour", 90), views));
        Assert.Equal("注意！AGY Claude 5小時 已超過 90%。",
            AlertText.EventLine(zh, new AlertCrossed(Provider.AntigravityClaude, "five_hour", 90), views));
        Assert.Equal("Claude Week · Sonnet reset — fresh quota! 🎉",
            AlertText.EventLine(en, new ResetOccurred(Provider.ClaudeCode, "seven_day_sonnet"), views));
        Assert.Equal("Claude 本週 · Sonnet 已重置，額度回滿！🎉",
            AlertText.EventLine(zh, new ResetOccurred(Provider.ClaudeCode, "seven_day_sonnet"), views));
        Assert.Null(AlertText.EventLine(en, new Connected(Provider.Codex), views));
    }
}
