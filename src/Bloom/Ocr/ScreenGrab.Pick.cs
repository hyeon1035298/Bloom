using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.Ocr;

/// Picking an area: the whole desktop frozen under one dimmed window per monitor (AreaOverlay), a window clicked or a
/// rectangle dragged on it (Esc cancels). With `draw` (화면 캡처) the screen stays frozen after the pick for the pen and
/// highlighter (DrawLayer).
internal static partial class ScreenGrab
{
    /// The picked rectangle and its final pixels (BGRA), or null when cancelled. With `draw`, Then
    /// is what the capture bar chose. 글자 복사 and 번역 keep the mosaic but skip the other ink.
    public static Task<PickedArea?> Pick(string hint, bool draw = false) => Run(hint, draw, null);

    /// A capture drawn on again: it lies on the frozen screen where it was taken from (`rect`), or in the middle of the
    /// pointer's monitor when that place is not on the screens any more, with the drawing tools open. The rest is as
    /// after a pick, on the capture's own pixels.
    public static Task<PickedArea?> DrawOn(ScreenRect rect, byte[] bgra, bool covered = false) => Run("", true, (rect, bgra, covered));

    private static Task<PickedArea?> Run(string hint, bool draw, (ScreenRect rect, byte[] bgra, bool covered)? laid)
    {
        var owner = Dispatcher.CurrentDispatcher;
        var preferences = DrawPreferences.Capture();
        var theme = DrawTheme.Capture();
        var persist = DrawPreferences.PersistOn(owner, changed => changed.Save());
        return CaptureDispatcher.Run(abort => PickOnDispatcher(hint, draw, laid, preferences, theme, persist, abort));
    }

    private static async Task<PickedArea?> PickOnDispatcher(string hint, bool draw, (ScreenRect rect, byte[] bgra, bool covered)? laid,
        DrawPreferences preferences, DrawTheme theme, Action<DrawPreferences> persist, CancellationToken abort)
    {
        int vx = Win32.GetSystemMetrics(76), vy = Win32.GetSystemMetrics(77), vw = Win32.GetSystemMetrics(78), vh = Win32.GetSystemMetrics(79);
        var desktop = GrabDesktop(new ScreenRect(vx, vy, vw, vh));
        if (desktop is null) return null;
        var done = new TaskCompletionSource<(ScreenRect rect, string? then)?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var windows = new List<Window>();
        void CloseWindows()
        {
            foreach (var w in windows.ToArray())
                try { w.Close(); }
                catch (InvalidOperationException) { /* already closing */ }
        }
        void Finish(ScreenRect? r, string? then = null)
        {
            // done first: closing an overlay deactivates it, and its Deactivated calls back in here
            if (!done.TrySetResult(r is { } x && then != "" ? (x, then) : null)) return;
            CloseWindows();
        }
        // Only CaptureDispatcher cancels this token, on this same STA after a routed-input callback fails.
        using var cancellation = abort.Register(() => Finish(null));
        try
        {
            var monitors = MonitorsNow();
            if (monitors.Count == 0) return null;
            var boxes = monitors.ConvertAll(m => m.box);
            Win32.GetCursorPos(out var cur);
            var targets = laid is null ? AreaTargets.Now(boxes) : new AreaTargets(boxes, []); // the windows as they are in the picture
            ScreenRect? place = laid is { } capture ? PlaceOf(capture.rect, boxes, cur) : null;
            if (place is { } at) Lay(desktop, new ScreenRect(vx, vy, vw, vh), at, laid!.Value.bgra);
            var board = new PickBoard(targets, draw, r => Finish(r), place);
            board.Move(cur.X, cur.Y); // what is under the pointer is lit as the overlays open
            DrawLayer Start(System.Windows.Controls.Canvas canvas, Rect sel, Size room, IReadOnlyList<Rect> keepOff) =>
                new(canvas, sel, room, then => Finish(board.Area, then), preferences, theme, changed =>
                {
                    preferences = changed; // a new area on another monitor goes on with the same tool
                    persist(changed);
                }, keepOff, laid is not null, desktop, new Point(board.Host.X - vx, board.Host.Y - vy), laid?.covered == true);
            foreach (var (box, work, island) in monitors)
            {
                var view = new AreaView(desktop, box, new Point(vx, vy), board, hint, theme, draw ? Start : null, work, island);
                windows.Add(AreaOverlay.Over(box, view, board, () => Finish(null)));
            }
            foreach (var w in windows) w.Show();
            // the window under the mouse takes the keyboard (Esc)
            foreach (var w in windows)
                if (w.Tag is ScreenRect r && r.Has(cur.X, cur.Y))
                {
                    Unattended.Activate(w);
                    Win32.ForceForeground(new WindowInteropHelper(w).Handle);
                }
            var picked = await done.Task;
            if (picked is not { rect.IsEmpty: false } p) return null;
            var rect = p.rect;
            var px = laid?.bgra ?? Crop(desktop, rect.X - vx, rect.Y - vy, rect.Width, rect.Height);
            return board.Drawing?.FinishPick(rect, px, p.then) ?? new PickedArea(rect, px, p.then, false);
        }
        finally
        {
            CloseWindows();
            // the closed windows' last frame goes first, then the desktop's native buffers now rather than at a GC
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            LetGo(desktop);
            // what is left (the crop, the managed side of the windows) waits for a GC
            Core.MemoryTrim.AfterBigWork(draw ? "capture" : "Lens");
        }
    }

    /// Every monitor with its work area, and the island on it: in the frozen picture too, so the hint and the bar keep off it.
    private static List<(ScreenRect box, ScreenRect work, Rect? island)> MonitorsNow()
    {
        static ScreenRect Of(Win32.RECT r) => new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
        var monitors = new List<(ScreenRect, ScreenRect, Rect?)>();
        foreach (IntPtr mon in Launcher.Monitors())
        {
            var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
            if (Win32.GetMonitorInfo(mon, ref info)) monitors.Add((Of(info.rcMonitor), Of(info.rcWork), NoticeIsland.FindPixels(mon)));
        }
        return monitors;
    }

    /// Where a capture lies to be drawn on: where it was taken from, or in the middle of the pointer's monitor when part
    /// of that place is on no screen.
    internal static ScreenRect PlaceOf(ScreenRect taken, IReadOnlyList<ScreenRect> monitors, Win32.POINT pointer)
    {
        if (AreaMath.Whole(taken, monitors)) return taken;
        var on = monitors.FirstOrDefault(m => m.Has(pointer.X, pointer.Y), monitors[0]);
        return taken with { X = on.X + (on.Width - taken.Width) / 2, Y = on.Y + (on.Height - taken.Height) / 2 };
    }

    /// `bgra`, a picture as large as `at`, written into the desktop's picture there, before it is first drawn; what is off
    /// the desktop is left out.
    internal static void Lay(WriteableBitmap desktop, ScreenRect whole, ScreenRect at, byte[] bgra)
    {
        var part = AreaMath.Shared(at, whole);
        if (part.Width == 0) return; // not IsEmpty: that is an area too small to pick
        desktop.WritePixels(new Int32Rect(part.X - at.X, part.Y - at.Y, part.Width, part.Height), bgra, at.Width * 4, part.X - whole.X, part.Y - whole.Y);
    }
}
