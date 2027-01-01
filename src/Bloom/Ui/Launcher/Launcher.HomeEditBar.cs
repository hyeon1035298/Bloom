using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The search line says 홈 편집 and holds the tools that change the whole home.
/// Typing still starts a search (OnText).
internal sealed partial class Launcher
{
    /// How much is seen of 되돌리기 while there is nothing to take back.
    private const double NothingToUndo = 0.45;

    private const double UndoGlyph = 13;

    private bool barEdits; // the line is dressed for 홈 편집
    private bool EditShelf => workspaceKey is { Shelf: true, Edit: true };
    private Segmented? headingChoice;
    private FrameworkElement? headingRow, saveNotice;
    private TextBlock? editHint, editKeys;
    private HomeStop editStop;

    private static string SavedAtOnce => Tr("바꾸면 바로 저장됩니다", "Changes are saved right away");

    /// What stopped the last arrow key.
    private void ShowStop(HomeStop stop)
    {
        editStop = stop;
        ShowEditHint();
    }

    /// What letting go or pulling there would do, or what stands in the way.
    private string EditWords()
    {
        if (HeldLine is { } s) return StopWords(s.Line.Stop) ?? (s.Free ? Tr("맞춤 끔", "Alignment off") : GripWords(s.Line.Grip));
        if (HeldBlock is { Moved: true } h) return HeldWords(h);
        if (pointedLong && pointed is { } grip) return GripWords(grip);
        return StopWords(editStop) ?? (chosen is null ? Tr("블록을 끌면 자리가, 블록 사이를 끌면 양쪽 크기가 바뀝니다", "Drag a block to move it, or the gap between blocks to resize both sides")
            : Tr("선택한 블록의 가장자리를 끌면 그 블록 크기만 바뀝니다", "Drag an edge of the selected block to resize only that block"));
    }

    private string HeldWords(Hold h)
    {
        if (h.Out) return !h.Tile ? Tr("놓으면 홈에서 빠집니다", "Drop to remove it from Home")
            : h.Entered ? Tr("놓으면 넣지 않습니다", "Drop here and it won’t be added") : Tr("넣을 자리로 끌어 놓으세요", "Drag it to where you want it");
        if (h.Swap is { Kept: not null }) return Tr("놓으면 서로 자리를 바꿉니다", "Drop to swap places");
        if (h.Over is { } over) return Tr($"놓으면 {Named(over)}에 겹칩니다", $"Drop to stack it on {Named(over)}");
        if (h.Swap is not null || h.Aim?.To is not { Keys: { Count: > 0 } keys } to || h.Aim.Held.Rest.Root is not { } rest)
            return h.Tile || h.Part is not null ? Tr("넣을 자리로 끌어 놓으세요", "Drag it to where you want it") : Tr("원래 자리입니다", "This is its original place");
        if (keys.Count == 1)
        {
            string name = Named(keys[0]);
            return to.Side switch
            {
                HomeSide.Above => Tr($"놓으면 {name} 위에 들어갑니다", $"Drop to place it above {name}"),
                HomeSide.Below => Tr($"놓으면 {name} 아래에 들어갑니다", $"Drop to place it below {name}"),
                HomeSide.Left => Tr($"놓으면 {name} 왼쪽에 들어갑니다", $"Drop to place it to the left of {name}"),
                _ => Tr($"놓으면 {name} 오른쪽에 들어갑니다", $"Drop to place it to the right of {name}"),
            };
        }
        if (rest.Is(keys))
            return to.Side switch
            {
                HomeSide.Above => Tr("놓으면 홈 전체 위에 들어갑니다", "Drop to place it above all of Home"),
                HomeSide.Below => Tr("놓으면 홈 전체 아래에 들어갑니다", "Drop to place it below all of Home"),
                HomeSide.Left => Tr("놓으면 홈 전체 왼쪽에 들어갑니다", "Drop to place it to the left of all of Home"),
                _ => Tr("놓으면 홈 전체 오른쪽에 들어갑니다", "Drop to place it to the right of all of Home"),
            };
        return to.Side switch
        {
            HomeSide.Above => Tr($"놓으면 블록 {keys.Count}개 위에 걸쳐 들어갑니다", $"Drop to place it above {keys.Count} blocks"),
            HomeSide.Below => Tr($"놓으면 블록 {keys.Count}개 아래에 걸쳐 들어갑니다", $"Drop to place it below {keys.Count} blocks"),
            HomeSide.Left => Tr($"놓으면 블록 {keys.Count}개 왼쪽에 걸쳐 들어갑니다", $"Drop to place it to the left of {keys.Count} blocks"),
            _ => Tr($"놓으면 블록 {keys.Count}개 오른쪽에 걸쳐 들어갑니다", $"Drop to place it to the right of {keys.Count} blocks"),
        };
    }

