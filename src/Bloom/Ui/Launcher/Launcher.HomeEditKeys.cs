using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Bloom.Core;

namespace Bloom.Ui;

/// Arrows move a block, with Shift its edges. Tab chooses the next one, Enter opens its tools.
/// Esc puts back what is held, then lets go of the chosen block, then ends 홈 편집. Those in the drawer: DrawerKey.
internal sealed partial class Launcher
{
    /// A key pressed while the home is edited; false: it does what it does anywhere. What would run a favorite or act on a
    /// chosen row does nothing here.
    private bool EditKey(Key key, bool ctrl, bool shift, bool alt = false)
    {
        var (dx, dy) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
        // nothing changes while another home is shown, or a block or an edge is in the mouse's hand
        if ((tried is not null || Busy) && ((dx, dy) != (0, 0) || key is Key.Delete or Key.Enter || key is Key.Z or Key.Y && ctrl)) return true;
        if ((dx, dy) != (0, 0))
        {
            if (ChosenBlock is null || alt && !shift) ChooseBeside(dx, dy);
            else if (shift) SizeChosen(dx, dy, ctrl, alt);
            else MoveChosen(dx, dy);
            return true;
        }
        switch (key)
        {
            case Key.Tab when !ctrl:
                if (editedBlocks.Count > 0)
                {
                    int n = ChosenBlock is { } here ? editedBlocks.IndexOf(here) : shift ? 0 : -1;
                    ChooseBlock(editedBlocks[(n + (shift ? -1 : 1) + editedBlocks.Count) % editedBlocks.Count].Key);
                    BringChosen();
                }
                return true;
            case Key.Z when ctrl && !shift:
                UndoHome();
                return true;
            case Key.Z or Key.Y when ctrl:
                RedoHome();
                return true;
            case Key.Enter when ChosenBlock is { } block:
                if (shift && homeGrid.Sheet?.Members(block.Key).Count > 1) SelectPlate(block.Key);
                else ShowBlockMenu(block.Key);
                return true;
            case Key.Delete when !ctrl && ChosenKeys is { Count: > 0 } keys:
                TakeOff(keys);
                return true;
            case Key.PageUp:
                scroll.PageUp();
                return true;
            case Key.PageDown:
                scroll.PageDown();
                return true;
            case Key.Enter or Key.Delete:
            case >= Key.D1 and <= Key.D9 or Key.D or Key.S or Key.W or Key.C when ctrl:
                return true;
        }
        return false;
    }

    /// Esc while the home is edited, one thing at a time.
    internal void EditForQa(Key key, bool shift = false) => EditKey(key, false, shift);

    internal void CancelEditForQa()
    {
        EditEscape();
        if (inHand is { GivenUp: true }) LetGo();
    }

    private void EditEscape()
    {
        if (blockMenu is not null)
        {
            CloseBlockMenu();
            return;
        }
        if (GiveUp()) return;
        if (chosen is not null) ChooseBlock(null);
        else ToggleHomeEdit();
    }

    /// The next block on that side chosen, by where the blocks are on the screen; with none chosen, the first.
    private void ChooseBeside(int dx, int dy)
    {
        UpdateLayout(); // drawn anew by the key before this one
        var blocks = new List<EditedBlock>();
        var boxes = new List<Rect>();
        foreach (var b in editedBlocks)
        {
            if (BoxOf(b) is not { } box || OutlineOf(box).At is not { IsEmpty: false } at) continue;
            blocks.Add(b);
            boxes.Add(at);
        }
        if (blocks.Count == 0) return;
        int now = ChosenBlock is { } chose ? blocks.IndexOf(chose) : -1;
        int to = now >= 0 ? HomeWalk.Step(boxes, now, dx, dy) : boxes.IndexOf(boxes.OrderBy(b => b.Y).ThenBy(b => b.X).First());
        ChooseBlock(blocks[to].Key);
        BringChosen();
    }

    /// The chosen block a place up or down, or to the column beside; a part of several goes alone.
    private void MoveChosen(int dx, int dy)
    {
        if (ChosenBlock is not { } block || homeGrid.Sheet is not { } sheet) return;
        var side = dx < 0 ? HomeSide.Left : dx > 0 ? HomeSide.Right : dy < 0 ? HomeSide.Above : HomeSide.Below;
        if (sheet.Lift(ChosenPlate ?? [block.Key]) is not { } held || HomePlanKeys.Onward(held, side) is not { } home) return;
        ChangeHome(sheet, block.Key, home, "move");
        BringChosen();
    }

    /// The chosen block's own edge, or (`both`) the gap at it, one row or one track on: the lower and the right one, the left one
    /// where there is no other.
    private void SizeChosen(int dx, int dy, bool fine, bool both)
    {
        if (homeGrid.Sheet is not { } sheet || EdgesOf is not { Count: > 0 } own || Grips is not { } there) return;
        bool level = dy != 0;
        if ((both ? there.Beyond(own, level) : level ? there.Foot(own) : there.Side(own, right: true) ?? there.Side(own, right: false)) is not { } grip) return;
        // The arrow says whether the block grows: an edge before it goes the other way.
        bool leads = !level && !grip.Upright[0].Before.Any(own.Contains);
        var line = new HomeStretch(grip);
        var next = line.Step(dx + dy > 0 != leads, fine);
        ChangeHome(sheet, ChosenBlock!.Key, next, "size");
        BringChosen();
        ShowStop(line.Stop);
    }
}
