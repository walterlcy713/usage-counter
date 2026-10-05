using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Resources;

namespace QuotaBot.App.Localization;

/// <summary>
/// String lookup over <c>Strings.resx</c> (en) and <c>Strings.zh-Hant.resx</c>. XAML binds to
/// <c>Loc.Instance[Key]</c>; <see cref="SetLanguage"/> raises <c>Item[]</c> so the UI relabels live.
/// </summary>
public sealed class Loc : INotifyPropertyChanged
{
    private static readonly ResourceManager Resources =
        new("QuotaBot.App.Localization.Strings", typeof(Loc).Assembly);

    public static Loc Instance { get; } = new();

    private CultureInfo _culture = CultureInfo.InvariantCulture;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The resolved language: <c>en</c> or <c>zh-Hant</c>.</summary>
    public string Language { get; private set; } = "en";

    public CultureInfo Culture => _culture;

    public string this[string key] => Resources.GetString(key, _culture) ?? key;

    public string Format(string key, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, this[key], args);

    public void SetLanguage(string setting)
    {
        var language = Resolve(setting, CultureInfo.CurrentUICulture);
        Language = language;
        _culture = language == "zh-Hant" ? new CultureInfo("zh-Hant") : CultureInfo.InvariantCulture;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Language)));
    }

    /// <summary><c>system</c> picks zh-Hant for any Chinese UI culture, else English.</summary>
    public static string Resolve(string setting, CultureInfo uiCulture) => setting switch
    {
        "en" => "en",
        "zh-Hant" => "zh-Hant",
        _ => uiCulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-Hant" : "en",
    };

    /// <summary>The keys defined for exactly this culture (no fallback), for parity tests.</summary>
    internal static IReadOnlyList<string> Keys(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        if (set is null)
            return [];
        return set.Cast<DictionaryEntry>().Select(e => (string)e.Key).ToList();
    }
}
