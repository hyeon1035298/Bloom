using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Addons;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set taskbar`: 설정 > 애드온 as a dev copy shows it (hosts never start there), then with the switch on and
/// the statuses a real host reports drawn in place of the dev one — in both themes and the run's language.
internal static partial class Captures
{
    private static async Task TaskbarScreens(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var addon = AddonHub.Taskbar;
        var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        sw.Show();
        foreach (string theme in new[] { "light", "dark" })
        {
            Theme.Apply(theme);
            addon.QaStatus = null;
            Settings.Current.AddonsOn.Remove(addon.Id);
            await TaskbarShot(sw, Path.Combine(dir, $"{l}-{theme}-taskbar-dev.png"));
            Settings.Current.AddonsOn.Add(addon.Id); // this dev copy's own settings only; nothing starts from it
            foreach (var (name, status) in new[]
            {
                ("symbols", new AddonStatus(AddonState.Starting, 42)), ("running", new AddonStatus(AddonState.Running)), ("safe-mode", new AddonStatus(AddonState.SafeMode)),
                ("ported", new AddonStatus(AddonState.Running, -1, RunningNote.Ported)), ("stand-in", new AddonStatus(AddonState.Running, -1, RunningNote.StandIn)),
                ("pdb-missing", new AddonStatus(AddonState.PdbMissing)),
                ("port-crashed", new AddonStatus(AddonState.PortCrashed)),
            })
            {
                addon.QaStatus = status;
                await TaskbarShot(sw, Path.Combine(dir, $"{l}-{theme}-taskbar-{name}.png"));
            }
            // its own page, running: the head, the keys to its groups and the first of them
            addon.QaStatus = new AddonStatus(AddonState.Running);
            await TaskbarShot(sw, Path.Combine(dir, $"{l}-{theme}-taskbar-page.png"), SettingsView.AddonPageKey(addon.Id));
        }
        addon.QaStatus = null;
        Settings.Current.AddonsOn.Remove(addon.Id);
        sw.Close();
    }

    private static async Task TaskbarShot(SettingsWindow sw, string file, string page = "addons")
    {
        sw.Page(page);
        await Task.Delay(300);
        await sw.Dispatcher.InvokeAsync(() => sw.Capture(file), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    /// `--qa-set addons`: 설정 > 애드온 for the catalog's add-ons besides the taskbar one and the ones in this dev copy's
    /// user-addons folder, as a dev copy shows them, then with the statuses a real host reports drawn in their place, and
    /// with downloads on their way.
    private static async Task AddonScreens(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var list = AddonHub.Listed.Concat(AddonHub.Users).ToList();
        if (list.Count == 0) return;
        var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        sw.Show();
        foreach (string theme in new[] { "light", "dark" })
        {
            Theme.Apply(theme);
            foreach (var (name, status) in new (string, AddonStatus?)[] { ("dev", null), ("running", new AddonStatus(AddonState.Running)), ("windhawk", new AddonStatus(AddonState.Windhawk)), ("stopped", new AddonStatus(AddonState.Stopped)),
                         ("host-failed", new AddonStatus(AddonState.Stopped, HostMessage: "the server stopped: the address is in use")) })
            {
                foreach (var a in list) a.QaStatus = status;
                var file = Path.Combine(dir, $"{l}-{theme}-addons-{name}.png");
                if (name == "running" && Paths.IsDev && host.Opt.Demo && host.Opt.NoHook && host.Opt.NoTray)
                    await DirectorySheets(sw, list, file);
                else await TaskbarShot(sw, file);
            }
            foreach (var a in list) a.QaStatus = null;
            await AddonFetchShots(sw, list, Path.Combine(dir, $"{l}-{theme}-addons"));
        }
        sw.Close();
    }

    // A mock running state also needs its own on/off value. No host, download or setting is invoked.
    private static async Task DirectorySheets(SettingsWindow sw, List<Addon> list, string path)
    {
        var taskbar = AddonHub.Taskbar;
        var before = (taskbar.QaStatus, Settings.Current.AddonsOn);
        var installed = list.Prepend(taskbar).Where(a => !a.User && a.Manifest is not null && !a.Broken).ToArray();
        try
        {
            taskbar.QaStatus = new AddonStatus(AddonState.Running);
            Settings.Current.AddonsOn = installed.Select(a => a.Id).ToList();
            await TaskbarShot(sw, path);
            foreach (var addon in installed)
            {
                var icon = Seen<InvokeBorder>(sw.ViewForQa).Single(b => AutomationProperties.GetAutomationId(b) == "addon-details-" + addon.Id);
                Invoke(icon);
                await Task.Delay(320);
                if (sw.QuickAddon is not { } sheet || sheet.Id != addon.Id || sheet.ActualHeight < 1)
                    throw new System.InvalidOperationException("The add-on preview did not open.");
                sw.Capture(Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "-" + addon.Id + ".png"));
                Invoke(sheet.CloseButton);
                await sw.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                if (sw.QuickAddon is not null || !icon.IsVisible) throw new System.InvalidOperationException("Lost the directory.");
            }
        }
        finally
        {
            sw.CloseQuickAddon();
            (taskbar.QaStatus, Settings.Current.AddonsOn) = before;
        }

        static void Invoke(InvokeBorder b) =>
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(b).GetPattern(PatternInterface.Invoke)!).Invoke();
    }

    /// The downloads, none of them real: one that began, one part of the way, one that failed; the page of the second; and
    /// what the button over the list found.
    private static async Task AddonFetchShots(SettingsWindow sw, List<Addon> list, string name)
    {
        if (list.Count < 3) return;
        list[0].Fetch.Begin();
        list[1].Fetch.Begin();
        list[1].Fetch.Report(1_730_000, 4_120_000);
        list[2].Fetch.Begin();
        list[2].Fetch.End(AddonFailure.Network);
        await TaskbarShot(sw, $"{name}-fetching.png");
        await TaskbarShot(sw, $"{name}-page-fetching.png", SettingsView.AddonPageKey(list[1].Id));
        foreach (var a in list.Take(3)) a.Fetch.End(null);
        sw.ViewForQa.AddonFoundForQa(SettingsView.AddonCheckText([new(Tr("커피", "Coffee"), "0.1.9", "0.1.10", null, false), new(Tr("메모리 정리", "Memory Clean"), "0.4.0", "0.4.0", "0.4.1", true)], true));
        await TaskbarShot(sw, $"{name}-found.png");
        sw.ViewForQa.AddonFoundForQa(null);
    }
}
