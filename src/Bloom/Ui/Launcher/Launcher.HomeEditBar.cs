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

    private static string SavedAtOnce => Tr("바꾸면 바로 저장됩니다", "Changes are saved right away");

    /// The line's own words: nothing to type into while the home is edited, so no caret and no text cursor.
    private void DressEditBar()
    {
        if (barEdits == EditsInside) return;
        barEdits = EditsInside;
        box.IsHitTestVisible = !barEdits;
        box.CaretBrush = barEdits ? Brushes.Transparent : Theme.P.Accent;
        placeholder.Foreground = barEdits ? Theme.P.Text : Theme.P.TextOnFrame;
    }

    /// A change can be taken back and put back in a single press.
    private void BuildEditHint(HintKey k)
    {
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

    private void BuildEditFoot()
    {
        if (panel is not null)
        {
            footRight.Children.Add(HomeEditButton(true));
            return;
        }
        var note = Theme.T(SavedAtOnce, 13, Theme.P.TextDim, ellipsis: false);
        note.VerticalAlignment = VerticalAlignment.Center;
        HeadEnd.SetGives(note, 1);
        footRight.Children.Add(note);
        var add = HeadChip.Make(HomeDrawer.Title, () =>
        {
            PressFold(!drawerFolded);
            if (!drawerFolded) drawer?.TakeFocus();
        }, Theme.Glyph(G.Add, 11, Theme.P.Text));
        AutomationProperties.SetName(add, HomeDrawer.Title);
        add.Margin = new Thickness(LauncherSpace.HintGap, 0, 0, 0);
        footRight.Children.Add(add);
        footRight.Children.Add(HomeEditButton(true));
    }
}
