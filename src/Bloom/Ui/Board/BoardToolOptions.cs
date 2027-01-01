using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The strip above the chosen tool with what it draws with: the pen's and the highlighter's colours and widths, the
/// shapes with theirs, the stamps, the sticky notes' colours. Any other tool has none and the strip is gone.
internal sealed class BoardToolOptions : SmoothBorder, IDisposable
{
    public const double StripHeight = 46;

    private const double CellWidth = 30, CellHeight = 36;
    private const double WidthCell = 36, WordHeight = 32, WordSize = TextSize.Aside;

    /// The dots that stand for the three widths.
    private static readonly double[] WidthDots = [5, 8, 11];

    private readonly BoardUiState state;
    /// On a board narrower than the strip its end goes on in a second line.
    private readonly WrapPanel row = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private bool disposed;

    public BoardToolOptions(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        Role = () => Radii.Menu;
        MinHeight = StripHeight;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(8, 4, 8, 4);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Bottom;
        Visibility = Visibility.Collapsed;
        Child = row;
        state.ToolChanged += Rebuild;
        state.InkChanged += Rebuild;
        Restyle();
        Rebuild();
    }

    public override void Restyle()
    {
        base.Restyle();
        BoardPanelKit.PaintFloating(this);
        if (row.Children.Count > 0) Rebuild();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.ToolChanged -= Rebuild;
        state.InkChanged -= Rebuild;
    }

    private void Rebuild() => KeptFocus.Through(row, Build);

    private void Build()
    {
        row.Children.Clear();
        switch (state.Tool)
        {
            case BoardTool.Pen:
            case BoardTool.Highlighter:
                AddColors();
                AddDivider();
                AddWidths();
                break;
            case BoardTool.Rect:
            case BoardTool.Ellipse:
            case BoardTool.Arrow:
            case BoardTool.Line:
                AddShapes();
                AddDivider();
                AddColors();
                AddDivider();
                AddWidths();
                break;
            case BoardTool.Stamp:
                AddStamps();
                break;
            case BoardTool.Sticky:
                foreach (var (slot, name) in BoardInks.Stickies())
                    row.Children.Add(Swatch(BoardPanelKit.Frozen(BoardInks.Tint(slot)), name, state.ActiveStickyColor == slot, () => state.ActiveStickyColor = slot));
                break;
        }
        Visibility = row.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AddColors()
    {
        foreach (var (hex, name) in BoardInks.Strokes())
            row.Children.Add(Swatch(BoardInks.Brush(hex), name, string.Equals(state.ActiveStrokeColorHex, hex, StringComparison.OrdinalIgnoreCase), () => state.ActiveStrokeColorHex = hex));
    }

    private void AddWidths()
    {
        foreach (var (width, size) in BoardInks.Widths.Zip(WidthDots))
        {
            bool on = Math.Abs(state.ActiveStrokeWidth - width) < 0.5;
            var dot = new Ellipse { Width = size, Height = size, Fill = on ? Theme.P.Text : Theme.P.TextDim, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var cell = Cell(string.Format(CultureInfo.InvariantCulture, "{0:0}px", width), on, () => state.ActiveStrokeWidth = width, dot, plane: true);
            cell.Width = WidthCell;
            cell.Height = CellHeight;
            row.Children.Add(cell);
        }
    }

    private void AddShapes()
    {
        (BoardTool Tool, string Name)[] shapes =
        [
            (BoardTool.Rect, Tr("사각형", "Rect")),
            (BoardTool.Ellipse, Tr("원", "Ellipse")),
            (BoardTool.Arrow, Tr("화살표", "Arrow")),
            (BoardTool.Line, Tr("선", "Line")),
        ];
        foreach (var (tool, name) in shapes)
            row.Children.Add(Word(name, state.Tool == tool, () => state.SetTool(tool)));
    }

    private void AddStamps()
    {
        (string Kind, string Name)[] stamps =
        [
            ("approve", Tr("승인", "Approve")),
            ("revise", Tr("수정", "Revise")),
            ("question", Tr("질문", "Question")),
            ("good", Tr("좋음", "Good")),
            ("star", Tr("중요", "Important")),
            ("check", Tr("확인", "Check")),
            ("idea", Tr("아이디어", "Idea")),
            ("hold", Tr("보류", "On hold")),
        ];
        foreach (var (kind, name) in stamps)
            row.Children.Add(Word(name, string.Equals(state.ActiveStampKind, kind, StringComparison.OrdinalIgnoreCase), () => state.ActiveStampKind = kind));
    }

    private void AddDivider() => row.Children.Add(new PartLine(upright: true) { Height = 22, Margin = new Thickness(7, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });

    private static SmoothBorder Swatch(Brush ink, string name, bool on, Action pick)
    {
        var cell = Cell(name, on, pick, BoardColourDot.Of(ink, on), plane: false);
        cell.Width = CellWidth;
        cell.Height = CellHeight;
        return cell;
    }

    private static SmoothBorder Word(string name, bool on, Action pick)
    {
        var cell = Cell(name, on, pick, Theme.Label(name, WordSize, on ? Theme.P.Text : Theme.P.TextDim, inBorder: true), plane: true);
        cell.Height = WordHeight;
        cell.Padding = new Thickness(11, 0, 11, 0);
        cell.ToolTip = null;
        return cell;
    }

    /// `plane`: the one in use lies on a lighter plane.
    private static InvokeBorder Cell(string name, bool on, Action pick, UIElement content, bool plane)
    {
        bool lies = on && plane;
        var cell = new InvokeBorder(pick)
        {
            Role = () => Radii.Row,
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
        AutomationProperties.SetName(cell, name);
        AutomationProperties.SetItemStatus(cell, on ? Tr("선택됨", "Selected") : "");
        cell.TakePointer(plane: !lies);
        if (lies) cell.Background = Theme.P.Selected;
        cell.TakeKeyboard();
        return cell;
    }
}
