using System;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Addons;

/// 작업표시줄 꾸미기's line to PillTaskbar (protocol 9): asks one taskbar to stay put and to say where its parts are, and
/// reads them as they move. The asking ends with this window, so the taskbar is let go however Bloom ends. UI thread only.
internal sealed partial class TaskbarLink : IDisposable
{
    private const string MapName = @"Local\Bloom.TaskbarEdit."; // and the window as a number
    private const int MapBytes = 64 << 10, TextAt = 8;
    private const uint WsPopup = 0x80000000;
    private static readonly IntPtr Taken = new(1); // lParam of the message that says nothing more comes

    /// An add-on that does not know the asking, or an explorer that is not there, says nothing at all.
    private static readonly TimeSpan Patience = TimeSpan.FromMilliseconds(1500);

    private static readonly uint AskMessage = RegisterWindowMessage("Bloom.TaskbarEdit"), PartsMessage = RegisterWindowMessage("PillTaskbar.EditParts");
    private static readonly uint Previous = RegisterWindowMessage("Bloom.TaskbarEdit.Previous"), Next = RegisterWindowMessage("Bloom.TaskbarEdit.Next"),
        CheckTarget = RegisterWindowMessage("Bloom.TaskbarEdit.Check");
    private const uint TargetWaitMs = 250;

    private readonly IntPtr taskbar;
    private readonly uint process;
    private TaskbarLayout? frame;
    private int published;
    private readonly HwndSource window;
    private readonly MemoryMappedFile map;
    private readonly MemoryMappedViewAccessor view;
    private readonly DispatcherTimer watch = new();
    private TaskbarView asked;
    private bool heard, gone;

    /// The parts, each time they are somewhere else than last told.
    public event Action<TaskbarLayout>? Told;

    /// Nothing more comes: the taskbar did not answer, it or the add-on went away, or (true) another Bloom asked for it.
    public event Action<bool>? Lost;

    public TaskbarLink(IntPtr taskbar)
    {
        this.taskbar = taskbar;
        if (Win32.GetWindowThreadProcessId(taskbar, out process) == 0) process = 0;
        window = new HwndSource(new HwndSourceParameters("Bloom.TaskbarEdit")
        {
            Width = 0,
            Height = 0,
            WindowStyle = unchecked((int)WsPopup),
            ExtendedWindowStyle = (int)(Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_NOACTIVATE),
        });
        window.AddHook(OnMessage);
        Win32.ChangeWindowMessageFilterEx(window.Handle, PartsMessage, 1, IntPtr.Zero); // explorer may run below an elevated Bloom
        map = MemoryMappedFile.CreateNew(MapName + ((long)window.Handle).ToString(CultureInfo.InvariantCulture), MapBytes);
        view = map.CreateViewAccessor(0, MapBytes);
        watch.Tick += (_, _) => Check();
    }

    /// Asks for the taskbar, or its island, from now on.
    public void Show(TaskbarView what)
    {
        if (gone) return;
        heard = false;
        frame = null;
        asked = what;
        Win32.PostMessage(taskbar, AskMessage, window.Handle, new IntPtr((int)what));
        watch.Stop(); // the wait begins again
        watch.Interval = Patience;
        watch.Start();
    }

    /// The outlines consume the press. Never replay mouse or keyboard input on the bar underneath.
    public bool Press(TaskbarLayout layout, TaskbarPart part, int? source = null)
    {
        if (gone || !heard || !ReferenceEquals(frame, layout) || !layout.There || !layout.Parts.Contains(part) ||
            view.ReadInt32(0) != published || process == 0 || source is { } pid && pid != process ||
            Win32.GetWindowThreadProcessId(taskbar, out uint now) == 0 || now != process) return false;
        if (part.Id == "page.disabled") return false;
        if (part.Id is not ("page.previous" or "page.next") && !(part.Id == "app" && part.Arrival > 0)) return true;
        uint message = part.Id == "page.previous" ? Previous : part.Id == "page.next" ? Next : CheckTarget;
        return asked == TaskbarView.Bar && message != 0 &&
            Win32.SendMessageTimeout(taskbar, message, window.Handle, new IntPtr(published), Win32.SMTO_ABORTIFHUNG,
                TargetWaitMs, out var answer) != IntPtr.Zero && answer == new IntPtr(1);
    }

    public void Dispose()
    {
        if (!gone && Win32.IsWindow(taskbar)) Win32.PostMessage(taskbar, AskMessage, window.Handle, IntPtr.Zero);
        gone = true;
        watch.Stop();
        Told = null;
        Lost = null;
        window.Dispose();
        view.Dispose();
        map.Dispose();
    }

    private void Check()
    {
        if (heard && Win32.IsWindow(taskbar)) return;
        End(heard ? "the taskbar went away" : "no answer");
    }

    private void End(string why, bool taken = false)
    {
        Log.Write("taskbar edit: " + why);
        gone = true;
        watch.Stop();
        Lost?.Invoke(taken);
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0 || (uint)msg != PartsMessage) return IntPtr.Zero;
        handled = true;
        if (gone) return IntPtr.Zero;
        if (wParam == IntPtr.Zero) End(lParam == Taken ? "another Bloom asked" : "the add-on went away", lParam == Taken);
        else if (Read(out int turn) is { } layout && layout.View == asked) // else one from before the last asking
        {
            if (heard && published == turn) return IntPtr.Zero;
            heard = true;
            published = turn;
            frame = layout;
            Told?.Invoke(layout);
        }
        return IntPtr.Zero;
    }

    /// The text as it is now; null while a newer one is being written, whose own message follows.
    private TaskbarLayout? Read(out int turn)
    {
        turn = view.ReadInt32(0);
        int bytes = view.ReadInt32(4);
        if (turn == 0 || (turn & 1) != 0 || bytes is <= 0 or > MapBytes - TextAt) return null;
        var text = new byte[bytes];
        view.ReadArray(TextAt, text, 0, bytes);
        System.Threading.Thread.MemoryBarrier();
        return view.ReadInt32(0) == turn ? TaskbarLayout.Read(Encoding.UTF8.GetString(text)) : null;
    }

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] private static partial uint RegisterWindowMessage(string name);
}
