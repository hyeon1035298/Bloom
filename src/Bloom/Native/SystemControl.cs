using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Microsoft.Win32;
using static Bloom.Native.WinRt;

namespace Bloom.Native;

/// The switches behind 시스템 (Engine.System.cs): Windows' light/dark mode, sound (Core Audio), the default
/// output device, the Bluetooth / Wi-Fi radios (Windows.Devices.Radios), Explorer's hidden files and extensions,
/// sleep, the display and the recycle bin. Every call answers false / null instead of throwing.
internal static unsafe class SystemControl
{
    // ── light / dark ────────────────────────────────────────────────────────────────────────────
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static bool DarkMode
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Personalize);
            return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
        }
    }

    /// Apps and the Windows shell together, like the switch in 설정 > 개인 설정 > 색.
    public static bool SetDarkMode(bool dark)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Personalize);
            k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
            Broadcast("ImmersiveColorSet");
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Core.Log.Error("dark mode", e);
            return false;
        }
    }

    /// Null: Windows has no record of it.
    public static IDisposable? WatchDarkMode(Action changed) => RegistryWatch.Open(Personalize, changed);

    // ── Explorer ────────────────────────────────────────────────────────────────────────────────
    private const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    public static bool HiddenFilesShown
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Advanced);
            return k?.GetValue("Hidden") is int v && v == 1;
        }
    }

    public static bool ExtensionsShown
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(Advanced);
            return k?.GetValue("HideFileExt") is int v && v == 0;
        }
    }

    public static bool SetHiddenFiles(bool show) => SetExplorer("Hidden", show ? 1 : 2);

    public static bool SetExtensions(bool show) => SetExplorer("HideFileExt", show ? 0 : 1);

    /// The taskbar's own auto-hide, like the switch in 설정 > 개인 설정 > 작업 표시줄 > 작업 표시줄 동작.
    internal static bool TaskbarAutoHide
    {
        get
        {
            var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
            return ((uint)SHAppBarMessage(AbmGetState, ref data) & AbsAutoHide) != 0;
        }
    }

    internal static bool SetTaskbarAutoHide(bool on)
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        uint state = (uint)SHAppBarMessage(AbmGetState, ref data);
        data.lParam = (IntPtr)(on ? state | AbsAutoHide : state & ~AbsAutoHide);
        SHAppBarMessage(AbmSetState, ref data);
        return TaskbarAutoHide == on;
    }

    private static bool SetExplorer(string name, int value)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Advanced);
            k.SetValue(name, value, RegistryValueKind.DWord);
            Win32.SHChangeNotify(Win32.SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
            Broadcast("ShellState");
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
        {
            Core.Log.Error("explorer " + name, e);
            return false;
        }
    }

    private static void Broadcast(string area) =>
        _ = SendMessageTimeout(new IntPtr(0xFFFF), 0x001A /* WM_SETTINGCHANGE */, IntPtr.Zero, area, 0x2 /* SMTO_ABORTIFHUNG */, 300, out _);

    // ── sound ───────────────────────────────────────────────────────────────────────────────────
    /// 0 … 100, or null without an output device.
    public static int? Volume
    {
        get
        {
            var v = CoreAudio.Endpoint(mic: false);
            return v is not null && v.GetMasterVolumeLevelScalar(out float f) == 0 ? (int)Math.Round(f * 100) : null;
        }
    }

    public static bool SetVolume(int percent)
    {
        var v = CoreAudio.Endpoint(mic: false);
        if (v is null) return false;
        Guid ctx = Guid.Empty;
        if (percent > 0) _ = v.SetMute(0, ref ctx);
        return v.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref ctx) == 0;
    }

    /// Output (render) or the microphone (capture), the one for calls too; null without that device.
    public static bool? Muted(bool mic) => CoreAudio.Muted(CoreAudio.Endpoints(mic));

    public static bool SetMuted(bool mic, bool muted) => CoreAudio.SetMuted(CoreAudio.Endpoints(mic), muted);

    public sealed record AudioDevice(string Id, string Name, bool Default)
    {
        /// It is reached over Bluetooth.
        public bool Bluetooth { get; init; }

        /// Windows names a device by what it is, with what it is part of in brackets after that ("Speakers (USB Audio)"): the
        /// two apart, or the whole name alone.
        public (string What, string? Of) Parts
        {
            get
            {
                int open = Name.EndsWith(')') ? Name.Length : 0;
                for (int depth = 0; open > 0;)
                {
                    char c = Name[--open];
                    if (c == ')') depth++;
                    else if (c == '(' && --depth == 0) break;
                }
                string what = Name[..open].TrimEnd();
                return what.Length == 0 ? (Name, null) : (what, Name[(open + 1)..^1]);
            }
        }
    }

    /// Makes `id` the default output or microphone, whichever it is, for every role (console, multimedia,
    /// communications) — the same undocumented IPolicyConfig the Windows sound panel uses.
    public static bool SetDefaultDevice(string id)
    {
        try
        {
            var pc = (IPolicyConfig)new PolicyConfigClient();
            bool ok = true;
            for (int role = 0; role < 3; role++) ok &= pc.SetDefaultEndpoint(id, role) == 0;
            return ok;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Core.Log.Error("audio default", e);
            return false;
        }
    }

    /// Whether this Windows still has the interface SetDefaultDevice needs; where not, its sound settings choose.
    public static bool CanSetDefaultDevice()
    {
        try
        {
            return (IPolicyConfig)new PolicyConfigClient() is not null;
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            return false;
        }
    }

    // ── radios ──────────────────────────────────────────────────────────────────────────────────
    private static readonly Guid IID_IRadioStatics = new("5fb6a12e-67cb-46ae-aae9-65919f86eff4");

    public const int Wifi = 1, Bluetooth = 3; // Windows.Devices.Radios.RadioKind
    internal const int RadioMost = 3000; // ms a radio has to follow its switch

    /// The radio's state: true = on, false = off, null = no such radio (or it can't be read).
    public static Task<bool?> Radio(int kind) => OnMta(() => WithRadio(kind, r => (bool?)(GetInt(r, First + 3) == 1)), null, "radio");

    /// False: it was refused, or the radio is still as it was. Windows allows it first and switches a moment later: whoever
    /// read the radio before that would see the old state again.
    public static Task<bool> SetRadio(int kind, bool on) => OnMta(() => WithRadio(kind, r =>
    {
        IntPtr op;
        Check(((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)Slot(r, First))(r, on ? 1 : 2, &op)); // SetStateAsync(RadioState)
        try
        {
            if (!Await(op, 8000)) return false;
            int access; // IAsyncOperation<RadioAccessStatus>.GetResults: 1 = allowed
            Check(((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Slot(op, First + 2))(op, &access));
            var wanted = on ? RadioState.On : RadioState.Off;
            return access == 1 && Eventually.Is(() => StateOf(r) == wanted, RadioMost, 100);
        }
        finally
        {
            Marshal.Release(op);
        }
    }), false, "radio set");

    /// The same with what keeps it from being switched. Blocks.
    public static RadioState RadioStands(int kind) => WithRadio(kind, StateOf);

    private static RadioState StateOf(IntPtr radio) => GetInt(radio, First + 3) switch // get_State
    {
        1 => RadioState.On,
        2 => RadioState.Off,
        _ => RadioState.Blocked,
    };

    /// Tells, on a thread of Windows', each time the radio's switch turns. Null: the PC has no such radio now, and one that
    /// comes later is not told. Blocks.
    public static IDisposable? WatchRadio(int kind, Action turned) => WithRadio(kind, radio =>
        new WinRtSubscription(radio, First + 1, First + 2, RadioStateChanged, (_, _) => turned()));

    private static readonly Guid RadioStateChanged = new("fc6aa329-b586-5ebb-9e85-3f6b84ebdf18"); // TypedEventHandler<Radio, Object>

    private static T? WithRadio<T>(int kind, Func<IntPtr, T> use)
    {
        var release = new List<IntPtr>();
        try
        {
            IntPtr statics = Keep(release, Factory("Windows.Devices.Radios.Radio", IID_IRadioStatics));
            IntPtr op = Keep(release, Call(statics, First)); // GetRadiosAsync
            if (!Await(op, 5000)) return default;
            IntPtr view = Keep(release, Results(op));
            var radios = Items(view);
            foreach (IntPtr r in radios) Keep(release, r); // every one comes AddRef'd: all are released, not only those up to the match
            foreach (IntPtr r in radios)
                if (GetInt(r, First + 5) == kind) return use(r); // get_Kind
            return default;
        }
        finally
        {
            ReleaseAll(release);
        }
    }

    // ── power, display, recycle bin ─────────────────────────────────────────────────────────────
    public static bool Sleep() => SetSuspendState(false, false, false);

    /// The display goes dark (a key or the mouse wakes it); after a moment so the Enter that chose it is up.
    public static void DisplayOff() =>
        _ = Task.Delay(600).ContinueWith(_ => Win32.PostMessage(new IntPtr(0xFFFF), 0x0112 /* WM_SYSCOMMAND */, new IntPtr(0xF170 /* SC_MONITORPOWER */), new IntPtr(2)), TaskScheduler.Default);

    public static bool EmptyRecycleBin() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4 /* no confirmation, progress, sound */) is 0 or unchecked((int)0x8000FFFF) /* already empty */;

    [StructLayout(LayoutKind.Sequential)]
    private struct RecycleInfo
    {
        public uint Size;
        public long Bytes, Items;
    }

    /// Walks the bin on every drive. Never ask from the UI thread.
    public static long? RecycleBytes()
    {
        var info = new RecycleInfo { Size = (uint)sizeof(RecycleInfo) };
        return SHQueryRecycleBin(null, ref info) == 0 ? info.Bytes : null;
    }

    // ── interop ─────────────────────────────────────────────────────────────────────────────────
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigClient;

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        // only the slots' places matter for the ten before SetDefaultEndpoint; they are never called
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHQueryRecycleBin(string? root, ref RecycleInfo info);

    private const uint AbmGetState = 4, AbmSetState = 10, AbsAutoHide = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA { public int cbSize; public IntPtr hWnd; public uint uCallbackMessage, uEdge; public Win32.RECT rc; public IntPtr lParam; }

    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("powrprof.dll")] private static extern bool SetSuspendState(bool hibernate, bool force, bool wakeupEventsDisabled);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
}
