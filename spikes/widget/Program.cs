// THROWAWAY M0 spike (b)+(c): transparent topmost 8 fps sprite window cost, and Ctrl-polling click-through.
// Usage: WidgetSpike [--measure N] [--baseline] [--click-through] [--selftest]
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WidgetSpike;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        int measureSec = args.SkipWhile(a => a != "--measure").Skip(1).Select(int.Parse).FirstOrDefault();
        bool baseline = args.Contains("--baseline");
        bool clickThrough = args.Contains("--click-through");
        bool selftest = args.Contains("--selftest");
        int exitCode = 0;

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        var frames = MakeFrames();
        var image = new Image { Width = 192, Height = 192, Source = frames[0] };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
        var wa = SystemParameters.WorkArea;
        var win = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            Topmost = true, ShowInTaskbar = false, Width = 192, Height = 192,
            Left = wa.Left + 24, Top = wa.Top + 24, Content = image, ShowActivated = false,
        };

        int frameIndex = 0, rendered = 0;
        var anim = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(125) };
        anim.Tick += (_, _) => { frameIndex = (frameIndex + 1) % frames.Length; image.Source = frames[frameIndex]; rendered++; };

        win.Loaded += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            var dpi = VisualTreeHelper.GetDpi(win);
            Console.WriteLine($"os={Environment.OSVersion} cpus={Environment.ProcessorCount} dpiScale={dpi.DpiScaleX:0.##}x{dpi.DpiScaleY:0.##} ({dpi.PixelsPerInchX} ppi) workArea={wa}");

            if (selftest)
            {
                exitCode = SelfTest(hwnd) ? 0 : 1;
                win.Close();
                return;
            }
            if (!baseline) anim.Start();
            if (clickThrough) StartCtrlPolling(hwnd);
            if (measureSec > 0) StartMeasure(win, measureSec, baseline, () => rendered);
        };

        app.Run(win);
        return exitCode;
    }

    static void StartCtrlPolling(IntPtr hwnd)
    {
        bool? transparent = null;
        var poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        poll.Tick += (_, _) =>
        {
            bool want = !ClickThrough.CtrlDown();
            if (want == transparent) return;
            transparent = want;
            ClickThrough.Apply(hwnd, want);
            Console.WriteLine($"click-through={want}");
        };
        poll.Start();
    }

    static void StartMeasure(Window win, int seconds, bool baseline, Func<int> rendered)
    {
        var proc = Process.GetCurrentProcess();
        var sw = Stopwatch.StartNew();
        var cpu0 = proc.TotalProcessorTime;
        long peak = 0;
        var sampler = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        sampler.Tick += (_, _) =>
        {
            proc.Refresh();
            peak = Math.Max(peak, proc.WorkingSet64);
            if (sw.Elapsed.TotalSeconds < seconds) return;
            sampler.Stop();
            var cpu = (proc.TotalProcessorTime - cpu0).TotalSeconds / (sw.Elapsed.TotalSeconds * Environment.ProcessorCount) * 100;
            Console.WriteLine($"mode={(baseline ? "baseline-static" : "animated-8fps")} elapsed={sw.Elapsed.TotalSeconds:0.0}s avgCpu={cpu:0.000}% " +
                              $"peakWS={peak / 1048576.0:0.0}MB finalWS={proc.WorkingSet64 / 1048576.0:0.0}MB frames={rendered()}");
            win.Close();
        };
        sampler.Start();
    }

    static bool SelfTest(IntPtr hwnd)
    {
        const int T = ClickThrough.WS_EX_TRANSPARENT, L = ClickThrough.WS_EX_LAYERED, Other = 0x8 /*TOPMOST*/ | 0x80 /*TOOLWINDOW*/;
        var checks = new List<(string, bool)>
        {
            ("on sets 0x20", (ClickThrough.WithTransparent(0, true) & T) != 0),
            ("off clears 0x20", (ClickThrough.WithTransparent(T, false) & T) == 0),
            ("on idempotent", ClickThrough.WithTransparent(ClickThrough.WithTransparent(Other, true), true) == ClickThrough.WithTransparent(Other, true)),
            ("off idempotent", ClickThrough.WithTransparent(ClickThrough.WithTransparent(Other, false), false) == ClickThrough.WithTransparent(Other, false)),
            ("on preserves other bits + LAYERED", ClickThrough.WithTransparent(Other | L, true) == (Other | L | T)),
            ("off preserves other bits + LAYERED", ClickThrough.WithTransparent(Other | L | T, false) == (Other | L)),
        };
        ClickThrough.Apply(hwnd, true);
        int afterOn = ClickThrough.Get(hwnd);
        checks.Add(($"Apply(true) real hwnd has 0x20 (exStyle=0x{afterOn:X})", (afterOn & T) != 0 && (afterOn & L) != 0));
        ClickThrough.Apply(hwnd, false);
        int afterOff = ClickThrough.Get(hwnd);
        checks.Add(($"Apply(false) real hwnd cleared 0x20 (exStyle=0x{afterOff:X})", (afterOff & T) == 0 && (afterOff & L) != 0));
        foreach (var (name, ok) in checks) Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}");
        bool pass = checks.All(c => c.Item2);
        Console.WriteLine(pass ? "PASS" : "FAIL");
        return pass;
    }

    static WriteableBitmap[] MakeFrames()
    {
        var result = new WriteableBitmap[8];
        for (int f = 0; f < 8; f++)
        {
            var bmp = new WriteableBitmap(96, 96, 96, 96, PixelFormats.Pbgra32, null);
            var px = new int[96 * 96];
            int ox = 30 + f * 2, oy = 30 + (f % 4);
            for (int y = 0; y < 96; y++)
            for (int x = 0; x < 96; x++)
            {
                if (x >= ox && x < ox + 32 && y >= oy && y < oy + 32) px[y * 96 + x] = unchecked((int)0xFF2E86DE); // opaque blue body
                else if (x >= ox - 6 && x < ox + 38 && y >= oy - 6 && y < oy + 38) px[y * 96 + x] = unchecked((int)0x80401060); // 50% alpha halo (premultiplied)
            }
            bmp.WritePixels(new Int32Rect(0, 0, 96, 96), px, 96 * 4, 0);
            bmp.Freeze();
            result[f] = bmp;
        }
        return result;
    }
}
