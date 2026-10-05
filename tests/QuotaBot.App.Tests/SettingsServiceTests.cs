using QuotaBot.App.Services;
using QuotaBot.Core.Settings;

namespace QuotaBot.App.Tests;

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
