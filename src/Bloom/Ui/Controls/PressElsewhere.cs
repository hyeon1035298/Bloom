using System;
using System.Windows.Threading;
using Bloom.Native;

namespace Bloom.Ui;

/// Presses on other programs' windows, looked for while something light is open: Bloom is not told of one on a window that
/// does not come to the front (a taskbar), or made while Bloom was not in front.
internal sealed class PressElsewhere
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(50);

    private readonly DispatcherTimer look = new(DispatcherPriority.Input) { Interval = LookEvery };
    private bool left, right;

    /// `pressed`: there was one; `otherwise`: at every look that finds none.
    public PressElsewhere(Action pressed, Action? otherwise = null) => look.Tick += (_, _) =>
    {
        if (Since() && OnAnotherProgram()) pressed();
        else otherwise?.Invoke();
    };

    public void Start()
    {
        Since(); // the press it was opened with is none
        look.Start();
    }

    public void Stop() => look.Stop();

    private bool Since() => Pressed(Win32.GetAsyncKeyState(Win32.VK_LBUTTON), ref left) | Pressed(Win32.GetAsyncKeyState(Win32.VK_RBUTTON), ref right);

    /// Whether a button (its GetAsyncKeyState) went down since the last look: down now and not then, or pressed and let go
    /// between the two.
    internal static bool Pressed(short state, ref bool down)
    {
        bool was = down;
        down = (state & 0x8000) != 0;
        return down ? !was : (state & 1) != 0;
    }

    private static bool OnAnotherProgram() =>
        Win32.GetCursorPos(out var at) && Win32.GetWindowThreadProcessId(Win32.WindowFromPoint(at), out uint owner) != 0 && owner != Environment.ProcessId;
}
