using System;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// Only the shell can tell another desktop's windows from the other ones it hides. Ask on the scan's worker,
/// opening the manager only for the first such candidate and releasing it at the end of the scan.
internal sealed class VirtualDesktops : IDisposable
{
    private IVirtualDesktopManager? manager;
    private bool tried;

    public bool Elsewhere(IntPtr window)
    {
        try
        {
            if (!tried)
            {
                tried = true;
                var type = Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a"))!;
                manager = Activator.CreateInstance(type) as IVirtualDesktopManager;
            }
            return manager is not null && manager.IsWindowOnCurrentVirtualDesktop(window, out int here) == 0 && here == 0
                && manager.GetWindowDesktopId(window, out var id) == 0 && id != Guid.Empty;
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or System.Reflection.TargetInvocationException)
        {
            return false; // a shell without the manager, or one that went away
        }
    }

    public void Dispose()
    {
        if (manager is not null) Marshal.ReleaseComObject(manager);
    }

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, out int current);
        [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid id);
    }
}
