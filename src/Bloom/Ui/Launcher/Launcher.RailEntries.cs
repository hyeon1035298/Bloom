using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The rail's own entries (Core\SidebarCommands.cs): what a press on one does, and how the list is edited on the rail.
internal sealed partial class Launcher
{
    /// The launcher view the rail's entry `id` opens; the entry is drawn as chosen while that view shows. Null: it opens
    /// none here. The AI chat, the board and the tools are the launcher's own from the rail, and windows from everywhere
    /// else (Host.RunCommand, ToolDock).
    private static Mode? RailViewOf(string id) => id switch
    {
        "cmd:ai" => Mode.Chat,
        "cmd:board" => Mode.Board,
        "cmd:notes" => Mode.Notes,
        "cmd:player" => Mode.Player,
        "calc" => Mode.Calc,
        "keys" => Mode.Keys,
        _ => Host.ViewOf(id),
    };

    /// The press on the rail that runs now: the side of the chosen entry the pressed one lies on, and when it was made.
    /// The view it opens steps in from that side (Go). Null: what opens a view now is something else.
    private (int Side, long At)? railPress;

    /// `run`, what a press on `row` does, where that opens a view of the launcher.
    private void TurnFromRail(InvokeBorder row, Action run)
    {
        railPress = (railItems!.SideOf(row), Stopwatch.GetTimestamp());
        try { run(); }
        finally { railPress = null; }
    }

    /// What a press on the rail's entry `id` does. Every entry goes through here.
    private void RunRailEntry(string id)
    {
        if (Host.ViewOf(id) is not null || RailViewOf(id) is not { } view) host.RunCommand(id);
        else if (view == Mode.Chat) OpenRailChat();
        else if (view == Mode.Board) OpenRailBoard();
        else if (view == Mode) FocusBox(); // the tool already open stays as it is
        else Go(view);
    }

    /// The conversation Tab goes to from an empty line: the quick one still running or not looked at yet, else the one Tab
    /// picks up. The chat already open stays as it is, with what is typed in it.
    private void OpenRailChat()
    {
        if (Mode == Mode.Chat) FocusBox();
        else AskFromHome(null);
    }

    /// The board already open stays as it is.
    private void OpenRailBoard()
    {
        if (Mode == Mode.Board) FocusBox();
        else host.ShowRecentBoard();
    }

    private void MoveRailEntry(string id, string? before)
    {
        SidebarCommands.MoveBefore(id, before);
        UpdateRail();
    }

    private void OpenRailEntryMenu(string id, FrameworkElement row) =>
        Choose(SidebarCommands.Offered().Find(e => e.Id == id).Title,
        [
            new ActionItem { Title = Tr("빼기", "Remove"), Glyph = G.Minus, StayOpen = true, Run = () => TurnRailEntry(id, false) },
        ], row);

    private void TurnRailEntry(string id, bool on)
    {
        SidebarCommands.Set(id, on);
        UpdateRail();
    }

    /// The + of the rail: a tick puts an entry on it, a second press takes it off.
    private void PickRailEntries(int at = 0)
    {
        railHost.UpdateLayout(); // the + of a rail drawn anew has its place before the list opens beside it
        TickCommands(SidebarCommands.Offered().Select(e =>
        {
            bool on = SidebarCommands.Has(e.Id);
            return new ActionItem { Title = e.Title, Glyph = e.Glyph, On = on, Run = () => TurnRailEntry(e.Id, !on) };
        }), railAdd, at, PickRailEntries);
    }
}
