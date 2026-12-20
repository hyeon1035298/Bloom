using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private bool paintingHome, restoreActivation;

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
            Render(sections, null);
            int version = renderVersion;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready() || version != renderVersion) return;
            UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!Ready() || version != renderVersion || Handle == IntPtr.Zero
                || Win32.MonitorFromWindow(Handle, 0 /* no fallback */) != IntPtr.Zero) return;
            restoreActivation = ShowActivated;
            paintingHome = true;
            ShowActivated = false;
            Glass.Cloak(Handle, true);
            Show();
            if (paintingHome) Glass.PaintHidden(Handle, FinishHomeFrame);
        }
        catch (Exception e)
        {
            CancelHomeFrame();
            Log.Error("prepare first home", e);
        }
    }

    private void FinishHomeFrame()
    {
        if (IsVisible) Hide();
        ShowActivated = restoreActivation;
        paintingHome = false;
    }

    private void CancelHomeFrame()
    {
        if (!paintingHome) return;
        Glass.ForgetFrame(Handle);
        FinishHomeFrame();
        Glass.Cloak(Handle, false);
    }
}