    private static string GripWords(HomeGrip grip) => (grip.Own.Count > 0, grip.Down, grip.Across) switch
    {
        (false, true, false) => Tr("위아래 블록의 높이를 함께 조절합니다", "Resizes the blocks above and below together"),
        (false, false, _) => Tr("양옆 블록의 너비를 함께 조절합니다", "Resizes the blocks on both sides together"),
        (false, _, _) => Tr("맞닿은 블록의 너비와 높이를 함께 조절합니다", "Resizes all blocks that meet here together"),
        (_, true, false) => Tr("이 블록의 높이만 조절합니다. 아래 블록은 따라옵니다", "Changes only this block’s height. The blocks below move along"),
        (_, false, _) => Tr("이 블록이 있는 구간의 너비만 조절합니다", "Changes the width only along this block"),
        _ => Tr("이 블록의 너비와 높이를 조절합니다", "Changes this block’s width and height"),
    };

    private static string? StopWords(HomeStop stop) => stop switch
    {
        HomeStop.Above => Tr("위 블록이 가장 작은 높이입니다", "The block above is at its shortest"),
        HomeStop.Level => Tr("이 줄의 블록이 가장 작은 높이입니다", "A block in this row is at its shortest"),
        HomeStop.Left => Tr("왼쪽 블록이 가장 작은 너비입니다", "The block on the left is at its narrowest"),
        HomeStop.Right => Tr("오른쪽 블록이 가장 작은 너비입니다", "The block on the right is at its narrowest"),
        HomeStop.Highest => Tr("블록이 가장 큰 높이입니다", "The block is at its tallest"),
        HomeStop.Longer => Tr("아래 블록이 가장 작은 높이라 홈이 길어집니다", "The blocks below are at their shortest, so Home gets longer"),
        HomeStop.PastBelow => Tr("바로 아래 블록이 가장 작은 높이라 그 아래 블록이 줄어듭니다", "The block below is at its shortest, so the one below it shrinks"),
        HomeStop.PastAbove => Tr("바로 위 블록이 가장 작은 높이라 그 위 블록이 줄어듭니다", "The block above is at its shortest, so the one above it shrinks"),
        HomeStop.PastRight => Tr("바로 오른쪽 블록이 가장 작은 너비라 그 옆 블록이 줄어듭니다", "The block on the right is at its narrowest, so the next one shrinks"),
        HomeStop.PastLeft => Tr("바로 왼쪽 블록이 가장 작은 너비라 그 옆 블록이 줄어듭니다", "The block on the left is at its narrowest, so the next one shrinks"),
        _ => null,
    };

    /// The keys that do something with what is in the hand. A finger has none.
    private string EditKeysWords() => finger is not null ? ""
        : HeldLine is not null ? Tr("Ctrl 맞춤 끄기   Esc 취소", "Ctrl to turn off alignment   Esc to cancel")
        : HeldBlock is not { Moved: true } h ? "" : CanSwap(h) && !h.Out ? Tr("Ctrl 자리 바꾸기   Esc 취소", "Ctrl to swap places   Esc to cancel") : Tr("Esc 취소", "Esc to cancel");

    private string Named(string key) => NameOf(KeysOf(key));

