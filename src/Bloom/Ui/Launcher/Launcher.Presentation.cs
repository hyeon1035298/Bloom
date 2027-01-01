using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ocr;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    // Show raises visibility and focus notifications synchronously, before the group owns a Glass claim.
    internal bool HoldingFirstFrame => paintingHome || opening;
    private bool showingGroup;

    private List<IntPtr> ShowGroup(int? display, Mode? into, string text)
    {
        var hwnd = new WindowInteropHelper(this).EnsureHandle();
        Glass.Cloak(hwnd, true);
        var monitor = TargetMonitor(display);
        bool remember = display is null;
        PlaceOn(monitor, remember, summon: true);
        // SetWindowPos can change both the DPI and the work-area cap. The body, not the previous
        // monitor's Width and Height, decides how the home is solved (including its first migration).
        UpdateLayout();
        var placed = LauncherBounds();
        if (into is { } view)
        {
            if (view is not Mode.Chat) Go(view, text);
        }
        else if (Mode == Mode.Chat) ResumeChat();
        else if (text.Length != 0 || !ResumeBoard() && !ReopenHome())
        {
            if (hiddenHome is not null) Glass.ForgetFrame(hwnd);
            Go(Mode.Root, text);
        }
        hiddenHome = null;
        if (openings == 1)
        {
            if (into is not null) ForgetHiddenFrame();
            else CheckFirstLayout();
        }
        SummonTrace.Mark("go");
        List<IntPtr> group = [hwnd];
        showingGroup = true;
        try
        {
            Show();
            if (!IsShowing) return group;
            // A first Show can reapply WPF's startup bounds. Do not fight a drag, the edit panel
            // or a later change of work area; those have their own placement paths.
            if (panel is null && !moving && WindowState == WindowState.Normal &&
                !placed.IsEmpty && placed != LauncherBounds()) PlaceOn(monitor, remember, summon: true);
            group.AddRange(host.Tools.LauncherShown());
        }
        finally
        {
            showingGroup = false;
        }
        SummonTrace.Mark("shown");
        return group;
    }

    private ScreenRect LauncherBounds() =>
        Win32.GetWindowRect(Handle, out var r) ? new(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : default;

    // A changed band, a late DPI notification or a newly loaded shell can leave the home one layout
    // behind the window. Finish that pass under the cloak, without changing the user's resize path.
    private void SettleLauncherLayout()
    {
        UpdateLayout();
        if (Mode != Mode.Root || box.Text.Length != 0 || Held || moving ||
            homeGrid.Sheet is not { Live: true } sheet || sheet.Window == BodySize) return;
        Refresh(true);
        UpdateLayout();
    }

    internal LauncherFrame CurrentFrame()
    {
        bool atHome = Mode == Mode.Root && box.Text.Length == 0;
        var settings = Settings.Current;
        return new(LauncherBounds(), VisualTreeHelper.GetDpi(this).PixelsPerInchX, Theme.Scale, Theme.Changes,
            Theme.Acrylic, (settings.GlassTransparency, settings.CardTransparency), Mode, body.RenderSize,
            atHome ? renderVersion : null, scroll.VerticalOffset,
            atHome && !Held && homeGrid.Sheet is { Live: true } sheet ? sheet.Window : null,
            !refitDue && frame.IsMeasureValid && frame.IsArrangeValid && body.IsMeasureValid && body.IsArrangeValid &&
            (!atHome || !homeGrid.IsVisible || homeGrid.IsMeasureValid && homeGrid.IsArrangeValid));
    }

    private void RevealGroup(List<IntPtr> group, int mine)
    {
        LauncherFrame? drawn = null;
        Dispatcher.BeginInvoke(() =>
        {
            if (mine != openings || !opening) return;
            SummonTrace.Mark("queued");
            SettleLauncherLayout();
            SummonTrace.Mark("layout");
        }, DispatcherPriority.Normal);

        void Step(string step)
        {
            if (mine != openings) return;
            SummonTrace.Mark(step); // "flushed" comes from the worker: only inspect WPF on the UI thread.
            if (step == "frame") drawn = CurrentFrame();
            if (step != "revealed" || !opening) return;
            opening = false;
            var rest = afterReveal;
            afterReveal = null;
            SummonTrace.End();
            if (mine != openings || !IsShowing) return;
            if (rest is not null)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (mine == openings && IsShowing) rest();
                }, DispatcherPriority.Background);
            }
            host.Tools.LauncherOpened();
        }

        // Rendering precedes the draw. Loaded, layout, input and theme changes can all run while
        // DWM catches up. A changed frame must go through composition again, not just UpdateLayout.
        bool Ready()
        {
            if (mine != openings || !IsShowing || moving || WindowState == WindowState.Minimized) return true;
            if (drawn is { } sent && sent.Matches(CurrentFrame())) return true;
            SummonTrace.Mark("relayout");
            SettleLauncherLayout();
            return false;
        }
        Glass.RevealAfterFrame(group, Step, Ready);
    }

    private void CancelOpening()
    {
        if (!opening) return;
        ++openings;
        opening = false;
        afterReveal = null;
        SummonTrace.Cancel();
        ForgetHiddenFrame();
        Glass.Cloak(Handle, false);
    }
}
