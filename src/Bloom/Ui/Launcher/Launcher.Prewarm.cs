using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private bool paintingHome, restoreActivation;
    private (string? Key, int Column, int Span, double? Height, bool Folded, int Rows)[]? preparedLayout;

    // An equal HWND size does not mean the off-screen frame was the same home. In particular, the
    // calendar, recents and commands can arrive only on the first real opening.
    internal static (string? Key, int Column, int Span, double? Height, bool Folded, int Rows)[] HomeLayout(IEnumerable<Section> blocks) =>
        blocks.Select(s => (s.HomeKey, s.HomeColumn, s.HomeSpan, s.HomeHeight, s.Collapsed, s.Items.Count)).ToArray();

    private void CheckFirstLayout()
    {
        if (preparedLayout is not { } prepared) return;
        preparedLayout = null;
        if (Mode != Mode.Root || box.Text.Length != 0 || !prepared.SequenceEqual(HomeLayout(sections)))
            Glass.ForgetFrame(Handle);
    }

    private void ForgetHiddenFrame()
    {
        preparedLayout = null;
        hiddenHome = null;
        if (Handle != IntPtr.Zero) Glass.ForgetFrame(Handle);
    }

    /// WPF briefly needs a visible window to draw off-screen. It is not open for shortcuts, tools or live updates.
    internal bool IsShowing => IsVisible && !paintingHome;

    /// One pass only. Let input go first between the expensive steps; a real opening never waits for this pass.
    /// Summon still goes through Go, so changed rows, accounts and settings are read again at the usual time.
    internal async Task PrepareFirstHome()
    {
        bool Ready() => openings == 0 && !IsVisible && !host.Quitting && !Dispatcher.HasShutdownStarted
            && Mode == Mode.Root && box.Text.Length == 0 && !HomeEditing;
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready()) return;
            var first = Engine.InitialHome();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready()) return;
            sections = first;
            Render(sections, null, preparing: true);
            int version = renderVersion;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready() || version != renderVersion) return;
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready() || version != renderVersion || Handle == IntPtr.Zero
                || Win32.MonitorFromWindow(Handle, 0 /* no fallback */) != IntPtr.Zero) return;
            preparedLayout = HomeLayout(first);
            ShowHiddenFrame();
            if (paintingHome) Glass.PaintHidden(Handle, FinishHomeFrame);
        }
        catch (Exception e)
        {
            CancelHomeFrame();
            Log.Error("prepare first home", e);
        }
    }

    private void ShowHiddenFrame()
    {
        restoreActivation = ShowActivated;
        paintingHome = true;
        ShowActivated = false;
        Glass.Cloak(Handle, true);
        Show();
    }

    private void FinishHomeFrame()
    {
        if (!paintingHome) return;
        // A page with gaps is never the finished frame, even if a live block still has no rows to show.
        if (!homeGrid.Whole || homeGrid.Sheet is { Reserved: true }) Glass.ForgetFrame(Handle);
        if (IsVisible) Hide();
        ShowActivated = restoreActivation;
        paintingHome = false;
    }

    private void CancelHomeFrame()
    {
        if (!paintingHome) return;
        ForgetHiddenFrame();
        FinishHomeFrame();
        Glass.Cloak(Handle, false);
    }
}
