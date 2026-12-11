using UsageCounter.App.Services;
using UsageCounter.Core.Settings;

namespace UsageCounter.App.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qb-settings-" + Guid.NewGuid().ToString("N"));
    private string SettingsFile => Path.Combine(_dir, "settings.json");

    public SettingsServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Reloads_on_external_edit()
    {
        using var service = new SettingsService(SettingsFile);
        var changed = new TaskCompletionSource();
        service.Changed += () => changed.TrySetResult();

        new SettingsStore(SettingsFile).Save(new AppSettings { Opacity = 70 });

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(70, service.Current.Opacity);
    }

    [Fact]
    public async Task Half_written_file_keeps_current_and_never_creates_bad()
    {
        new SettingsStore(SettingsFile).Save(new AppSettings { Opacity = 70 });
        using var service = new SettingsService(SettingsFile);
        var warnings = new List<string>();
        service.Warning += w => { lock (warnings) warnings.Add(w); };
        var changed = new TaskCompletionSource();
        service.Changed += () => changed.TrySetResult();

        using (new FileStream(SettingsFile, FileMode.Truncate)) { }
        await Task.Delay(200);
        Assert.Equal(70, service.Current.Opacity);
        File.WriteAllText(SettingsFile, """{"opacity": 50}""");

        await changed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(50, service.Current.Opacity);
        Assert.False(File.Exists(SettingsFile + ".bad"));
    }

    [Fact]
    public async Task Jsonc_content_is_rejected_without_bad_and_warned_once()
    {
        new SettingsStore(SettingsFile).Save(new AppSettings { Opacity = 70 });
        using var service = new SettingsService(SettingsFile);
        var warnings = new List<string>();
        service.Warning += w => { lock (warnings) warnings.Add(w); };

        File.WriteAllText(SettingsFile, "{\n  // comment\n  \"opacity\": 50\n}");
        await Task.Delay(1000);

        Assert.Equal(70, service.Current.Opacity);
        Assert.False(File.Exists(SettingsFile + ".bad"));
        lock (warnings)
            Assert.Single(warnings);
    }

    [Fact]
    public void Startup_load_issue_is_exposed()
    {
        File.WriteAllText(SettingsFile, "{ broken");
        using var service = new SettingsService(SettingsFile);
        Assert.NotNull(service.LoadIssue);
    }

    [Fact]
    public async Task Ignores_its_own_saves()
    {
        using var service = new SettingsService(SettingsFile);
        var count = 0;
        service.Changed += () => Interlocked.Increment(ref count);

        service.Update(s => s.Opacity = 50);
        Assert.Equal(1, count);
        await Task.Delay(1500);

        Assert.Equal(1, count);
        Assert.Equal(50, new SettingsStore(SettingsFile).Load().Opacity);
    }
}
