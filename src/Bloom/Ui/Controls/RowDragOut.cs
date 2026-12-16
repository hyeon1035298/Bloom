using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// A result row dragged out of the launcher as the program it stands for (ResultItem.DragPath), the way a Start menu
/// entry is: on the taskbar Windows pins it, on the desktop it makes a shortcut. Only a link is offered, so no drop
/// moves or copies the program's own files. A press that moves less than a few pixels stays a click.
internal static class RowDragOut
{
    private static Row? pressed;
    private static Point press;

    /// A row is on its way: the launcher takes no drop of its own rows.
    public static bool Active { get; private set; }

    /// `dropped`: after a drop that something took.
    public static void Attach(Row row, Action dropped)
    {
        row.PreviewMouseLeftButtonDown += (_, e) =>
        {
            pressed = row;
            press = e.GetPosition(row);
        };
        row.PreviewMouseLeftButtonUp += (_, _) => pressed = null;
        row.PreviewMouseMove += (_, e) =>
        {
            if (pressed != row) return;
            var by = e.GetPosition(row) - press;
            if (Math.Abs(by.X) >= RowReorder.Threshold || Math.Abs(by.Y) >= RowReorder.Threshold) Start(row, e, dropped);
        };
        // pressed at its edge, the row is left before the drag's distance is reached
        row.MouseLeave += (_, e) =>
        {
            if (pressed == row) Start(row, e, dropped);
        };
    }

    private static void Start(Row row, MouseEventArgs e, Action dropped)
    {
        pressed = null;
        if (e.LeftButton != MouseButtonState.Pressed || Active) return;
        if (row.Item?.DragPath is not { } path || PresentationSource.FromVisual(row) is not HwndSource window) return;
        bool taken;
        Active = true;
        try
        {
            taken = ShellCom.DragLink(window.Handle, path);
        }
        catch (COMException x)
        {
            Log.Error("drag a result out", x);
            return;
        }
        finally
        {
            Active = false;
        }
        if (taken) dropped();
    }
}
