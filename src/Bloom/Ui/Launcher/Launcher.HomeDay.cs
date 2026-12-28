using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    /// The same command picker on the header and among the editing tools.
    internal void ChooseHomeCommands() => PickCommands();

    /// With no provider pinned the home picture and the press follow Tab, including an answer left running.
    internal string HomeAssistant(string? side)
    {
        var last = QuickPending ? thread : host.TabThread;
        if (last is not null && (T3Session.On || side is null || AiModels.Provider(last.Model) == side)) return last.Model;
        return T3Session.On ? Settings.Current.T3Pick ?? AiModels.T3Unset :
            side is "claude" or "chatgpt" or "omp" or "api" ? AiModels.DefaultModel(side) : AiModels.DefaultModel();
    }

    internal void AskFromHome(string? side, bool pick = false)
    {
        var last = QuickPending ? thread : host.TabThread;
        if (!T3Session.On && side is not null && (last is null || AiModels.Provider(last.Model) != side))
        {
            var fresh = host.Chats.New();
            fresh.Model = HomeAssistant(side);
            fresh.Effort = AiModels.DefaultEffort(fresh.Model);
            ShowChat(fresh);
        }
        else if (QuickPending) ShowChat(thread!);
        else host.OpenChat(last);
        if (pick) PickModel();
    }
}
