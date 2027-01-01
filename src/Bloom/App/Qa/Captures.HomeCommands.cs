using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set homecmd`: the home's 명령 block in 홈 편집: chosen, two commands taken off it, 명령 고르기 opened, one put
/// back; the block's commands after each step in homecmd.txt.
internal static partial class Captures
{
    private static async Task HomeCommandScreens(Host host, Launcher w, string dir)
    {
        Settings.Current.Home = null;
        Settings.Current.HomeCommands = null;
        Theme.Apply("dark");
        var log = new StringBuilder();
        void Note(string what) => log.AppendLine($"{what}: {string.Join(" ", HomeCommands.Shown().Select(e => e.Id))}");
        async Task Drawn()
        {
            w.Refresh(true);
            await Task.Delay(400);
            w.ScrollForQa(2000);
        }
        Note("defaults");
        await Shot(w, dir, "dark-c01-home", Mode.Root, "", 900);
        w.ToggleHomeEdit();
        w.ChooseForQa("commands");
        await Drawn();
        await Snap(w, dir, "dark-c02-edit");
        foreach (string id in new[] { "cmd:emoji", "cmd:recent" }) HomeCommands.Set(id, false);
        Note("two taken off");
        await Drawn();
        w.ChooseForQa(Home.CommandsKey);
        w.EditForQa(System.Windows.Input.Key.Enter);
        string pick = Tr("명령 고르기", "Choose Commands");
        if (w.BlockMenuForQa is { } menu && Descendants(menu).OfType<InvokeBorder>().FirstOrDefault(b => AutomationProperties.GetName(b) == pick) is { } tool)
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(tool).GetPattern(PatternInterface.Invoke)!).Invoke();
        else log.AppendLine("FAIL  no " + pick);
        await Task.Delay(400);
        await Snap(w, dir, "dark-c03-pick-open");
        w.CloseActionsForQa();
        HomeCommands.Set("cmd:emoji", true);
        Note("emoji put back");
        w.ToggleHomeEdit();
        await Drawn();
        await Snap(w, dir, "dark-c04-home-after");
        log.AppendLine($"kept: {Settings.Current.HomeCommands is { } p && p.Count == 1 && !p["cmd:recent"]}");
        File.WriteAllText(Path.Combine(dir, "homecmd.txt"), log.ToString());
        Settings.Current.HomeCommands = null;
    }
}
