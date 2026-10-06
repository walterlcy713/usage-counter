using System.Globalization;
using QuotaBot.App.Localization;

namespace QuotaBot.App.Tests;

public sealed class LocTests
{
    [Fact]
    public void Every_key_exists_in_both_languages()
    {
        var en = Loc.Keys(CultureInfo.InvariantCulture);
        var zh = Loc.Keys(new CultureInfo("zh-Hant"));

        Assert.NotEmpty(en);
        Assert.Equal(en.Order(), zh.Order());
    }

    [Fact]
    public void Every_bubble_and_update_key_has_both_languages_with_the_same_placeholders()
    {
        string[] keys =
        [
            "BubbleHoverLine", "BubbleHoverFresh", "BubbleHoverCodexStale",
            "BubbleStep", "BubbleAlert", "BubbleReset", "BubbleConnected", "BubbleLoggedOut", "BubbleNoData",
            "BubbleChill1", "BubbleChill2", "BubbleChill3", "BubbleChill4",
            "BubbleSweat1", "BubbleSweat2", "BubbleSweat3", "BubbleSweatOther",
            "BubblePanic1", "BubblePanic2", "BubblePanicOther",
            "BubbleWeekly", "BubbleWeeklyPace",
            "UpdatesNotConfigured", "UpdateUpToDate", "UpdateReady", "UpdateNotInstalled", "UpdateFailed", "RestartToUpdate", "UpdateChecking", "UpdateDownloading", "LabelWindow",
            "ClaudeStaleHint", "ClaudeNoDataNotice", "PollingLink", "BubblePollingHint", "PollingIntroBalloon",
            "ClaudeCliSignedOutNotice", "ClaudeCliNotFoundNotice", "ClaudePollingAutoDisabled",
            "ClaudeWaitingNotice", "ClaudePollingPausedNotice", "ConsentTitle", "ConsentBody1", "ConsentBody2", "ConsentTurnOn", "ConsentCancel",
        ];
        var en = Loc.Keys(CultureInfo.InvariantCulture);
        var zh = Loc.Keys(new CultureInfo("zh-Hant"));
        var enLoc = new Loc();
        enLoc.SetLanguage("en");
        var zhLoc = new Loc();
        zhLoc.SetLanguage("zh-Hant");
        foreach (var key in keys)
        {
            Assert.Contains(key, en);
            Assert.Contains(key, zh);
            Assert.NotEqual(enLoc[key], zhLoc[key]);
            Assert.Equal(Placeholders(enLoc[key]), Placeholders(zhLoc[key]));
        }
    }

    private static string Placeholders(string text) =>
        string.Join(",", System.Text.RegularExpressions.Regex.Matches(text, @"\{(\d+)").Select(m => m.Groups[1].Value).Order());

    [Fact]
    public void Switching_language_raises_indexer_change()
    {
        var loc = new Loc();
        loc.SetLanguage("en");
        var raised = new List<string?>();
        loc.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        loc.SetLanguage("zh-Hant");

        Assert.Contains("Item[]", raised);
        Assert.Equal("結束", loc["Exit"]);
    }

    [Fact]
    public void System_language_follows_ui_culture()
    {
        Assert.Equal("zh-Hant", Loc.Resolve("system", new CultureInfo("zh-HK")));
        Assert.Equal("en", Loc.Resolve("system", new CultureInfo("fr-FR")));
        Assert.Equal("en", Loc.Resolve("en", new CultureInfo("zh-TW")));
    }
}
