using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set sidebar`: the launcher's sidebar with the usual entries, its tick list open, three entries taken off and
    /// two put on, the chat view its quick AI entry opens, and the least launcher it stays open in.
    private static async Task SidebarScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the sidebar scenes.");
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands);
        InvokeBorder Button(string name) => Seen<InvokeBorder>(w.FrameForQa).Single(b => b.IsVisible && AutomationProperties.GetName(b) == name);
        void Press(string name) => ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(Button(name)).GetPattern(PatternInterface.Invoke)!).Invoke();
        try
        {
            (s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands) = (UiStyle.DefaultKey, false, null);
            UiStyle.RaiseChanged();
            Theme.Apply("dark");
            (w.Width, w.Height) = (1184, 700);
            await Shot(w, dir, "sidebar-1-usual", Mode.Root, "");
            Press(Tr("명령 고르기", "Choose Commands"));
            await Task.Delay(400);
            await Snap(w, dir, "sidebar-2-choosing");
            w.CloseActionsForQa();
            foreach (string id in new[] { "cmd:board", "cmd:color", "cmd:player" }) SidebarCommands.Set(id, false);
            foreach (string id in new[] { "calc", "cmd:capture" }) SidebarCommands.Set(id, true);
            await Shot(w, dir, "sidebar-3-edited", Mode.Root, "");
            Press(Tr("빠른 AI", "Quick AI"));
            await Task.Delay(400);
            if (w.Mode != Mode.Chat) throw new InvalidOperationException("The sidebar's quick AI did not open the launcher's chat.");
            await Snap(w, dir, "sidebar-4-chat");
            (w.Width, w.Height) = (Launcher.SidebarFrom, 700);
            await Shot(w, dir, "sidebar-5-narrow", Mode.Root, "");
            w.Height = LauncherSize.MinHeight;
            await Shot(w, dir, "sidebar-6-least", Mode.Calendar, "");
        }
        finally
        {
            w.Go(Mode.Root);
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands) = saved;
            UiStyle.RaiseChanged();
        }
    }
}
