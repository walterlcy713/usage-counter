using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace QuotaBot.App.Services;

/// <summary>
/// "Start with Windows": a <c>QuotaBot.lnk</c> in the Startup folder. Its existence is the state
/// (<c>docs/settings.md</c>), so nothing is stored in the settings file.
/// </summary>
public sealed class StartupShortcut(string startupFolder, string targetExe)
{
    private string LinkPath => Path.Combine(startupFolder, "QuotaBot.lnk");

    public bool IsEnabled => File.Exists(LinkPath);

    public void Enable()
    {
        Directory.CreateDirectory(startupFolder);
        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(targetExe);
            link.SetWorkingDirectory(Path.GetDirectoryName(targetExe)!);
            ((IPersistFile)link).Save(LinkPath, true);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    public void Disable()
    {
        if (File.Exists(LinkPath))
            File.Delete(LinkPath);
    }

    internal string ResolveTarget()
    {
        var link = (IShellLinkW)new CShellLink();
        try
        {
            ((IPersistFile)link).Load(LinkPath, 0);
            var buffer = Marshal.AllocCoTaskMem(260 * 2);
            try
            {
                link.GetPath(buffer, 260, IntPtr.Zero, 0);
                return Marshal.PtrToStringUni(buffer) ?? "";
            }
            finally
            {
                Marshal.FreeCoTaskMem(buffer);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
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
}
