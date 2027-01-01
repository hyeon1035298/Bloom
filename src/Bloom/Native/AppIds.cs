using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Bloom.Native;

/// AppUserModelIDs: the names Windows groups the taskbar's windows and keeps the jump lists by. A window, a shortcut and
/// a Store app can each carry one; a program that names none gets one made from its path.
internal static class AppIds
{
    /// System.AppUserModel.ID.
    public static readonly PropertyKey Key = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 5);

    /// File Explorer's, whose shortcut names no program.
    public const string Explorer = "Microsoft.Windows.Explorer";

    private static readonly Guid Store = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");

    /// The one a window carries itself, or null.
    public static string? OfWindow(IntPtr hwnd)
    {
        if (SHGetPropertyStoreForWindow(hwnd, Store, out var store) != 0 || store is null) return null;
        try
        {
            return PropertyStore.Text(store, Key) is { Length: > 0 } id ? id : null;
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    /// A Store app's, from one of its processes, which runs `exe`; null for any other program. One that a Store app has
    /// started runs under that app's name too, and is known by not lying in its folder.
    public static string? OfProcess(uint pid, string exe)
    {
        IntPtr process = Win32.OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (int)pid);
        if (process == IntPtr.Zero) return null;
        try
        {
            int length = 256;
            var id = new StringBuilder(length);
            return GetApplicationUserModelId(process, ref length, id) == 0 && id.Length > 0 && IsInside(exe, PackageFolder(process)) ? id.ToString() : null;
        }
        finally
        {
            Win32.CloseHandle(process);
        }
    }

    /// Whether `exe` lies in `folder` or a folder of it.
    internal static bool IsInside(string exe, string? folder) => folder is { Length: > 0 } && exe.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    /// Where the Store app a process runs under is installed.
    private static string? PackageFolder(IntPtr process)
    {
        int length = 256;
        var name = new StringBuilder(length);
        if (GetPackageFullName(process, ref length, name) != 0) return null;
        length = 1024;
        var folder = new StringBuilder(length);
        return GetPackagePathByFullName(name.ToString(), ref length, folder) == 0 ? folder.ToString() : null;
    }

    /// The folders Windows writes as their id in the name it makes for a program: Program Files (64 and 32 bit), System32,
    /// SysWOW64 and Windows, the inner ones before the one around them.
    private static readonly string[] Named =
        ["6D809377-6AF0-444B-8957-A3773F02200E", "7C5A40EF-A0FB-4BFC-874A-C0F2E0B9FA8E", "1AC14E77-02E7-4E5D-B744-2EB1AE5198B7", "D65231B0-B2F1-4857-A4CE-A8E7C6EA7D27", "F38BF404-1D43-42F2-9305-67DE0B28FC23"];

    private static readonly Lazy<List<(string Id, string Folder)>> Folders = new(() =>
    {
        var list = new List<(string, string)>();
        foreach (string id in Named)
            if (Core.Paths.KnownFolder(new Guid(id)) is { } folder) list.Add((id, folder));
        return list;
    });

    /// The one Windows makes for a program that names none.
    public static string Made(string exe)
    {
        foreach (var (id, folder) in Folders.Value)
            if (exe.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return "{" + id + "}" + exe[folder.Length..];
        return exe;
    }

    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, out IPropertyStore? store);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackageFullName(IntPtr process, ref int length, StringBuilder name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackagePathByFullName(string name, ref int length, StringBuilder path);
}
