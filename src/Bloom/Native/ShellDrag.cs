using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Bloom.Native;

/// Shell items (files, folders, shell:AppsFolder\<AUMID>) dragged as Explorer drags them: with its data object, which
/// every program that takes files reads, and its picture of them under the pointer.
internal static class ShellDrag
{
    /// What a drop may do (DROPEFFECT_*).
    public const uint Copy = 1, Link = 4;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bindContext, out IntPtr id, uint wanted, out uint attributes);

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern IShellItemArray SHCreateShellItemArrayFromIDLists(uint count, IntPtr[] ids);

    [DllImport("shell32.dll", PreserveSig = false)]
    private static extern uint SHDoDragDrop(IntPtr hwnd, IDataObject data, IntPtr dropSource, uint offered);

    /// The items at `paths` that are there; null when none is.
    public static IDataObject? DataOf(IEnumerable<string> paths)
    {
        var ids = new List<IntPtr>();
        try
        {
            foreach (string path in paths)
                if (SHParseDisplayName(path, IntPtr.Zero, out IntPtr id, 0, out _) == 0) ids.Add(id);
            if (ids.Count == 0) return null;
            SHCreateShellItemArrayFromIDLists((uint)ids.Count, [.. ids]).BindToHandler(IntPtr.Zero, ShellCom.BHID_DataObject, typeof(IDataObject).GUID, out var data);
            return data;
        }
        finally
        {
            foreach (IntPtr id in ids) Win32.ILFree(id);
        }
    }

    /// Drags `data` with the mouse button held, on the window's thread; returns when it is let go: whether something
    /// took it. Only what is `offered` can be done with it.
    public static bool Run(IntPtr hwnd, IDataObject data, uint offered) => SHDoDragDrop(hwnd, data, IntPtr.Zero, offered) != 0;
}
