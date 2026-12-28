using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

/// The launcher can still snap to the lower edge of a whole block while the window is being sized.
internal sealed partial class Launcher
{
    private const int WmszTop = 3, WmszTopRight = 5, WmszBottom = 6, WmszBottomRight = 8;

    /// How much higher the window is than the room the home is seen in (dip), as its sizing began; null: no home shows.
    private double? overHome;

    private void BeginEdge()
    {
        Win32.GetWindowRect(Handle, out var r);
        overHome = Mode == Mode.Root && EmptyLine ? (r.Bottom - r.Top) / HandScale - BodySize.Height : null;
    }

    /// The launcher is about to be `rect` large, sized by its side `edge` (WM_SIZING): an upper or lower edge near to where
    /// the home's blocks, or some of them, would end goes there. Whether it did.
    private bool SnapEdge(int edge, IntPtr rect)
    {
        if (overHome is not { } over || edge is not (>= WmszTop and <= WmszTopRight or >= WmszBottom and <= WmszBottomRight)) return false;
        var r = Marshal.PtrToStructure<Win32.RECT>(rect);
        double scale = HandScale, seen = (r.Bottom - r.Top) / scale - over;
        if (HomeSnap.Nearest(seen, HomeEnds(seen), HomeSnap.WindowNear) is not { } to) return false;
        int high = (int)Math.Ceiling((to + over) * scale);
        if (high < LauncherSize.MinHeight * scale) return false;
        if (edge >= WmszBottom) r.Bottom = r.Top + high;
        else r.Top = r.Bottom - high;
        Marshal.StructureToPtr(r, rect, false);
        return true;
    }

    /// The heights of the room the home is seen in, near `seen`, at which one of its blocks ends with it as it is scrolled
    /// now. The blocks take the room there is, so an end counts only where they come to the same one with
    /// the room it asks for.
    private (HomeSheet Sheet, int Room, bool Aligned)? edgeTried;

    private List<double> HomeEnds(double seen)
    {
        if (homeGrid.Sheet is not { } sheet) return [];
        // Giving a module to the window can give it to a list, too. Snap only if a block still ends there.
        double up = scroll.VerticalOffset;
        int room = HomeGrid.Room(seen + up + HomeGrid.Module / 2);
        double stop = HomeGrid.High(room) + 2 * HomeGrid.Ends - up;
        if (Math.Abs(stop - seen) > HomeSnap.WindowNear) return [];
        if (edgeTried is not { } tried || tried.Sheet != sheet || tried.Room != room)
        {
            if (sheet.Shown.Tree is not { } tree) return [];
            var fit = sheet.Fit with { Room = room };
            var frame = HomeFrame.Of(tree, sheet.Page.In(fit, tree), fit.Track);
            edgeTried = (sheet, room, frame.Blocks([]).Any(p => Math.Abs(p.Frame.Box.Bottom - HomeGrid.High(room)) < 1));
        }
        return edgeTried.Value.Aligned ? [stop] : [];
    }

    /// QA and tests: how high the launcher would come to be, sized by its lower edge to `height` (dip, before Bloom's zoom).
    public double EdgeForQa(double height)
    {
        BeginEdge();
        double scale = HandScale;
        IntPtr rect = Marshal.AllocHGlobal(Marshal.SizeOf<Win32.RECT>());
        try
        {
            Marshal.StructureToPtr(new Win32.RECT { Bottom = (int)Math.Round(height * scale), Right = (int)Math.Round(Width * scale) }, rect, false);
            SnapEdge(WmszBottom, rect);
            return Marshal.PtrToStructure<Win32.RECT>(rect).Bottom / scale;
        }
        finally
        {
            Marshal.FreeHGlobal(rect);
        }
    }
}
