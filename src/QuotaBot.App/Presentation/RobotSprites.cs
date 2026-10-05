using System.Windows;
using System.Windows.Media.Imaging;

namespace QuotaBot.App.Presentation;

/// <summary>Sprite strips from <c>assets/robot/</c>, sliced into frozen frames and cached. UI thread only.</summary>
public sealed class RobotSprites(RobotManifest manifest, string assetDir)
{
    private readonly Dictionary<string, BitmapSource?> _strips = [];
    private readonly Dictionary<(string, string?, int), BitmapSource?> _frames = [];

    public RobotManifest Manifest => manifest;

    public static RobotSprites LoadDefault() =>
        new(RobotManifest.Load(Path.Combine(RobotManifest.AssetDir, "robot.json")), RobotManifest.AssetDir);

    /// <summary>The frame image, or null if its strip is missing (the variant falls back to the base strip).</summary>
    public BitmapSource? Get(RobotFrame frame)
    {
        var key = (frame.Animation, frame.Variant, frame.Frame);
        if (_frames.TryGetValue(key, out var cached))
            return cached;
        var strip = Strip(RobotManifest.StripFile(frame.Animation, frame.Variant))
            ?? (frame.Variant is null ? null : Strip(RobotManifest.StripFile(frame.Animation, null)));
        BitmapSource? result = null;
        var size = manifest.FrameSize;
        if (strip is not null && (frame.Frame + 1) * size <= strip.PixelWidth && strip.PixelHeight >= size)
        {
            var cropped = new CroppedBitmap(strip, new Int32Rect(frame.Frame * size, 0, size, size));
            cropped.Freeze();
            result = cropped;
        }
        _frames[key] = result;
        return result;
    }

    private BitmapSource? Strip(string file)
    {
        if (_strips.TryGetValue(file, out var cached))
            return cached;
        BitmapSource? strip = null;
        var path = Path.Combine(assetDir, file);
        if (File.Exists(path))
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                strip = image;
            }
            catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException)
            {
                Log.Warn($"robot strip {file} unreadable: {e.Message}");
            }
        }
        else
        {
            Log.Warn($"robot strip missing: {path}");
        }
        _strips[file] = strip;
        return strip;
    }
}
