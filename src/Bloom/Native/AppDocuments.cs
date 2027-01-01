using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// The recent items of a program's jump list (what the taskbar shows on a right click), by its AppUserModelID. In a
/// single-threaded apartment, on a thread that may wait.
internal static class AppDocuments
{
    private const int ADLT_RECENT = 0;
    private const uint SIGDN_FILESYSPATH = 0x80058000;

    /// The paths, the latest first, of at most `most` items; none where Windows keeps no list for `appId`.
    public static List<string> Recent(string appId, uint most)
    {
        var paths = new List<string>();
        if (Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("86bec222-30f2-47e0-9f25-60d11cd75c28"))!) is not IApplicationDocumentLists lists) return paths;
        object? found = null;
        try
        {
            if (lists.SetAppID(appId) != 0 || lists.GetList(ADLT_RECENT, most, typeof(IObjectArray).GUID, out found) != 0 || found is not IObjectArray items) return paths;
            if (items.GetCount(out uint count) != 0) return paths;
            for (uint i = 0; i < count; i++)
            {
                if (items.GetAt(i, ShellCom.IID_IShellItem, out object? item) != 0 || item is null) continue;
                if (PathOf(item) is { } path) paths.Add(path);
                Marshal.ReleaseComObject(item);
            }
            return paths;
        }
        finally
        {
            if (found is not null) Marshal.ReleaseComObject(found);
            Marshal.ReleaseComObject(lists);
        }
    }

    /// null for what is no file (a web page, a link of the program's own).
    private static string? PathOf(object item)
    {
        if (item is not IShellItem shell) return null;
        IntPtr name = IntPtr.Zero;
        try
        {
            shell.GetDisplayName(SIGDN_FILESYSPATH, out name);
            return Marshal.PtrToStringUni(name);
        }
        catch (Exception e) when (e is COMException or ArgumentException)
        {
            return null;
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
        }
    }

    [ComImport, Guid("3c594f9f-9f30-47a1-979a-c9e83d3d0a06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationDocumentLists
    {
        [PreserveSig] int SetAppID([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int GetList(int type, uint most, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? list);
    }

    [ComImport, Guid("92CA9DCD-5622-4bba-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint at, [MarshalAs(UnmanagedType.LPStruct)] Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object? item);
    }
}
