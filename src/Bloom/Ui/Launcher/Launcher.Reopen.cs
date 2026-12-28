using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    // Set on dismissal and by PrepareNextHome, not by the hidden startup frame. A redraw while hidden (e.g. a theme
    // change) or a change to the settings means the next opening needs the normal path through Go.
    private (int Draw, int Settings)? hiddenHome;

    /// What was chosen in a search starts first.
    private static readonly TimeSpan AfterChosen = TimeSpan.FromMilliseconds(400);

    /// Hidden from a search or a tool, whose list is gone by now: the next opening shows the home. It is laid out here,
    /// once and a step at a time, so that opening only has to show it. An opening that comes first takes the normal path.
    internal async Task PrepareNextHome()
    {
        int last = openings;
        bool Ready() => last == openings && !IsVisible && !host.Quitting && !Dispatcher.HasShutdownStarted;
        try
        {
            await Task.Delay(AfterChosen);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready()) return;
            Go(Mode.Root);
            int drawn = renderVersion;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready() || drawn != renderVersion) return;
            UpdateLayout();
            hiddenHome = (renderVersion, Settings.Version);
        }
        catch (Exception e)
        {
            Log.Error("prepare next home", e);
        }
    }

    internal bool CanReopenHome(double dpi) =>
        hiddenHome == (renderVersion, Settings.Version) && Mode == Mode.Root && box.Text.Length == 0 &&
        !HomeEditing && !Held && drawTo is null && homeGrid.Whole && home is { Count: > 0 } && HoldsHome() &&
        homeGrid.Sheet is { Live: true } sheet && sheet.Window == BodySize &&
        VisualTreeHelper.GetDpi(this).PixelsPerInchX == dpi && homeLook == HomeLook();

    private bool ReopenHome(int? display)
    {
        if (hiddenHome is null) return false;
        var monitor = TargetMonitor(display);
        var info = new Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Win32.MONITORINFO>() };
        if (Win32.GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || !CanReopenHome(dpi) ||
            !Win32.GetMonitorInfo(monitor, ref info) || !Win32.GetWindowRect(Handle, out var rect)) return false;
        var size = LauncherSize.Fit(Settings.Current.Width, Settings.Current.Height, dpi / 96.0 * Theme.Scale, info.rcWork);
        if (size != (rect.Right - rect.Left, rect.Bottom - rect.Top)) return false;

        // Input can arrive before the live rows. Start on the first favorite or row of the page actually shown.
        ScrollGlide.End(scroll);
        if (strips.Count > 0)
        {
            var (icons, cell) = FirstIcon();
            SelectIcon(icons, cell, false);
        }
        else Select(0, false);
        scroll.ScrollToTop();
        int v = ++renderVersion;
        afterReveal = () =>
        {
            if (!LiveHome(v)) return;
            var fresh = Engine.Root("");
            if (LiveHome(v)) UpdateLiveHome(fresh);
        };
        return true;
    }

    private bool LiveHome(int v)
    {
        if (v != renderVersion || !IsShowing || Mode != Mode.Root || box.Text.Length != 0 || HomeEditing || home is null) return false;
        if (!Held) return true;
        refreshAfterHold = true;
        return false;
    }

    /// Each turn updates one block on the existing page. A block arriving or going away needs a new page;
    /// changing its contents does not, even if it now has more rows than there is room for.
    internal void UpdateLiveHome(List<Section> fresh)
    {
        int v = renderVersion;
        var shown = ShownSections(fresh);
        sections = fresh;
        if (home is null || !shown.Select(s => s.HomeKey).SequenceEqual(home.Select(b => b.HomeKey)) || homeGrid.Sheet is not { } sheet)
        {
            Render(fresh, Selected?.Id, keepScroll: true, convert: true);
            return;
        }
        RenderSlices.Run(Dispatcher, 0, shown.Count, i =>
        {
            var s = shown[i];
            sheet.ReplaceContents(s);
            var key = BlockKey(s, sheet);
            var id = Selected?.Id;
            var icons = inStrip ? strip : null;
            var row = sel >= 0 && sel < rows.Count ? rows[sel] : null;
            if (!UpdateBlock(i, s, key, live: true)) return;
            IndexHome();
            // Keep the same control where possible: an item can appear in both a strip and a list.
            if (icons is not null && strips.FindIndex(p => p.Icons == icons) is >= 0 and var at)
                stripOn = at;
            else if (row is not null && rows.IndexOf(row) is >= 0 and var index)
                sel = index;
            else
            {
                int previous = sel;
                (inStrip, sel) = (false, -1);
                int keep = id is null ? -1 : rows.FindIndex(r => r.Item?.Id == id);
                var keepIcon = FindIcon(id);
                if (strips.Count > 0 && (keep < 0 || icons is not null && keepIcon is not null))
                {
                    var (st, cell) = keepIcon ?? FirstIcon();
                    SelectIcon(st, cell, false);
                }
                else if (rows.Count > 0) Select(keep < 0 ? previous : keep, false);
                else UpdateChrome();
            }
            if (numbersShown) ShowNumbers(true);
        }, () => LiveHome(v), maxSteps: 1);
    }
}
