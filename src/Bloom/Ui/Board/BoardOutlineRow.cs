using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui.Board;

/// A line of the outline to press: what the card is at a glance (BoardCardMark), its name, and its kind or count at the
/// right.
internal sealed class BoardOutlineRow
{
    /// From a row's sides to what is in it.
    public const double Pad = 10;

    private const double RowHeight = 36, LeadGap = 10, NestedIndent = 20;

    private readonly TextBlock title;
    private readonly BoardSideRow face;

    public BoardOutlineRow(BoardOutlineLine line, Action press, string boardDir, IBoardImageProvider? pictures)
    {
        Line = line;
        title = Theme.T(line.Title, 14, Theme.P.Text);
        title.Margin = new Thickness(LeadGap, 0, 8, 0);
        var lead = BoardCardMark.Of(line, boardDir, pictures);
        var tail = Theme.T(line.Tail, TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
        DockPanel.SetDock(lead, Dock.Left);
        DockPanel.SetDock(tail, Dock.Right);
        var inside = new DockPanel();
        inside.Children.Add(lead);
        inside.Children.Add(tail);
        inside.Children.Add(title);
        face = new BoardSideRow(press, inside)
        {
            Height = RowHeight,
            ToolTip = line.Title,
            Padding = new Thickness(Pad + (line.Nested ? NestedIndent : 0), 0, Pad, 0),
        };
        AutomationProperties.SetName(face, line.Title);
        if (line.Kind == BoardOutlineKind.Task) AutomationProperties.SetHelpText(face, line.Tail);
    }

    public BoardOutlineLine Line { get; }

    public SmoothBorder Face => face;

    public void SetChosen(bool on)
    {
        title.FontWeight = on ? Theme.Semi : Theme.Regular;
        face.Chosen = on;
    }
}
