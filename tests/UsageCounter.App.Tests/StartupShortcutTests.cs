using Microsoft.Win32;
using UsageCounter.App.Services;

namespace UsageCounter.App.Tests;

public sealed class StartupShortcutTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "qb-startup-" + Guid.NewGuid().ToString("N"));
    private readonly string _keyPath = @"Software\UsageCounterTests\" + Guid.NewGuid().ToString("N");

    public StartupShortcutTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        Registry.CurrentUser.DeleteSubKeyTree(_keyPath, throwOnMissingSubKey: false);
        DeleteParentIfEmpty();
    }

    /// <summary>Removes <c>Software\UsageCounterTests</c> once no test key or value is left in it.</summary>
    private static void DeleteParentIfEmpty()
    {
        const string parent = @"Software\UsageCounterTests";
        using (var key = Registry.CurrentUser.OpenSubKey(parent))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0)
                return;
        }
        try
        {
            Registry.CurrentUser.DeleteSubKey(parent, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
            // A parallel test added a subkey in between; it will clean up after itself.
        }
    }

    private StartupShortcut Make() => new(_folder, Environment.ProcessPath!, _keyPath);

    private void SetApproved(byte[] value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_keyPath);
        key.SetValue("UsageCounter.lnk", value, RegistryValueKind.Binary);
    }

    private byte[]? Approved()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue("UsageCounter.lnk") as byte[];
    }

    [Fact]
    public void Toggles_a_shortcut_in_the_given_folder()
    {
        var shortcut = Make();
        Assert.False(shortcut.IsEnabled);

        StaThread.Run(shortcut.Enable);
        Assert.True(shortcut.IsEnabled);
        Assert.True(File.Exists(Path.Combine(_folder, "UsageCounter.lnk")));
        Assert.Equal(Environment.ProcessPath!, StaThread.Run(shortcut.ResolveTarget), ignoreCase: true);

        shortcut.Disable();
        Assert.False(shortcut.IsEnabled);
    }

    [Fact]
    public void Disabled_in_task_manager_reads_as_off()
    {
        var shortcut = Make();
        StaThread.Run(shortcut.Enable);

        SetApproved([0x03, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]);
        Assert.False(shortcut.IsEnabled);

        SetApproved([0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.True(shortcut.IsEnabled);
    }

    [Fact]
    public void Enable_clears_the_disabled_marker()
    {
        SetApproved([0x03, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8]);
        var shortcut = Make();

        StaThread.Run(shortcut.Enable);

        Assert.True(shortcut.IsEnabled);
        Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, Approved());
    }

    [Fact]
    public void Enable_without_a_value_writes_nothing_and_disable_leaves_registry()
    {
        var shortcut = Make();
        StaThread.Run(shortcut.Enable);
        Assert.Null(Approved());

        SetApproved([0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        shortcut.Disable();
        Assert.NotNull(Approved());
    }
}
