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
