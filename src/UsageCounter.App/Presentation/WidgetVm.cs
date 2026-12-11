using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace UsageCounter.App.Presentation;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

public sealed class RelayCommand(Action execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }

    public bool CanExecute(object? parameter) => true;

    public void Execute(object? parameter) => execute();
}

/// <summary>Highlights the currently hovered/selected Provider pill's background or border.</summary>
public sealed class SelectedPillBrushConverter : IMultiValueConverter
{
    private static readonly SolidColorBrush DarkFill = Palette.Frozen(Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush LightFill = Palette.Frozen(Color.FromArgb(0x14, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush DarkBorder = Palette.Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush LightBorder = Palette.Frozen(Color.FromArgb(0x26, 0x00, 0x00, 0x00));

    public bool IsBorder { get; set; }

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        if (values.Length < 3 || values[0] is not ProviderVm pill || values[1] is not ProviderVm hovered)
            return Brushes.Transparent;
        if (!string.Equals(pill.Name, hovered.Name, StringComparison.Ordinal))
            return Brushes.Transparent;
        var dark = values[2] is not bool d || d;
        return IsBorder ? (dark ? DarkBorder : LightBorder) : (dark ? DarkFill : LightFill);
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Everything the compact panel shows: Providers, hover detail direction, theme brushes.</summary>
public sealed class WidgetVm : ObservableObject
{
    private static readonly Color DarkPanel = Color.FromRgb(0x20, 0x21, 0x26);
    private static readonly Color LightPanel = Color.FromRgb(0xF9, 0xF9, 0xFB);

    public IReadOnlyList<ProviderVm> Providers { get; private set; } = [];
    public ProviderVm? HoveredProvider { get; private set; }
    public bool ExpandUp { get; private set; }
    public bool Dark { get; private set; } = true;
    public int Opacity { get; private set; } = 85;
    public string NotConnectedText { get; private set; } = "";

    public Brush PanelBrush => Palette.Frozen(WithAlpha(Dark ? DarkPanel : LightPanel, Opacity));
    public Brush PanelBorderBrush => Palette.Frozen(Dark ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0, 0, 0));
    public Brush DividerBrush => Palette.Frozen(Dark ? Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0, 0, 0));
    public Brush TextBrush => Palette.Frozen(Dark ? Color.FromRgb(0xE8, 0xE8, 0xEA) : Color.FromRgb(0x1F, 0x20, 0x24));
    public Brush MutedBrush => Palette.MutedBrush;

    public Visibility NotConnectedVisibility => Show(Providers.Count == 0);
    public Visibility DetailTopVisibility => Show(HoveredProvider is not null && ExpandUp);
    public Visibility DetailBottomVisibility => Show(HoveredProvider is not null && !ExpandUp);

    /// <summary>The detail bar's "Turn on polling" link.</summary>
    public ICommand? TurnOnPollingCommand { get; set; }

    public void SetExpandUp(bool expandUp)
    {
        if (ExpandUp == expandUp)
            return;
        ExpandUp = expandUp;
        Raise(nameof(ExpandUp));
        Raise(nameof(DetailTopVisibility));
        Raise(nameof(DetailBottomVisibility));
    }

    public void SetHovered(ProviderVm? provider)
    {
        if (Equals(HoveredProvider, provider))
            return;
        HoveredProvider = provider;
        Raise(nameof(HoveredProvider));
        Raise(nameof(DetailTopVisibility));
        Raise(nameof(DetailBottomVisibility));
    }

    public void Set(IReadOnlyList<ProviderVm> providers, bool dark, int opacity, string notConnectedText)
    {
        Providers = providers;
        Dark = dark;
        Opacity = opacity;
        NotConnectedText = notConnectedText;
        if (HoveredProvider is not null)
            HoveredProvider = providers.FirstOrDefault(p => p.Name == HoveredProvider.Name);
        RaiseAll();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static Color WithAlpha(Color color, int opacityPercent) =>
        Color.FromArgb((byte)Math.Round(255 * opacityPercent / 100.0), color.R, color.G, color.B);
}
