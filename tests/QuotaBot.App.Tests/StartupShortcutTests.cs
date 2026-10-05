using QuotaBot.App.Services;

namespace QuotaBot.App.Tests;

public sealed class StartupShortcutTests
{
    [Fact]
    public void Toggles_a_shortcut_in_the_given_folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "qb-startup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var target = Environment.ProcessPath!;
            var shortcut = new StartupShortcut(folder, target);
            Assert.False(shortcut.IsEnabled);

            StaThread.Run(shortcut.Enable);
            Assert.True(shortcut.IsEnabled);
            Assert.True(File.Exists(Path.Combine(folder, "QuotaBot.lnk")));
            Assert.Equal(target, StaThread.Run(shortcut.ResolveTarget), ignoreCase: true);

            shortcut.Disable();
            Assert.False(shortcut.IsEnabled);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