    private void ShowEditHint()
    {
        if (editHint is null || editKeys is null) return;
        string words = EditWords(), keys = EditKeysWords();
        if (editHint.Text != words) editHint.Text = words;
        HeadEnd.SetGives(editHint, inHand is { GivenUp: false } ? 0 : 2);
        if (editKeys.Text != keys) editKeys.Text = keys;
        editKeys.Visibility = keys.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        FitFooter();
    }

    /// The line's own words: nothing to type into while the home is edited, so no caret and no text cursor.
    private void DressEditBar()
    {
        bool editing = EditsInside || EditShelf;
        if (barEdits == editing) return;
        barEdits = editing;
        box.IsHitTestVisible = !barEdits;
        box.CaretBrush = barEdits ? Brushes.Transparent : Theme.P.Accent;
        placeholder.Foreground = barEdits ? Theme.P.Text : Theme.P.TextOnFrame;
    }

    /// A change can be taken back and put back in a single press.
    private void BuildEditHint(HintKey k)
    {
        if (EditShelf)
        {
            WideEditActions(k);
            return;
        }
        string label = Tr("되돌리기", "Undo");
        var undo = HeadChip.Make(label, UndoHome, Theme.Glyph(G.Undo, UndoGlyph, Theme.P.Text));
        AutomationProperties.SetName(undo, label);
        AutomationProperties.SetAcceleratorKey(undo, "Ctrl+Z");
        undo.Margin = new Thickness(2 * HeadChip.Gap, 0, 0, 0);
        undo.ToolTip = Tr("마지막으로 바꾼 것 되돌리기 (Ctrl+Z)", "Undo the last change (Ctrl+Z)");
        if (!k.CanUndo) (undo.IsEnabled, undo.Opacity, undo.Cursor) = (false, NothingToUndo, Cursors.Arrow);
        hint.Children.Add(undo);
        string again = Tr("다시 실행", "Redo");
        var redo = HeadChip.Make(again, RedoHome, Theme.Glyph(G.Redo, UndoGlyph, Theme.P.Text));
        AutomationProperties.SetName(redo, again);
        AutomationProperties.SetAcceleratorKey(redo, "Ctrl+Y");
        redo.Margin = new Thickness(HeadChip.Gap, 0, 0, 0);
        redo.ToolTip = Tr("다시 실행 (Ctrl+Y)", "Redo (Ctrl+Y)");
        if (!k.CanRedo) (redo.IsEnabled, redo.Opacity, redo.Cursor) = (false, NothingToUndo, Cursors.Arrow);
        hint.Children.Add(redo);
        var name = Tr("정돈", "Tidy up");
        var tidy = HeadChip.Make(name, Tidy, Theme.Glyph(G.Sort, UndoGlyph, Theme.P.Text));
        AutomationProperties.SetName(tidy, name);
        tidy.Margin = new Thickness(HeadChip.Gap, 0, 0, 0);
        if (!k.CanTidy) (tidy.IsEnabled, tidy.Opacity, tidy.Cursor) = (false, NothingToUndo, Cursors.Arrow);
        hint.Children.Add(tidy);
    }

    private void WideEditActions(HintKey k)
    {
        void Tool(char glyph, string label, string tip, Action action, bool enabled, string? keys = null)
        {
            var b = WorkspaceButton(glyph, label, action, size: UndoGlyph);
            b.ToolTip = tip;
            if (keys is not null) AutomationProperties.SetAcceleratorKey(b, keys);
            b.Margin = new Thickness(5, 0, 0, 0);
            if (!enabled) (b.IsEnabled, b.Opacity, b.Cursor) = (false, NothingToUndo, Cursors.Arrow);
            hint.Children.Add(b);
        }
        Tool(G.Undo, Tr("되돌리기", "Undo"), Tr("마지막으로 바꾼 것 되돌리기 (Ctrl+Z)", "Undo the last change (Ctrl+Z)"), UndoHome, k.CanUndo, "Ctrl+Z");
        Tool(G.Redo, Tr("다시 실행", "Redo"), Tr("다시 실행 (Ctrl+Y)", "Redo (Ctrl+Y)"), RedoHome, k.CanRedo, "Ctrl+Y");
        var tidy = Tr("정돈", "Tidy up");
        Tool(G.Sort, tidy, tidy, Tidy, k.CanTidy);
        var add = HeadChip.Make(HomeDrawer.Title, AddFromHeader, Theme.Glyph(G.Add, 11, Theme.P.Text));
        add.Margin = new Thickness(20, 0, 0, 0);
        add.MaxWidth = 168;
        hint.Children.Add(add);
        hint.Children.Add(HomeEditButton(true));
    }

