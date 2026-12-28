using System.Collections.Generic;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The home's 명령 block: the commands Core\HomeCommands picks, those already on the home (a favorite, a recent one)
/// left out.
internal sealed partial class Engine
{
    /// `limit`: the first so many of them (0: all).
    private Section CommandsBlock(HashSet<string> shown, int limit)
    {
        var cmds = new Section(Tr("명령", "Command"))
        {
            Choice = () => Section2.Adder(Tr("고르기", "Choose"), Tr("명령 고르기", "Choose Commands"), host.Window.ChooseHomeCommands, G.Pen),
            Size = _ => HomeSpec.Between(2, 6, 4, 170, 2),
        };
        cmds.Lay = at => CommandGrid.Lay(cmds, at);
        foreach (var e in HomeCommands.Shown())
        {
            if (shown.Contains(e.Id)) continue;
            cmds.Items.Add(FromSys(e));
            if (cmds.Items.Count == limit) break;
        }
        return cmds;
    }
}
