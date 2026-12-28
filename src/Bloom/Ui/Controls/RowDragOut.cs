using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A result row, or a tool window's row for one, dragged out of Bloom into another program as what it stands for (RowDrag).
/// A press that moves less than a few pixels stays a click.
internal static class RowDragOut
{
    private static SmoothBorder? pressed, dragged;
    private static Point press;

    /// A result row is on its way: the launcher takes no drop of its own rows.
    public static bool Active => dragged is Row;

    /// `ended`: after a drag, whether something took it.
    public static void Attach(Row row, Action<bool> ended) => Attach(row, () => row.Item, ended);

    /// `item`: the result `row` stands for as it is pulled.
    public static void Attach(SmoothBorder row, Func<ResultItem?> item, Action<bool>? ended = null)
    {
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            pressed = row;
            press = e.GetPosition(row);
        };
        row.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        row.PreviewMouseMove += (_, e) =>
        {
            if (pressed != row || Mouse.Captured is not null) return; // a scroll bar in it is dragged itself
            var by = e.GetPosition(row) - press;
            if (Math.Abs(by.X) >= RowReorder.Threshold || Math.Abs(by.Y) >= RowReorder.Threshold) Start(row, item(), e, ended);
        };
        // pressed at its edge, the row is left before the drag's distance is reached
        row.MouseLeave += (_, e) =>
        {
            if (pressed == row) Start(row, item(), e, ended);
        };
    }

    /// The button is down now, whatever messages still wait.
    private static bool Held => (Win32.GetAsyncKeyState(SystemParameters.SwapButtons ? Win32.VK_RBUTTON : Win32.VK_LBUTTON) & 0x8000) != 0;

    private static void Start(SmoothBorder row, ResultItem? item, MouseEventArgs e, Action<bool>? ended)
    {
        pressed = null;
        if (e.LeftButton != MouseButtonState.Pressed || dragged is not null) return;
        if (item is null || RowDrag.Offered(item) is not (> 0 and var offered)) return;
        if (PresentationSource.FromVisual(row) is not HwndSource window) return;
        bool taken = false;
        dragged = row;
        row.PressLook?.Release(); // the press is a drag now: letting go over the row clicks nothing
        try
        {
            // not when it is gone since, or was let go while a slow drive was asked for it: it would be dropped wherever the
            // pointer is by now
            if (ShellDrag.DataOf(RowDrag.Paths(item)) is { } data && Held)
            {
                using var picture = (item.Data as RecentCapture)?.Open();
                if (picture is null || Held) taken = ShellDrag.Run(window.Handle, data, offered);
            }
        }
        catch (Exception x)
        {
            Log.Error("drag a result out", x);
        }
        finally
        {
            dragged = null;
        }
        ended?.Invoke(taken);
    }
}
