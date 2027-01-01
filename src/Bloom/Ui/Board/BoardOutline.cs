using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// 목차 in the window's left side: what is on the open board as a list (BoardOutlineLine). A press goes to the card or
/// frame on the board; in the document view a Markdown card opens there instead. At the top a button makes a new
/// Markdown card. It follows one board at a time (Follow) and is brought in line with it only while it is in sight.
internal sealed class BoardOutline : Grid
{
    private readonly StackPanel list = new() { Margin = new Thickness(BoardList.RowsPad, 8, BoardList.RowsPad, BoardList.RowsPad) };
    private List<BoardOutlineLine> lines = [];
    private readonly List<BoardOutlineRow> rows = [];
    private BoardUiState? state;
    private IBoardImageProvider? pictures;
    private Action? newCard;

    public BoardOutline()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var add = BoardPanelKit.AddStep(Tr("새 마크다운 카드", "New markdown card"), () => newCard?.Invoke());
        add.Margin = new Thickness(BoardList.SidePad, BoardList.SidePad, BoardList.SidePad, 0);
        Children.Add(add);
        BoardSideRow.TakeArrows(list);
        var scroll = ToolUi.Scroll(list);
        SetRow(scroll, 1);
        Children.Add(scroll);
        IsVisibleChanged += (_, _) => Sync();
    }

    /// The board it lists from now on, null for none. `newCard`: makes a Markdown card and opens it for writing.
    public void Follow(BoardUiState? board, IBoardImageProvider? images, Action? newCard)
    {
        if (state is not null)
        {
            state.SnapshotChanged -= Sync;
            state.SelectionChanged -= SyncChosen;
            state.UiModeChanged -= SyncChosen;
            state.DocItemChanged -= SyncChosen;
        }
        state = board;
        pictures = images;
        this.newCard = newCard;
        lines = [];
        rows.Clear();
        list.Children.Clear();
        if (state is null) return;
        state.SnapshotChanged += Sync;
        state.SelectionChanged += SyncChosen;
        state.UiModeChanged += SyncChosen;
        state.DocItemChanged += SyncChosen;
        Sync();
    }

    public void Sync()
    {
        if (state is null || !IsVisible) return;
        var next = BoardOutlineLine.Of(state.Doc);
        if (!next.SequenceEqual(lines))
        {
            lines = next;
            Build();
        }
        SyncChosen();
    }

    private void Build()
    {
        int at = rows.FindIndex(r => r.Face.IsKeyboardFocused);
        string? focused = at < 0 ? null : rows[at].Line.Id;
        rows.Clear();
        list.Children.Clear();
        foreach (var line in lines)
        {
            if (line.Kind == BoardOutlineKind.Section)
            {
                list.Children.Add(Section(line));
                continue;
            }
            var row = new BoardOutlineRow(line, () => Press(line), state?.BoardDir ?? "", pictures);
            rows.Add(row);
            list.Children.Add(row.Face);
        }
        if (lines.Count == 1) list.Children.Add(EmptyState.Small(Tr("추가된 카드 없음", "No cards added yet")));
        if (focused is not null && rows.Count > 0)
            (rows.Find(r => r.Line.Id == focused) ?? rows[Math.Min(at, rows.Count - 1)]).Face.Focus();
    }

    /// The line of what is selected on the board, or of the document that is open.
    private void SyncChosen()
    {
        if (state is null || !IsVisible) return;
        bool document = state.ViewMode == BoardViewMode.Document;
        string? id = document ? state.DocItemId ?? "" : state.PrimarySelectedId ?? state.SelectedFrameId;
        foreach (var row in rows) row.SetChosen(id == row.Line.Id && (document || row.Line.Kind != BoardOutlineKind.Overview));
    }

    private void Press(BoardOutlineLine line)
    {
        if (state is null) return;
        bool document = state.ViewMode == BoardViewMode.Document;
        if (line.Kind == BoardOutlineKind.Overview || (document && line.CardKind == BoardItemKind.Markdown))
        {
            state.RequestOpenInDocView(line.Id);
            return;
        }
        state.SetViewMode(BoardViewMode.Board);
        if (line.Kind == BoardOutlineKind.Frame) state.SelectFrame(line.Id);
        else state.SetSelection([line.Id], line.Id);
        state.RequestFocusItem(line.Id);
    }

    private static StackPanel Section(BoardOutlineLine line)
    {
        var count = Theme.T(line.Tail, TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
        count.Margin = new Thickness(7, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 30, Margin = new Thickness(BoardOutlineRow.Pad, 8, BoardOutlineRow.Pad, 0) };
        row.Children.Add(Theme.T(line.Title, 14, Theme.P.Text, Theme.Semi, false));
        row.Children.Add(count);
        return row;
    }
}
