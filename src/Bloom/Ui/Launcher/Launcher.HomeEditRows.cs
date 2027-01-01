using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Which commands the 명령 block has, set on it while the home is edited: the ✕ at the end of every one, the block chosen or
/// not, takes that one off, and 명령 고르기 lists them all. The ✕ lies on the layer as every tool does
/// (Launcher.HomeEditLayer.cs), in the place of the word the row ends with.
internal sealed partial class Launcher
{
    /// The ✕, the round plate it has under the pointer, and the room at the row's end it stands in.
    private const double CrossSign = 9, CrossAcross = 22, CrossRoom = 24;

    private readonly HashSet<Row> crossed = []; // the rows that have one

    /// A ✕ on each row of the commands that has none yet: the last ones of a long list come after the first are drawn.
    private void CrossCommands()
    {
        if (marks.Find(m => m.Block is { Key: CommandsKey, Folded: false }) is not { } mark) return;
        foreach (var row in RowsIn(mark.Box))
        {
            if (row.Item is not { } command || !crossed.Add(row)) continue;
            LeaveEnds(true, row);
            Over(editLayer!.Tools, Cross(command), () => CrossAt(row));
        }
    }

    /// The rows' ends for the ✕ on them, or (`on` false) as they are otherwise; `only`: that of one row.
    private void LeaveEnds(bool on, Row? only = null)
    {
        foreach (var row in only is null ? crossed : [only]) row.LeaveEnd(on ? CrossRoom : 0);
    }

    private InvokeBorder Cross(ResultItem command)
    {
        void Take() => Edit([CommandsKey], () => HomeCommands.Set(command.Id, false), () => HomeCommands.Set(command.Id, true));
        var sign = Theme.Glyph(G.Close, CrossSign, Theme.P.TextFaint);
        var cross = new InvokeBorder(Take)
        {
            Child = sign,
            Width = CrossAcross,
            Height = CrossAcross,
            CornerRadius = new CornerRadius(CrossAcross / 2),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Tr($"{command.Title} 빼기", $"Remove {command.Title}"),
        };
        void Lit(bool on) => (cross.Background, sign.Foreground) = on ? (Theme.P.Hover, Theme.P.Text) : (Brushes.Transparent, Theme.P.TextFaint);
        cross.MouseEnter += (_, _) => Lit(true);
        cross.MouseLeave += (_, _) => Lit(false);
        WireTool(cross, Take);
        return cross;
    }

    /// In the middle of the row's height, its sign ending where the row's words do.
    private Rect CrossAt(Row row)
    {
        var (at, words) = (BoxIn(row), BoxIn(row.Cells));
        if (at.IsEmpty || words.IsEmpty) return Rect.Empty;
        double end = words.Right + row.Cells.Margin.Right;
        return new Rect(end - (CrossSign + CrossAcross) / 2, at.Y + (at.Height - CrossAcross) / 2, 0, 0);
    }

    /// A tick is a pick, even if the block has no room for it. Use the same fit as the grid, including rows not drawn yet.
    private void PickCommands(int at = 0)
    {
        HashSet<string> visible = [];
        if (homeGrid.Sheet is { } sheet && sheet.Shown[CommandsKey] is not null &&
            sections.Find(s => s.HomeKey == CommandsKey) is { Collapsed: false } commands)
        {
            int count = CommandGrid.Fit(commands, sheet.Spot(commands)).Count;
            for (int i = 0; i < count; i++) visible.Add(commands.Items[i].Id);
        }
        TickCommands(HomeCommands.Offered().Select(e =>
        {
            bool on = HomeCommands.Picked(e.Id);
            return new ActionItem
            {
                Title = e.Title,
                Glyph = e.Glyph,
                On = on,
                Note = !on || visible.Contains(e.Id) ? null :
                    Favorites.Has(e.Id) ? Tr("즐겨찾기", "Favorites") : Tr("홈에서 숨김", "Hidden from Home"),
                Run = () => Edit([CommandsKey], () => HomeCommands.Set(e.Id, !on), () => HomeCommands.Set(e.Id, on)),
            };
        }), ChosenBlock is { } block ? BoxOf(block) : null, at, PickCommands);
    }

    private static List<Row> RowsIn(FrameworkElement box)
    {
        var found = new List<Row>();
        void Gather(DependencyObject at)
        {
            if (at is Row row) found.Add(row);
            else
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++) Gather(System.Windows.Media.VisualTreeHelper.GetChild(at, i));
        }
        Gather(box);
        return found;
    }
}