    private void AddFromHeader()
    {
        if (panel is not null) TurnPanel(PanelTab.Add);
        else PressFold(!drawerFolded);
        if (panel is not null || !drawerFolded) drawer?.TakeFocus();
    }

    private void BuildEditFoot()
    {
        headingChoice = null;
        headingRow = saveNotice = null;
        editHint = Theme.T("", 12, Theme.P.TextDim);
        editKeys = Theme.T("", 12, Theme.P.TextFaint);
        foreach (var words in new[] { editHint, editKeys })
        {
            words.Margin = new Thickness(0, 0, LauncherSpace.HintGap, 0);
            footRight.Children.Add(words);
        }
        HeadEnd.SetGives(editKeys, 1);
        ShowEditHint();
        if (EditShelf)
        {
            saveNotice = Theme.T(SavedAtOnce, 12, Theme.P.TextDim);
            HeadEnd.SetGives(saveNotice, 1);
            footRight.Children.Add(saveNotice);
            string title = Tr("제목", "Heading");
            headingChoice = new Segmented(Enum.GetValues<HomeHead>().Select(h => (h.ToString(), HeadName(h))),
                HomeHead.Small.ToString())
            { MinWidth = 166 };
            headingChoice.Fill();
            headingChoice.TakeKeyboard();
            AutomationProperties.SetName(headingChoice, title);
            headingChoice.Picked += SetBlockHeading;
            var caption = Theme.Label(title, 12, Theme.P.TextDim, Theme.Medium);
            caption.Margin = new Thickness(0, 0, 12, 0);
            headingRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { caption, headingChoice } };
            footRight.Children.Add(headingRow);
            ShowHeadingChoice();
            return;
        }
        if (panel is not null)
        {
            footRight.Children.Add(HomeEditButton(true));
            return;
        }
        var note = Theme.T(SavedAtOnce, 13, Theme.P.TextDim, ellipsis: false);
        note.VerticalAlignment = VerticalAlignment.Center;
        HeadEnd.SetGives(note, 1);
        footRight.Children.Add(note);
        var add = HeadChip.Make(HomeDrawer.Title, AddFromHeader, Theme.Glyph(G.Add, 11, Theme.P.Text));
        AutomationProperties.SetName(add, HomeDrawer.Title);
        add.Margin = new Thickness(LauncherSpace.HintGap, 0, 0, 0);
        footRight.Children.Add(add);
        footRight.Children.Add(HomeEditButton(true));
    }

    private EditedBlock? HeadingTarget() =>
        EditsHome && ChosenBlock is { Folded: false } b && homeGrid.Sheet?.Active[b.Key] is not null
            && Home.Of(b.Key) is not null ? b : null;

    private void ShowHeadingChoice()
    {
        if (!EditShelf || headingChoice is null || headingRow is null || saveNotice is null) return;
        var target = HeadingTarget();
        if (target is not null)
        {
            var value = homeGrid.Sheet!.Head(target.Key).ToString();
            if (value != headingChoice.Value) headingChoice.Set(value);
            headingRow.ToolTip = NameOf(target.Keys);
        }
        saveNotice.Visibility = target is null ? Visibility.Visible : Visibility.Collapsed;
        headingRow.Visibility = target is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void SetBlockHeading(string value)
    {
        if (HeadingTarget() is not { } target || !Enum.TryParse<HomeHead>(value, out var size) ||
            homeGrid.Sheet!.Head(target.Key) == size) return;
        Edit(target.Keys, () =>
        {
            foreach (var key in target.Keys)
                if (Home.Of(key) is { } w) w.Head = size;
            Settings.Save();
        });
    }
}
