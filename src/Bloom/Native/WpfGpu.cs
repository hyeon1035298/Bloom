using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Native;

/// WPF looks the graphics card over before its first window, software drawing or not: Direct3D 9 loads the card's whole
/// driver for that, about 20 MB a process then keeps for good. WPF takes a PC without Direct3D 9 as it is and draws with
/// the CPU, so where Bloom draws with the CPU anyway WPF is told there is none, until a video needs it. Only WPF's own
/// import is answered so: anything else in the process finds the real one.
internal static unsafe class WpfGpu
{
    private const string Drawing = "wpfgfx_cor3.dll";
    private const int Imports = 1, Pe64 = 0x20B, ReadWrite = 0x04, NotAvailable = unchecked((int)0x8876086A); // D3DERR_NOTAVAILABLE: WPF goes on to the older call

    private static delegate* unmanaged<IntPtr, byte*, IntPtr> find; // the real GetProcAddress
    private static volatile bool wanted;
    private static Task? looked;

    /// Before the first window or visual, with software drawing on.
    public static void LeaveOut()
    {
        var module = Win32.GetModuleHandle(Drawing);
        var slot = module == IntPtr.Zero ? null : Slot((byte*)module, "GetProcAddress"u8);
        if (slot != null)
        {
            // On the first thread to attach, WPF's C runtime looks up and caches FlsGetValue in DllMain.
            // Let it use the real GetProcAddress: entering Find there can end the process before the CLR starts the thread.
            var first = new Thread(static () => { }) { IsBackground = true };
            first.Start();
            first.Join();
        }
        if (slot == null || !VirtualProtect(slot, sizeof(IntPtr), ReadWrite, out uint was))
        {
            Log.Write("WPF keeps the graphics card's driver: its import was not found");
            return;
        }
        find = (delegate* unmanaged<IntPtr, byte*, IntPtr>)*slot;
        *slot = (IntPtr)(delegate* unmanaged<IntPtr, byte*, IntPtr>)&Find;
        VirtualProtect(slot, sizeof(IntPtr), was, out _);
    }

    /// WPF plays a video through Direct3D 9 only: it looks the card over again, as after a change of the display. Done
    /// once it has, a tenth of a second the first time; a video opened before that plays without the card, its blacks grey.
    /// On the UI thread.
    public static Task ForVideo() => find == null ? Task.CompletedTask : looked ??= Look();

    private static Task Look()
    {
        wanted = true;
        _ = MILUpdateSystemParametersInfo();
        var done = new TaskCompletionSource();
        var thread = new Thread(() =>
        {
            try
            {
                new RenderTargetBitmap(1, 1, 96, 96, PixelFormats.Pbgra32).Render(new DrawingVisual()); // WPF looks before it draws anything
            }
            catch (Exception e)
            {
                Log.Error("the graphics card for a video", e);
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown(); // lets go of what drawing made for this thread
                done.SetResult();
            }
        })
        { IsBackground = true, Name = "graphics card" };
        thread.SetApartmentState(ApartmentState.STA); // WPF's drawing wants one
        thread.Start();
        return done.Task;
    }

    [UnmanagedCallersOnly]
    private static IntPtr Find(IntPtr module, byte* name)
    {
        if ((nuint)name > ushort.MaxValue) // else an ordinal
        {
            var asked = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name);
            if (asked.SequenceEqual("Direct3DCreate9Ex"u8)) return (IntPtr)(delegate* unmanaged<uint, IntPtr*, int>)&CreateEx;
            if (asked.SequenceEqual("Direct3DCreate9"u8)) return (IntPtr)(delegate* unmanaged<uint, IntPtr>)&Create;
        }
        return find(module, name);
    }

    // WPF finds these two once and keeps them while any of its threads uses Direct3D 9, so they settle their answer when
    // they are called, not when they are looked for.

    [UnmanagedCallersOnly]
    private static int CreateEx(uint version, IntPtr* made)
    {
        *made = IntPtr.Zero;
        var real = (delegate* unmanaged<uint, IntPtr*, int>)Real("Direct3DCreate9Ex"u8);
        return real == null ? NotAvailable : real(version, made);
    }

    [UnmanagedCallersOnly]
    private static IntPtr Create(uint version)
    {
        var real = (delegate* unmanaged<uint, IntPtr>)Real("Direct3DCreate9"u8);
        return real == null ? IntPtr.Zero : real(version);
    }

    private static IntPtr Real(ReadOnlySpan<byte> name)
    {
        if (!wanted) return IntPtr.Zero;
        fixed (byte* at = name) return find(Win32.GetModuleHandle("d3d9.dll"), at); // a literal ends in 0
    }

    /// Where a loaded module keeps the address of a function it imports by name.
    private static IntPtr* Slot(byte* module, ReadOnlySpan<byte> function)
    {
        byte* header = module + *(int*)(module + 0x3C) + 24; // the optional header
        int at = *(ushort*)header == Pe64 ? *(int*)(header + 112 + 8 * Imports) : 0;
        if (at == 0) return null;
        for (int* library = (int*)(module + at); library[3] != 0; library += 5)
        {
            if (library[0] == 0) continue; // its names were not kept
            long* names = (long*)(module + library[0]);
            for (int i = 0; names[i] != 0; i++)
                if (names[i] > 0 && MemoryMarshal.CreateReadOnlySpanFromNullTerminated(module + names[i] + 2).SequenceEqual(function)) // below 0: an ordinal
                    return (IntPtr*)(module + library[4]) + i;
        }
        return null;
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtect(void* address, nint size, uint protect, out uint was);

    [DllImport(Drawing)]
    private static extern int MILUpdateSystemParametersInfo();
}
