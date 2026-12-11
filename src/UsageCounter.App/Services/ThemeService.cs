using Microsoft.Win32;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Services;

/// <summary>Resolves System/Dark/Light; System follows Windows app mode and re-evaluates on change.</summary>
public sealed class ThemeService : IDisposable
{
    public ThemeService() => SystemEvents.UserPreferenceChanged += OnPreferenceChanged;

    /// <summary>Raised (on the UI thread) when Windows app mode may have changed.</summary>
    public event Action? SystemThemeChanged;

    public static bool IsDark(Theme theme) => theme switch
    {
        Theme.Dark => true,
        Theme.Light => false,
        _ => !SystemUsesLightTheme(),
    };

    private static bool SystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 1;
        }
        catch (System.Security.SecurityException)
        {
            return false;
        }
    }

    private void OnPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
            SystemThemeChanged?.Invoke();
    }

    public void Dispose() => SystemEvents.UserPreferenceChanged -= OnPreferenceChanged;
}
