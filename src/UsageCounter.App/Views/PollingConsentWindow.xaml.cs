using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using UsageCounter.App.Localization;
using UsageCounter.App.Services;

namespace UsageCounter.App.Views;

/// <summary>
/// The consent dialog for Claude usage polling (decision 020, copy in bubble-copy §4): a modal window owned by
/// the widget, centred on the widget's monitor, following the theme. <c>DialogResult == true</c> only for "Turn on".
/// </summary>
public partial class PollingConsentWindow : Window
{
    /// <param name="pollMinutes"><c>settings.advanced.claudePollMinutes</c>, named in paragraph 1.</param>
    public PollingConsentWindow(Loc loc, bool dark, int pollMinutes)
    {
        InitializeComponent();
        TitleText.Text = loc["ConsentTitle"];
        Body1.Text = PollingConsent.Body1(loc, pollMinutes);
        Body2.Text = loc["ConsentBody2"];
        TurnOnButton.Content = loc["ConsentTurnOn"];
        CancelButton.Content = loc["ConsentCancel"];
        Title = loc["ConsentTitle"];

        var background = dark ? Color.FromRgb(0x20, 0x21, 0x26) : Color.FromRgb(0xF9, 0xF9, 0xFB);
        var text = dark ? Color.FromRgb(0xE8, 0xE8, 0xEA) : Color.FromRgb(0x1F, 0x20, 0x24);
        Root.Background = new SolidColorBrush(background);
        Root.BorderBrush = new SolidColorBrush(dark ? Color.FromRgb(0x3A, 0x3B, 0x42) : Color.FromRgb(0xD0, 0xD1, 0xD6));
        Root.SetValue(TextElement.ForegroundProperty, new SolidColorBrush(text));
        Background = Root.Background;
        foreach (var button in new[] { TurnOnButton, CancelButton })
        {
            button.Foreground = new SolidColorBrush(text);
            button.Background = new SolidColorBrush(dark ? Color.FromRgb(0x33, 0x35, 0x3C) : Color.FromRgb(0xEC, 0xED, 0xF1));
            button.BorderBrush = Root.BorderBrush;
        }
        Loaded += (_, _) => CentreOnOwnerMonitor();
    }

    /// <summary>The dialog's content, detached from the window, for off-screen rendering.</summary>
    public FrameworkElement DetachContent()
    {
        var root = Root;
        Content = null;
        return root;
    }

    private void OnTurnOn(object sender, RoutedEventArgs e) => DialogResult = true;

    private void CentreOnOwnerMonitor()
    {
        if (Owner is null)
            return;
        var ownerHwnd = new WindowInteropHelper(Owner).Handle;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (ownerHwnd == IntPtr.Zero || hwnd == IntPtr.Zero || MonitorInfo.ForWindow(ownerHwnd) is not { } monitor)
            return;
        var size = MonitorInfo.WindowRectPx(hwnd);
        var work = monitor.WorkAreaPx;
        MonitorInfo.MoveWindowPx(hwnd, work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2);
    }
}
