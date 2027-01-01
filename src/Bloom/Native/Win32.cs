using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Bloom.Native;

// Every Win32 call the launcher makes, in one place.
internal static class Win32
{
    // ── memory ──────────────────────────────────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);

    /// How much of the physical memory is in use now, in %, or -1 when Windows doesn't say.
    public static int MemoryLoad()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? (int)m.dwMemoryLoad : -1;
    }

    /// The physical memory, in bytes: all of it and what is free now; null when Windows doesn't say.
    public static (ulong Total, ulong Free)? Memory()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        return GlobalMemoryStatusEx(ref m) ? (m.ullTotalPhys, m.ullAvailPhys) : null;
    }

    // ── hooks and input ─────────────────────────────────────────────────────────────────────────
    public const int WH_KEYBOARD_LL = 13;
    public const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    public const uint WM_QUIT = 0x12, WM_APP = 0x8000, WM_COPYDATA = 0x004A, WM_HOTKEY = 0x0312;
    public const uint WM_NULL = 0, WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_LBUTTONDBLCLK = 0x0203, WM_CONTEXTMENU = 0x007B;
    public const uint KEYEVENTF_KEYUP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public UIntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }

    public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
    [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
    public const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02;
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public UIntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT { public uint type; public MOUSEINPUT mi; } // 40 bytes on x64 (MOUSEINPUT is the union's largest member)

    [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public UIntPtr dwExtraInfo; }

    /// INPUT with the keyboard member of the union (40 bytes on x64, like INPUT).
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct KINPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public KEYBDINPUT ki;
    }

    [DllImport("user32.dll", EntryPoint = "SendInput")] private static extern uint SendKeyInput(uint n, KINPUT[] inputs, int size);

    /// Presses the keys in order and lets go in reverse (0x11, 0x56 = Ctrl+V).
    public static void SendChord(params ushort[] vks) => Chord(vks, 0);

    /// One input batch, so a new keystroke can't come between Ctrl+V and the snippet's caret.
    /// Never flood an editor with arrow presses for an unexpectedly large selection.
    public static void Paste(int left) => Chord([0x11, 0x56], left is > 0 and <= 256 ? left : 0);

    private static void Chord(ushort[] vks, int left)
    {
        var inputs = new KINPUT[(vks.Length + left) * 2];
        for (int i = 0; i < vks.Length; i++)
        {
            inputs[i] = new KINPUT { type = 1, ki = new KEYBDINPUT { wVk = vks[i] } };
            inputs[vks.Length * 2 - i - 1] = new KINPUT { type = 1, ki = new KEYBDINPUT { wVk = vks[i], dwFlags = 2 /* KEYEVENTF_KEYUP */ } };
        }
        for (int i = vks.Length * 2; i < inputs.Length; i += 2)
        {
            inputs[i] = new KINPUT { type = 1, ki = new KEYBDINPUT { wVk = 0x25, dwFlags = 1 /* extended */ } };
            inputs[i + 1] = new KINPUT { type = 1, ki = new KEYBDINPUT { wVk = 0x25, dwFlags = 3 } };
        }
        _ = SendKeyInput((uint)inputs.Length, inputs, Marshal.SizeOf<KINPUT>());
    }

    private static readonly int[] ModifierKeys = { 0x10, 0x11, 0x12, 0x5B, 0x5C }; // shift, ctrl, alt, both Win keys

    /// A modifier still held (the keys of the hotkey that started something): wait before sending keys.
    public static bool ModifiersDown() => Array.Exists(ModifierKeys, vk => (GetAsyncKeyState(vk) & 0x8000) != 0);

    // ── windows ─────────────────────────────────────────────────────────────────────────────────
    public const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4, SW_SHOW = 5, SW_RESTORE = 9;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_FRAMECHANGED = 0x20;
    public static readonly IntPtr HWND_TOPMOST = new(-1), HWND_NOTOPMOST = new(-2), HWND_MESSAGE = new(-3);
    public const int WM_MOVING = 0x0216, WM_SIZING = 0x0214, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
    // a move or resize about to happen, its WINDOWPOS still open to change (MonitorCover)
    public const int WM_WINDOWPOSCHANGING = 0x0046;
    public const int WM_WINDOWPOSCHANGED = 0x0047;

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public IntPtr hwnd, hwndInsertAfter; public int x, y, cx, cy; public uint flags; }

    // a window's own caption buttons (DocWindow): hit-testing, and the mouse over the non-client area
    public const int WM_NCHITTEST = 0x0084, WM_NCMOUSEMOVE = 0x00A0, WM_NCLBUTTONDOWN = 0x00A1, WM_NCLBUTTONUP = 0x00A2, WM_NCRBUTTONDOWN = 0x00A4, WM_NCMOUSELEAVE = 0x02A2;
    public const int HTMAXBUTTON = 9;
    // a frame's active look (a glass window's acrylic draws only while it looks active)
    public const int WM_NCACTIVATE = 0x0086;
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] public static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT { public int cbSize; public uint dwFlags; public IntPtr hwndTrack; public uint dwHoverTime; }

    public const uint TME_LEAVE = 0x2, TME_NONCLIENT = 0x10;
    [DllImport("user32.dll")] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tme);
    public const int GWL_EXSTYLE = -20;
    public const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;

    // the calls that activate a window or move the foreground ask Unattended first: none in a run with no one there
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] private static extern bool SetForegroundWindowRaw(IntPtr hwnd);
    public static bool SetForegroundWindow(IntPtr hwnd) => !Unattended.Holds("SetForegroundWindow") && SetForegroundWindowRaw(hwnd);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "ShowWindow")] private static extern bool ShowWindowRaw(IntPtr hwnd, int cmd);
    [DllImport("user32.dll", EntryPoint = "ShowWindowAsync")] private static extern bool ShowWindowAsyncRaw(IntPtr hwnd, int cmd);

    /// In an unattended run the command that shows the same without activating (Unattended.ShowCommand); a maximize,
    /// which has none, is not done. `wait` false: the window's own thread does it when it gets to it.
    public static bool ShowWindow(IntPtr hwnd, int cmd, bool wait = true)
    {
        if (Unattended.On)
        {
            int quiet = Unattended.ShowCommand(cmd);
            if (quiet != cmd && Unattended.Holds("ShowWindow " + cmd) && quiet < 0) return false;
            cmd = quiet;
        }
        return wait ? ShowWindowRaw(hwnd, cmd) : ShowWindowAsyncRaw(hwnd, cmd);
    }

    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "SwitchToThisWindow")] private static extern void SwitchToThisWindowRaw(IntPtr hwnd, bool restore);

    /// To the front as Alt+Tab does it, restored when minimized: the window's own thread does that a moment later.
    public static void SwitchToThisWindow(IntPtr hwnd)
    {
        if (!Unattended.Holds("SwitchToThisWindow")) SwitchToThisWindowRaw(hwnd, true);
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowPos")] private static extern bool SetWindowPosRaw(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    public static bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags) => SetWindowPosRaw(hwnd, after, x, y, cx, cy, Unattended.PosFlags(flags));
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("user32.dll", EntryPoint = "AllowSetForegroundWindow")] private static extern bool AllowSetForegroundWindowRaw(int pid);

    /// Lets another process (`pid`, -1: any) take the foreground: never from a run with no one there.
    public static bool AllowSetForegroundWindow(int pid) => !Unattended.Holds("AllowSetForegroundWindow") && AllowSetForegroundWindowRaw(pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? name);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr hwnd, StringBuilder sb, int max);
    public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc fn, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hwnd, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc fn, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetPropW", ExactSpelling = true, CharSet = CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr hwnd, string name);
    [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode)] public static extern bool SetProp(IntPtr hwnd, string name, IntPtr data);
    [DllImport("user32.dll", EntryPoint = "RemovePropW", CharSet = CharSet.Unicode)] public static extern IntPtr RemoveProp(IntPtr hwnd, string name);

    [StructLayout(LayoutKind.Sequential)]
    public struct LASTINPUTINFO
    {
        public uint cbSize, dwTime;
    }

    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    /// The clock of messages and of the ticks other programs send, milliseconds that begin anew after 49 days.
    [DllImport("kernel32.dll")] public static extern uint GetTickCount();
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("user32.dll")] public static extern int GetWindowRgnBox(IntPtr hwnd, out RECT box); // 0 no region, 1 empty, 2 or 3 a box
    public const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B, WINEVENT_OUTOFCONTEXT = 0, WINEVENT_SKIPOWNPROCESS = 2;
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr module, WinEventProc fn, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);

    /// A process's program path (null when it can't be asked: elevated, protected or gone).
    public static string? ProcessPath(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (int)pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int len = sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// When a process started (FILETIME), so a cache keyed by pid can tell a reused pid from the program it had;
    /// 0 when it can't be asked.
    public static long ProcessStarted(uint pid)
    {
        using var handle = HoldProcess((int)pid);
        return ProcessStarted(handle);
    }

    public static SafeProcessHandle HoldProcess(int pid) => new(OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid), ownsHandle: true);

    /// A query-only handle cannot be waited on.
    public static bool IsRunning(SafeProcessHandle process)
    {
        const uint StillActive = 259;
        return !process.IsInvalid && !process.IsClosed && GetExitCodeProcess(process.DangerousGetHandle(), out uint code) && code == StillActive;
    }

    public static long ProcessStarted(SafeProcessHandle handle) => !handle.IsInvalid && GetProcessTimes(handle, out long created, out _, out _, out _) ? created : 0;

    /// The process at the other end of a pipe Bloom serves; null when Windows can't say.
    public static uint? PipeClient(SafePipeHandle pipe) => GetNamedPipeClientProcessId(pipe, out uint pid) ? pid : null;

    /// A process's Windows session; null when it can't be asked.
    public static uint? ProcessSession(uint pid) => ProcessIdToSessionId(pid, out uint session) ? session : null;

    /// The account a process runs as (its token's TokenUser) and its program path, read through one handle; either is
    /// null when it can't be asked.
    public static (SecurityIdentifier? User, string? Path) ProcessIdentity(uint pid)
    {
        IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (int)pid);
        if (h == IntPtr.Zero) return (null, null);
        try
        {
            var sb = new StringBuilder(1024);
            int len = sb.Capacity;
            string? path = QueryFullProcessImageName(h, 0, sb, ref len) ? sb.ToString() : null;
            return (TokenUser(h), path);
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static SecurityIdentifier? TokenUser(IntPtr process)
    {
        if (!OpenProcessToken(process, 0x0008 /* TOKEN_QUERY */, out IntPtr token)) return null;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            GetTokenInformation(token, 1 /* TokenUser */, IntPtr.Zero, 0, out int size);
            if (size <= 0) return null;
            buffer = Marshal.AllocHGlobal(size);
            if (!GetTokenInformation(token, 1, buffer, size, out _)) return null;
            return new SecurityIdentifier(Marshal.ReadIntPtr(buffer)); // TOKEN_USER starts with the SID's pointer
        }
        catch (ArgumentException)
        {
            return null;
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
            CloseHandle(token);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool ProcessIdToSessionId(uint pid, out uint session);
    [DllImport("advapi32.dll", SetLastError = true, EntryPoint = "GetTokenInformation")] private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returned);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle h, out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll")] private static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();

    /// The console window of another process (zero: it has none). Attaching hands the attached process that console's
    /// control events — its Ctrl+C, Ctrl+Break or closing ends it — so only the short-lived helper run
    /// (`Bloom.exe --console-window`, SessionWindow.Probe) calls this, never the running Bloom.
    public static IntPtr ConsoleWindowOf(int pid) => AttachConsole((uint)pid) ? GetConsoleWindow() : IntPtr.Zero;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct KEY_INPUT_RECORD
    {
        public ushort EventType; // KEY_EVENT
        public int bKeyDown;
        public ushort wRepeatCount, wVirtualKeyCode, wVirtualScanCode;
        public char UnicodeChar;
        public uint dwControlKeyState;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "WriteConsoleInputW", SetLastError = true)]
    private static extern bool WriteConsoleInput(IntPtr input, [In] KEY_INPUT_RECORD[] records, uint count, out uint written);

    /// Esc pressed and let go in another process's console, as if typed there (Claude Code stops its turn on it). The
    /// same rule as ConsoleWindowOf: only the helper run (`Bloom.exe --console-esc`, SessionStop) attaches.
    public static bool SendEscape(int pid)
    {
        if (!AttachConsole((uint)pid)) return false;
        IntPtr input = CreateFile("CONIN$", 0xC0000000 /* GENERIC_READ | GENERIC_WRITE */, 3 /* FILE_SHARE_READ | WRITE */, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0, IntPtr.Zero);
        if (input == new IntPtr(-1)) return false;
        try
        {
            KEY_INPUT_RECORD Key(bool down) => new() { EventType = 1, bKeyDown = down ? 1 : 0, wRepeatCount = 1, wVirtualKeyCode = 0x1B, wVirtualScanCode = 0x01, UnicodeChar = '\x1b' };
            var keys = new[] { Key(true), Key(false) };
            return WriteConsoleInput(input, keys, (uint)keys.Length, out uint written) && written == keys.Length;
        }
        finally
        {
            CloseHandle(input);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public UIntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 entry);

    /// Every running process: its id → its parent's id and program file name ("claude.exe"). The parent may be gone
    /// (ids are reused), so a hop up the tree needs a check of its own.
    public static Dictionary<int, (int parent, string exe)> ProcessTree()
    {
        var tree = new Dictionary<int, (int, string)>();
        IntPtr snap = CreateToolhelp32Snapshot(0x2 /* TH32CS_SNAPPROCESS */, 0);
        if (snap == new IntPtr(-1)) return tree;
        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (bool more = Process32First(snap, ref entry); more; more = Process32Next(snap, ref entry))
                tree[(int)entry.th32ProcessID] = ((int)entry.th32ParentProcessID, entry.szExeFile);
        }
        finally
        {
            CloseHandle(snap);
        }
        return tree;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public int length, flags, showCmd;
        public POINT ptMinPosition, ptMaxPosition;
        public RECT rcNormalPosition;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    public const uint MONITOR_DEFAULTTOPRIMARY = 1, MONITOR_DEFAULTTONEAREST = 2;
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromRect(ref RECT rect, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr mon, ref MONITORINFO info);
    public delegate bool MonitorEnumProc(IntPtr mon, IntPtr hdc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] public static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc fn, IntPtr data);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr mon, int type, out uint dpiX, out uint dpiY);

    // ── hotkeys ─────────────────────────────────────────────────────────────────────────────────
    public const uint MOD_ALT = 1, MOD_CONTROL = 2, MOD_SHIFT = 4, MOD_WIN = 8, MOD_NOREPEAT = 0x4000;
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    // ── WM_COPYDATA (Everything IPC) ──────────────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    public struct COPYDATASTRUCT { public UIntPtr dwData; public int cbData; public IntPtr lpData; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, ref COPYDATASTRUCT lParam);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageTimeoutW")]
    public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, ref COPYDATASTRUCT lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    public const uint SMTO_BLOCK = 0x1, SMTO_ABORTIFHUNG = 0x2, SMTO_ERRORONEXIT = 0x20;
    [DllImport("user32.dll")] public static extern bool ChangeWindowMessageFilterEx(IntPtr hwnd, uint msg, uint action, IntPtr changeInfo);

    // ── DWM ─────────────────────────────────────────────────────────────────────────────────────
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34,
        DWMWA_CAPTION_COLOR = 35, DWMWA_SYSTEMBACKDROP_TYPE = 38, DWMWA_TRANSITIONS_FORCEDISABLED = 3, DWMWA_CLOAK = 13,
        DWMWA_CLOAKED = 14, DWMWA_USE_HOSTBACKDROPBRUSH = 17, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    public const int DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    public const int DWMWCP_ROUND = 2, DWMSBT_NONE = 1, DWMSBT_TRANSIENTWINDOW = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS { public int cxLeftWidth, cxRightWidth, cyTopHeight, cyBottomHeight; }

    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();

    /// Whether Windows keeps the window out of sight though it counts as visible (another virtual desktop, a suspended
    /// Store app).
    public static bool Cloaked(IntPtr hwnd) => DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0;

    /// The window without the invisible border Windows keeps around it to resize it by; null when Windows doesn't say.
    public static RECT? SeenBounds(IntPtr hwnd) =>
        DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT seen, Marshal.SizeOf<RECT>()) == 0 ? seen : null;

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);

    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);

    /// Keeps the window out of screenshots and recordings (it still shows on the screen), so Bloom's own capture
    /// chrome never lands in what it captures. `on` false: it is in them again.
    public static bool HideFromCapture(IntPtr hwnd, bool on = true) => SetWindowDisplayAffinity(hwnd, on ? WDA_EXCLUDEFROMCAPTURE : 0);

    /// Whether a window, of any program, is kept out of screenshots that way.
    public static bool HiddenFromCapture(IntPtr hwnd) => GetWindowDisplayAffinity(hwnd, out uint affinity) && affinity == WDA_EXCLUDEFROMCAPTURE;

    [DllImport("user32.dll")] private static extern bool GetWindowDisplayAffinity(IntPtr hwnd, out uint affinity);

    // ── raw input (the mouse wheel wherever the pointer is) ─────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    public struct RAWINPUTDEVICE { public ushort usUsagePage, usUsage; public uint dwFlags; public IntPtr hwndTarget; }

    public const int WM_INPUT = 0x00FF;
    public const uint RIDEV_REMOVE = 0x1, RIDEV_INPUTSINK = 0x100, RID_INPUT = 0x10000003, RIM_TYPEMOUSE = 0;
    public const ushort RI_MOUSE_WHEEL = 0x0400, RI_MOUSE_HWHEEL = 0x0800;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    [DllImport("user32.dll")]
    public static extern unsafe uint GetRawInputData(IntPtr input, uint command, byte* data, ref uint size, uint headerSize);

    // ── shell ───────────────────────────────────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public string? lpVerb;
        public string? lpFile;
        public string? lpParameters;
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    public const uint SEE_MASK_NOCLOSEPROCESS = 0x40, SEE_MASK_FLAG_NO_UI = 0x400, SEE_MASK_INVOKEIDLIST = 0xC, SEE_MASK_NOASYNC = 0x100;
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr[]? apidl, uint flags);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr ILCreateFromPath(string path);
    [DllImport("shell32.dll")] public static extern void ILFree(IntPtr pidl);

    /// Explorer told that file types, their icons or what opens them changed (SHCNE_ASSOCCHANGED).
    public const int SHCNE_ASSOCCHANGED = 0x08000000;
    [DllImport("shell32.dll")] public static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int AssocQueryString(uint flags, int str, string assoc, string? extra, StringBuilder? output, ref uint length);

    /// The program Windows opens a file type with now (".md" → its exe; ASSOCF_NONE, ASSOCSTR_EXECUTABLE, "open"); null
    /// when none is set.
    public static string? AssocExecutable(string ext) => Assoc(2 /* ASSOCSTR_EXECUTABLE */, ext, "open");

    /// What Windows calls a file type (".pdf" → "Adobe Acrobat Document"); null when it has no name for it.
    public static string? AssocKind(string ext) => Assoc(3 /* ASSOCSTR_FRIENDLYDOCNAME */, ext, null);

    /// The name of the program Windows opens a file type with now; null when it would ask for one.
    public static string? AssocApp(string ext) =>
        AssocExecutable(ext) is { } exe && System.IO.Path.GetFileName(exe).Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase) ? null : Assoc(4 /* ASSOCSTR_FRIENDLYAPPNAME */, ext, "open");

    private static string? Assoc(int what, string ext, string? verb)
    {
        uint length = 1024;
        var sb = new StringBuilder((int)length);
        return AssocQueryString(0, what, ext, verb, sb, ref length) == 0 && sb.Length > 0 ? sb.ToString() : null;
    }

    /// The process serving a named pipe (the running Bloom, to hand it the foreground).
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);

    /// Whether Windows would show a notification now: 1 not present (locked, screensaver), 2 busy (a full-screen app),
    /// 3 a full-screen Direct3D game, 4 presentation mode, 5 accepts, 6 quiet time, 7 a Windows Store app in front.
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    public const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_SHOWTIP = 0x80;
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern bool Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA data);

    [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
    public const uint MF_STRING = 0, MF_SEPARATOR = 0x800, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2, TPM_BOTTOMALIGN = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO info);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);

    // ── GDI ─────────────────────────────────────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }

    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [DllImport("gdi32.dll")] public static extern int GetObject(IntPtr h, int size, ref BITMAP bmp);
    [DllImport("gdi32.dll")] public static extern int GetDIBits(IntPtr hdc, IntPtr hbm, uint start, uint lines, byte[]? bits, ref BITMAPINFOHEADER bi, uint usage);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, byte[]? bits);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);

    // ── misc ────────────────────────────────────────────────────────────────────────────────────
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] public static extern bool QueryUnbiasedInterruptTime(out ulong unbiasedTime);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);
    [DllImport("kernel32.dll")] private static extern bool HeapSetInformation(IntPtr heap, int informationClass, in HEAP_OPTIMIZE_RESOURCES_INFORMATION info, nuint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct HEAP_OPTIMIZE_RESOURCES_INFORMATION { public uint Version, Flags; }

    /// A null handle asks Windows to decommit unused caches across the process's heaps. This is only a hint.
    public static void OptimizeHeaps()
    {
        const int HeapOptimizeResources = 3;
        var info = new HEAP_OPTIMIZE_RESOURCES_INFORMATION { Version = 1 };
        _ = HeapSetInformation(IntPtr.Zero, HeapOptimizeResources, in info, (nuint)Marshal.SizeOf<HEAP_OPTIMIZE_RESOURCES_INFORMATION>());
    }
    [DllImport("ole32.dll")] public static extern void CoTaskMemFree(IntPtr p);

    // ── power ───────────────────────────────────────────────────────────────────────────────────
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public long Luid; public uint Attributes; }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr process, out uint code);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);

    /// This process runs with an administrator account's limited token (UAC's split token), the one case where an
    /// elevated window of the same user can take the focus away from Bloom's hook.
    public static bool LimitedAdminToken()
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x0008 /* TOKEN_QUERY */, out IntPtr token)) return false;
        try
        {
            return GetTokenInformation(token, 18 /* TokenElevationType */, out int type, sizeof(int), out _) && type == 3 /* TokenElevationTypeLimited */;
        }
        finally
        {
            CloseHandle(token);
        }
    }
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, int length, IntPtr previous, IntPtr returnLength);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool ExitWindowsEx(uint flags, uint reason);

    /// Restart or power off the way the Start menu does: no EWX_FORCE, so apps still get to ask
    /// about unsaved work. SeShutdownPrivilege is held but off by default, so it is switched on first.
    public static bool ExitWindows(bool restart)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x0020 /* TOKEN_ADJUST_PRIVILEGES */ | 0x0008 /* TOKEN_QUERY */, out IntPtr token)) return false;
        try
        {
            if (!LookupPrivilegeValue(null, "SeShutdownPrivilege", out long luid)) return false;
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = 0x2 /* SE_PRIVILEGE_ENABLED */ };
            // success with ERROR_NOT_ALL_ASSIGNED (1300) still means the privilege is off
            if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() == 1300) return false;
        }
        finally
        {
            CloseHandle(token);
        }
        // EWX_REBOOT 0x2 / EWX_POWEROFF 0x8; reason = SHTDN_REASON_FLAG_PLANNED | MAJOR_OTHER | MINOR_OTHER
        return ExitWindowsEx(restart ? 0x2u : 0x8u, 0x800000FFu);
    }

    // ── this process: priority, page faults ─────────────────────────────────────────────────────
    [DllImport("kernel32.dll")] private static extern bool SetPriorityClass(IntPtr process, uint priorityClass);

    /// ABOVE_NORMAL_PRIORITY_CLASS or back to NORMAL: every thread of Bloom's (UI, WPF's render thread, the pool, the
    /// GC) goes ahead of the PC's ordinary work. Programs Bloom starts don't inherit it (only IDLE and BELOW_NORMAL pass on).
    public static void AboveNormal(bool on) => SetPriorityClass(GetCurrentProcess(), on ? 0x8000u : 0x20u);

    [StructLayout(LayoutKind.Sequential)]
    private struct POWER_THROTTLING_STATE { public uint Version, ControlMask, StateMask; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref POWER_THROTTLING_STATE info, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool SetThreadInformation(IntPtr thread, int infoClass, ref POWER_THROTTLING_STATE info, uint size);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();

    private const int ProcessPowerThrottling = 4, ThreadPowerThrottling = 3; // PROCESS_ / THREAD_INFORMATION_CLASS
    private const uint ThrottleExecutionSpeed = 0x1, ThrottleIgnoreTimerResolution = 0x4; // PROCESS_POWER_THROTTLING_*

    /// Windows' efficiency mode (EcoQoS) for the whole process, or explicitly out of it: on, its threads run on the
    /// efficient cores at a low clock and its timers no longer raise the PC's timer resolution. Not passed on to the
    /// programs Bloom starts. Windows 10 doesn't know the timer part: there it is the speed alone. False: refused.
    public static bool SetEcoQoS(bool on)
    {
        uint size = (uint)Marshal.SizeOf<POWER_THROTTLING_STATE>();
        const uint both = ThrottleExecutionSpeed | ThrottleIgnoreTimerResolution;
        var state = new POWER_THROTTLING_STATE { Version = 1, ControlMask = both, StateMask = on ? both : 0 };
        if (SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, size)) return true;
        state = new POWER_THROTTLING_STATE { Version = 1, ControlMask = ThrottleExecutionSpeed, StateMask = on ? ThrottleExecutionSpeed : 0 };
        return SetProcessInformation(GetCurrentProcess(), ProcessPowerThrottling, ref state, size);
    }

    /// The calling thread never runs throttled, whatever SetEcoQoS says for the process (the Win-key hook's thread: a
    /// hook that answers late is removed by Windows).
    public static void NeverThrottleThisThread()
    {
        var state = new POWER_THROTTLING_STATE { Version = 1, ControlMask = ThrottleExecutionSpeed, StateMask = 0 };
        _ = SetThreadInformation(GetCurrentThread(), ThreadPowerThrottling, ref state, (uint)Marshal.SizeOf<POWER_THROTTLING_STATE>());
    }

    [DllImport("kernel32.dll")] private static extern bool SetThreadPriority(IntPtr thread, int priority);
    [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long exited, out long kernel, out long user);

    /// The calling thread ahead of every program's ordinary work, whatever the process's own priority is: for one that
    /// only ever runs for a moment. ThreadPriority.Highest still waits behind a busy program raised above normal.
    public static void UrgentThisThread() => SetThreadPriority(GetCurrentThread(), 15 /* THREAD_PRIORITY_TIME_CRITICAL */);

    /// The processor time the calling thread has used, in milliseconds.
    public static long ThreadCpu() => GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user) ? (kernel + user) / 10_000 : 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
    }

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] private static extern bool GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS counters, uint cb);

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_MEMORY_COUNTERS_EX2
    {
        public PROCESS_MEMORY_COUNTERS Base;
        public UIntPtr PrivateUsage, PrivateWorkingSetSize;
        public ulong SharedCommitUsage;
    }

    [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] private static extern bool GetProcessMemoryInfo(IntPtr process, ref PROCESS_MEMORY_COUNTERS_EX2 counters, uint cb);

    /// The same snapshot's private resident pages and private commit. Older Windows may only fill the
    /// first part of the counters: never substitute the whole working set (it includes shared pages).
    public static (ulong? Resident, ulong? Committed) MemoryUsage()
    {
        var counters = new PROCESS_MEMORY_COUNTERS_EX2();
        counters.Base.cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS_EX2>();
        if (GetProcessMemoryInfo(GetCurrentProcess(), ref counters, counters.Base.cb))
        {
            ulong resident = counters.PrivateWorkingSetSize;
            ulong committed = counters.PrivateUsage != 0 ? counters.PrivateUsage : counters.Base.PagefileUsage;
            if (committed > 0) return (resident > 0 ? resident : null, committed);
        }
        ulong fallback = PrivateBytes();
        return (null, fallback > 0 ? fallback : null);
    }

    public static ulong PrivateBytes()
    {
        var c = new PROCESS_MEMORY_COUNTERS { cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>() };
        return GetProcessMemoryInfo(GetCurrentProcess(), ref c, c.cb) ? c.PagefileUsage : 0;
    }

    /// Page faults since Bloom started, soft (a page back from the standby list) and hard (from disk) together.
    public static uint PageFaults()
    {
        var c = new PROCESS_MEMORY_COUNTERS { cb = (uint)Marshal.SizeOf<PROCESS_MEMORY_COUNTERS>() };
        return GetProcessMemoryInfo(GetCurrentProcess(), ref c, c.cb) ? c.PageFaultCount : 0;
    }

    [DllImport("kernel32.dll")] private static extern bool GetProcessHandleCount(IntPtr process, out uint count);
    [DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);

    /// What Bloom holds now: private bytes (its commit charge), kernel handles, GDI and USER objects.
    public static (ulong Private, uint Handles, uint Gdi, uint User) Holdings()
    {
        IntPtr me = GetCurrentProcess();
        ulong committed = PrivateBytes();
        if (!GetProcessHandleCount(me, out uint handles)) handles = 0;
        return (committed, handles, GetGuiResources(me, 0 /* GR_GDIOBJECTS */), GetGuiResources(me, 1 /* GR_USEROBJECTS */));
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DATA_BLOB { public int cbData; public IntPtr pbData; }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool CryptProtectData(ref DATA_BLOB input, string? desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DATA_BLOB output);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool CryptUnprotectData(ref DATA_BLOB input, IntPtr desc, IntPtr entropy, IntPtr reserved, IntPtr prompt, int flags, out DATA_BLOB output);
    [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr p);

    /// Brings our window to the front. A launcher shown from a hotkey or a keyboard hook may not own
    /// the foreground right yet; an empty injected mouse event makes this process the source of the
    /// last input (the PowerToys trick), and AttachThreadInput is the fallback.
    public static void ForceForeground(IntPtr hwnd)
    {
        if (Unattended.Holds("ForceForeground") || GetForegroundWindow() == hwnd) return;
        var inputs = new[] { new INPUT { type = 0 } };
        _ = SendInput(1, inputs, Marshal.SizeOf<INPUT>());
        if (SetForegroundWindowRaw(hwnd) && GetForegroundWindow() == hwnd) return;
        IntPtr fg = GetForegroundWindow();
        uint fgThread = GetWindowThreadProcessId(fg, out _), me = GetCurrentThreadId();
        if (fgThread != 0 && fgThread != me)
        {
            AttachThreadInput(me, fgThread, true);
            BringWindowToTop(hwnd);
            SetForegroundWindowRaw(hwnd);
            AttachThreadInput(me, fgThread, false);
        }
    }
}
