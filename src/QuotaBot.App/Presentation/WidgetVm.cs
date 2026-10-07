using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Presentation;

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

/// <summary>Everything the panel shows: Providers, the View, theme brushes and the Robot size.</summary>
public sealed class WidgetVm : ObservableObject
{
    private static readonly Color DarkPanel = Color.FromRgb(0x20, 0x21, 0x26);
    private static readonly Color LightPanel = Color.FromRgb(0xF9, 0xF9, 0xFB);

    public IReadOnlyList<ProviderVm> Providers { get; private set; } = [];
    public View View { get; private set; } = View.Card;
    public bool Dark { get; private set; } = true;
    public int Opacity { get; private set; } = 85;
    public string NotConnectedText { get; private set; } = "";
    public double RobotSize { get; private set; } = 96;

    public Brush PanelBrush => View == View.Robot
        ? Brushes.Transparent
        : Palette.Frozen(WithAlpha(Dark ? DarkPanel : LightPanel, Opacity));
    public Brush PanelBorderBrush => View == View.Robot
        ? Brushes.Transparent
        : Palette.Frozen(Dark ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0, 0, 0));
    public Thickness PanelBorderThickness => View == View.Robot ? new Thickness(0) : new Thickness(1);
    public Brush TextBrush => Palette.Frozen(Dark ? Color.FromRgb(0xE8, 0xE8, 0xEA) : Color.FromRgb(0x1F, 0x20, 0x24));
    public Brush MutedBrush => Palette.MutedBrush;

    public Visibility StripVisibility => Show(View == View.Strip);
    public Visibility CardVisibility => Show(View == View.Card);
    public Visibility RobotVisibility => Show(View == View.Robot);
    public Visibility NotConnectedVisibility => Show(View != View.Robot && Providers.Count == 0);

    /// <summary>The Card's "Turn on polling" link: turns polling on, through the consent dialog only when no consent is recorded.</summary>
    public ICommand? TurnOnPollingCommand { get; set; }

    public void Set(IReadOnlyList<ProviderVm> providers, View view, bool dark, int opacity, string notConnectedText,
        double robotSize)
    {
        Providers = providers;
        View = view;
        Dark = dark;
        Opacity = opacity;
        NotConnectedText = notConnectedText;
        RobotSize = robotSize;
        RaiseAll();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static Color WithAlpha(Color color, int opacityPercent) =>
        Color.FromArgb((byte)Math.Round(255 * opacityPercent / 100.0), color.R, color.G, color.B);
}
