// THROWAWAY M0 spike (a): plain WinRT toast from an unpackaged app via a Start-menu shortcut AUMID.
// Usage: ToastSpike [--no-shortcut]
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

const string Aumid = "UsageCounter.Spike";
bool withShortcut = !args.Contains("--no-shortcut");
string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "UsageCounter Spike.lnk");
int exit = 0;

Console.WriteLine($"mode={(withShortcut ? "with-shortcut" : "no-shortcut")} aumid={Aumid}");
if (File.Exists(lnk)) { File.Delete(lnk); Console.WriteLine("removed stale shortcut"); }
try
{
    if (withShortcut) { Shortcut.Create(lnk, Environment.ProcessPath!, Aumid); Console.WriteLine($"shortcut created: {lnk}"); }
    int waitMs = args.SkipWhile(a => a != "--wait").Skip(1).Select(int.Parse).FirstOrDefault();
    if (waitMs > 0) { Console.WriteLine($"waiting {waitMs} ms for shell to index shortcut"); Thread.Sleep(waitMs); }
    Console.WriteLine($"SetCurrentProcessExplicitAppUserModelID hr=0x{Native.SetCurrentProcessExplicitAppUserModelID(Aumid):X8}");

    var xml = new XmlDocument();
    xml.LoadXml("<toast><visual><binding template=\"ToastGeneric\"><text>UsageCounter spike</text><text>Claude 5h passed 90%</text></binding></visual></toast>");
    var toast = new ToastNotification(xml);
    toast.Failed += (_, e) => Console.WriteLine($"toast.Failed: 0x{e.ErrorCode.HResult:X8} {e.ErrorCode.Message}");
    var notifier = ToastNotificationManager.CreateToastNotifier(Aumid);
    Console.WriteLine("CreateToastNotifier ok");
    try { Console.WriteLine($"notifier.Setting={notifier.Setting}"); }
    catch (Exception ex) { Console.WriteLine($"notifier.Setting threw {ex.GetType().Name}: 0x{ex.HResult:X8}"); }
    notifier.Show(toast);
    Console.WriteLine("Show returned without exception");
    Thread.Sleep(3000);
    int count = ToastNotificationManager.History.GetHistory(Aumid).Count;
    Console.WriteLine($"History.GetHistory count={count}");
    if (count < 1) exit = 2;
    ToastNotificationManager.History.Clear(Aumid);
    Console.WriteLine($"after Clear count={ToastNotificationManager.History.GetHistory(Aumid).Count}");
}
catch (Exception ex)
{
    Console.WriteLine($"EXCEPTION {ex.GetType().FullName}: 0x{ex.HResult:X8} {ex.Message}");
    exit = 1;
}
finally
{
    if (File.Exists(lnk)) File.Delete(lnk);
    Console.WriteLine($"shortcut exists after cleanup={File.Exists(lnk)}");
}
Console.WriteLine($"exit={exit}");
return exit;

static class Native
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string appID);
}

static class Shortcut
{
    public static void Create(string lnkPath, string target, string aumid)
    {
        var link = (IShellLinkW)new CShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        var store = (IPropertyStore)link;
        var key = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
        var pv = PropVariant.FromString(aumid);
        try { store.SetValue(ref key, ref pv); store.Commit(); }
        finally { PropVariant.Clear(ref pv); }
        ((IPersistFile)link).Save(lnkPath, true);
        Marshal.ReleaseComObject(link);
    }
}

[ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
interface IShellLinkW
{
    void GetPath(IntPtr pszFile, int cch, IntPtr pfd, uint fFlags);
    void GetIDList(out IntPtr ppidl);
    void SetIDList(IntPtr pidl);
    void GetDescription(IntPtr pszName, int cch);
    void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
    void GetWorkingDirectory(IntPtr pszDir, int cch);
    void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
    void GetArguments(IntPtr pszArgs, int cch);
    void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
    void GetHotkey(out short pwHotkey);
    void SetHotkey(short wHotkey);
    void GetShowCmd(out int piShowCmd);
    void SetShowCmd(int iShowCmd);
    void GetIconLocation(IntPtr pszIconPath, int cch, out int piIcon);
    void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
    void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
    void Resolve(IntPtr hwnd, uint fFlags);
    void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
}

[StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid fmtid; public uint pid; }

[StructLayout(LayoutKind.Explicit, Size = 16)]
struct PropVariant
{
    [FieldOffset(0)] public ushort vt;
    [FieldOffset(8)] public IntPtr ptr;
    public static PropVariant FromString(string s) => new() { vt = 31 /*VT_LPWSTR*/, ptr = Marshal.StringToCoTaskMemUni(s) };
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);
    public static void Clear(ref PropVariant pv) => PropVariantClear(ref pv);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
interface IPropertyStore
{
    void GetCount(out uint c);
    void GetAt(uint i, out PropertyKey k);
    void GetValue(ref PropertyKey k, out PropVariant v);
    void SetValue(ref PropertyKey k, ref PropVariant v);
    void Commit();
}
