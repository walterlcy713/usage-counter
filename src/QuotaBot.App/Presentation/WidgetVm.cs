using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Presentation;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Raise([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

/// <summary>Everything the panel shows: Providers, the View, theme brushes and the Robot frame.</summary>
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
    public ImageSource? RobotFrame { get; private set; }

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

    public void Set(IReadOnlyList<ProviderVm> providers, View view, bool dark, int opacity, string notConnectedText,
        double robotSize, ImageSource? robotFrame)
    {
        Providers = providers;
        View = view;
        Dark = dark;
        Opacity = opacity;
        NotConnectedText = notConnectedText;
        RobotSize = robotSize;
        RobotFrame = robotFrame;
        RaiseAll();
    }

    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private static Color WithAlpha(Color color, int opacityPercent) =>
        Color.FromArgb((byte)Math.Round(255 * opacityPercent / 100.0), color.R, color.G, color.B);

    /// <summary>Frame 1 of a sprite strip, frozen; null when the asset is missing.</summary>
    public static BitmapSource? LoadFrame(string pngPath, int frameSize = 96)
    {
        if (!File.Exists(pngPath))
            return null;
        var strip = new BitmapImage();
        strip.BeginInit();
        strip.UriSource = new Uri(pngPath, UriKind.Absolute);
        strip.CacheOption = BitmapCacheOption.OnLoad;
        strip.EndInit();
        strip.Freeze();
        var frame = new CroppedBitmap(strip, new Int32Rect(0, 0, frameSize, frameSize));
        frame.Freeze();
        return frame;
    }

    public static string RobotAsset(string animation) =>
        Path.Combine(AppContext.BaseDirectory, "assets", "robot", animation + ".png");
}
