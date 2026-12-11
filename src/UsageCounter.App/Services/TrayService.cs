using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using UsageCounter.App.Localization;
using UsageCounter.App.Presentation;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Services;

/// <summary>The tray icon and its menu (spec §4.5). Every item writes through <see cref="SettingsService"/>.</summary>
public sealed class TrayService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly StartupShortcut _startup;
    private readonly Func<bool> _isWidgetVisible;
    private readonly Action<bool> _setWidgetVisible;
    private readonly Action _exit;
    private readonly UpdateService _updates;
    private readonly TaskbarIcon _icon;
    private readonly Action _requestPollingOn;

    /// <summary>A tray balloon (the first-run polling intro).</summary>
    public void ShowBalloon(string message) => _icon.ShowNotification("UsageCounter", message);

    /// <param name="requestPollingOn">Turns polling on: the consent dialog only when no consent is recorded.</param>
    public TrayService(SettingsService settings, StartupShortcut startup, UpdateService updates, Func<bool> isWidgetVisible,
        Action<bool> setWidgetVisible, Action exit, Action requestPollingOn)
    {
        _settings = settings;
        _requestPollingOn = requestPollingOn;
        _updates = updates;
        _startup = startup;
        _isWidgetVisible = isWidgetVisible;
        _setWidgetVisible = setWidgetVisible;
        _exit = exit;

        _icon = new TaskbarIcon
        {
            ToolTipText = "UsageCounter",
            Icon = TrayIcon(),
            NoLeftClickDelay = true,
        };
        _icon.TrayMouseDoubleClick += (_, _) => _setWidgetVisible(true);
        Rebuild();
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    /// <summary>Rebuilds the menu so labels and checkmarks follow settings and language.</summary>
    public void Rebuild()
    {
        var loc = Loc.Instance;
        var s = _settings.Current;
        var menu = new ContextMenu();
        var widgetVisible = _isWidgetVisible();

        menu.Items.Add(Item(loc[widgetVisible ? "Hide" : "Show"], () => _setWidgetVisible(!widgetVisible)));

        menu.Items.Add(Sub(loc["Providers"],
            Check(loc["ProviderClaudeCode"], s.Providers.ClaudeCode.Visible, v => _settings.Update(x => x.Providers.ClaudeCode.Visible = v)),
            Check(loc["ProviderCodex"], s.Providers.Codex.Visible, v => _settings.Update(x => x.Providers.Codex.Visible = v)),
            Check(loc["ProviderAntigravityGemini"], s.Providers.AntigravityGemini.Visible, v => _settings.Update(x => x.Providers.AntigravityGemini.Visible = v)),
            Check(loc["ProviderAntigravityClaude"], s.Providers.AntigravityClaude.Visible, v => _settings.Update(x => x.Providers.AntigravityClaude.Visible = v))));

        // Turning polling on shows the consent dialog only when no consent is recorded; turning it off is immediate (decision 020).
        menu.Items.Add(Check(loc["ClaudePolling"], s.Providers.ClaudeCode.Polling, on =>
        {
            if (on)
            {
                _requestPollingOn();
                Rebuild(); // Cancel leaves the checkmark off
            }
            else
            {
                PollingConsent.TurnOff(_settings.Update);
                Log.Info("claude usage polling turned off from the tray");
            }
        }));
        menu.Items.Add(new MenuItem { Header = loc["PollingNote"], IsEnabled = false, FontSize = 11 });

        menu.Items.Add(Check(loc["AlwaysOnTop"], s.AlwaysOnTop, v => _settings.Update(x => x.AlwaysOnTop = v)));
        menu.Items.Add(Check(loc["ClickThrough"], s.ClickThrough, v => _settings.Update(x => x.ClickThrough = v)));

        menu.Items.Add(Sub(loc["Opacity"], new[] { 100, 85, 70, 50 }
            .Select(o => Radio($"{o}%", s.Opacity == o, () => _settings.Update(x => x.Opacity = o))).ToArray()));

        menu.Items.Add(Sub(loc["Theme"],
            Radio(loc["ThemeSystem"], s.Theme == Theme.System, () => _settings.Update(x => x.Theme = Theme.System)),
            Radio(loc["Dark"], s.Theme == Theme.Dark, () => _settings.Update(x => x.Theme = Theme.Dark)),
            Radio(loc["Light"], s.Theme == Theme.Light, () => _settings.Update(x => x.Theme = Theme.Light))));

        var thresholds = new[] { 70, 80, 90, 95 }
            .Select(t => Radio($"{t}%", s.Alerts.ThresholdPercent == t, () => _settings.Update(x => x.Alerts.ThresholdPercent = t)))
            .ToArray();
        menu.Items.Add(Sub(loc["Alerts"],
            Sub(loc["Threshold"], thresholds),
            Check(loc["Toast"], s.Alerts.Toast, v => _settings.Update(x => x.Alerts.Toast = v)),
            Check(loc["ResetToast"], s.Alerts.ResetToast, v => _settings.Update(x => x.Alerts.ResetToast = v))));

        menu.Items.Add(Sub(loc["Language"],
            Radio(loc["LanguageSystem"], s.Language == "system", () => _settings.Update(x => x.Language = "system")),
            Radio(loc["English"], s.Language == "en", () => _settings.Update(x => x.Language = "en")),
            Radio(loc["TraditionalChinese"], s.Language == "zh-Hant", () => _settings.Update(x => x.Language = "zh-Hant"))));

        menu.Items.Add(Check(loc["StartWithWindows"], _startup.IsEnabled, ToggleStartup));
        if (_updates.IsConfigured)
            menu.Items.Add(Item(loc["CheckForUpdates"], CheckForUpdates));
        else
            menu.Items.Add(new MenuItem { Header = loc["UpdatesNotConfigured"], IsEnabled = false });
        if (_updates.State == UpdateState.ReadyToRestart)
            menu.Items.Add(Item(loc.Format("RestartToUpdate", _updates.ReadyVersion ?? "?"), _updates.RestartToUpdate));
        menu.Items.Add(Item(loc["Exit"], _exit));

        _icon.ContextMenu = menu;
    }

    /// <summary>"Check for updates": checks now, then reports the result in a tray balloon.</summary>
    private async void CheckForUpdates()
    {
        try
        {
            var state = await _updates.CheckNowAsync();
            var loc = Loc.Instance;
            var key = UpdateService.BalloonKey(state);
            var message = state == UpdateState.ReadyToRestart ? loc.Format(key, _updates.ReadyVersion ?? "?") : loc[key];
            _icon.ShowNotification("UsageCounter", message);
            Log.Info($"update balloon: {message}");
        }
        catch (Exception e)
        {
            Log.Warn($"update balloon failed: {e.GetType().Name}: {e.Message}");
        }
        Rebuild();
    }

    private void ToggleStartup(bool enable)
    {
        try
        {
            if (enable)
                _startup.Enable();
            else
                _startup.Disable();
            Log.Info($"start with windows: {enable}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn($"start with windows toggle failed: {e.Message}");
        }
        Rebuild();
    }

    private static MenuItem Item(string header, Action onClick)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => onClick();
        return item;
    }

    private static MenuItem Radio(string header, bool isChecked, Action onClick)
    {
        var item = Item(header, onClick);
        item.IsChecked = isChecked;
        return item;
    }

    private static MenuItem Check(string header, bool isChecked, Action<bool> onToggle)
    {
        var item = new MenuItem { Header = header, IsCheckable = true, IsChecked = isChecked };
        item.Click += (_, _) => onToggle(item.IsChecked);
        return item;
    }

    private static MenuItem Sub(string header, params MenuItem[] children)
    {
        var item = new MenuItem { Header = header };
        foreach (var child in children)
            item.Items.Add(child);
        return item;
    }

    /// <summary>Code-drawn 32 × 32 concentric dual-ring icon wrapped in an in-memory .ico.</summary>
    private static System.Drawing.Icon TrayIcon()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var centre = new Point(16, 16);
            dc.DrawEllipse(Palette.Frozen(Color.FromRgb(0x20, 0x21, 0x26)), null, centre, 15, 15);
            DrawArc(dc, centre, 11.2, 3.2, 270, Palette.OkBrush, Palette.Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)));
            DrawArc(dc, centre, 6.2, 2.8, 210, Palette.LinkBrush, Palette.Frozen(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF)));
        }
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var png = new MemoryStream();
        encoder.Save(png);

        var ico = new MemoryStream();
        using (var w = new BinaryWriter(ico, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)1);        // ICONDIR: reserved, type=icon, count=1
            w.Write((byte)32); w.Write((byte)32); w.Write((byte)0); w.Write((byte)0);
            w.Write((ushort)1); w.Write((ushort)32);                            // planes, bit count
            w.Write((uint)png.Length); w.Write((uint)22);                       // size, offset
            w.Write(png.ToArray());
        }
        ico.Position = 0;
        return new System.Drawing.Icon(ico);
    }

    private static void DrawArc(DrawingContext dc, Point centre, double radius, double stroke, double degrees, Brush brush, Brush track)
    {
        dc.DrawEllipse(null, new Pen(track, stroke), centre, radius, radius);
        var rad = degrees * Math.PI / 180.0;
        var start = new Point(centre.X, centre.Y - radius);
        var end = new Point(centre.X + radius * Math.Sin(rad), centre.Y - radius * Math.Cos(rad));
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new Size(radius, radius), 0, isLargeArc: degrees > 180, SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, new Pen(brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }

    public void Dispose() => _icon.Dispose();
}
