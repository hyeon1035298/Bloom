using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// What goes along with the next request to the AI, over the words in its field: the cards sent with AI에게 보내기 (× drops
/// them), else the chosen ones, else the whole board. The first card's picture stands before the words.
internal sealed class BoardChatContext : SmoothBorder
{
    private const double Tall = 32, PictureWidth = 34, PictureHeight = 24;

    private readonly BoardUiState state;
    private readonly IBoardImageProvider? pictures;
    private readonly Border lead = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock words;
    private readonly SmoothBorder drop;
    private string leadOf = "\n"; // no card's id

    public BoardChatContext(BoardUiState state, IBoardImageProvider? pictures)
    {
        this.state = state;
        this.pictures = pictures;
        Role = () => Radii.Control(Tall);
        Height = Tall;
        HorizontalAlignment = HorizontalAlignment.Left;
        Margin = new Thickness(0, 0, 0, 6);
        Cursor = Cursors.Arrow;
        words = Theme.T("", 13, Theme.P.Text);
        drop = BoardPanelKit.IconButton(G.Close, Tr("보낸 카드 빼기", "Remove sent cards"), state.ClearAiContext, 24, 9);
        drop.Margin = new Thickness(2, 0, 0, 0);
        var row = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(lead);
        DockPanel.SetDock(drop, Dock.Right);
        row.Children.Add(drop);
        row.Children.Add(words);
        Child = row;
        Repaint();
    }

    public void Repaint()
    {
        Background = Theme.P.Tile;
        leadOf = "\n";
        Sync();
    }

    public void Sync()
    {
        int sent = state.AiContextIds.Count, chosen = state.SelectedItemIds.Count;
        string summary = sent == 1 ? Tr("보낸 카드 1개 포함", "1 sent card included") : sent > 0 ? Tr($"보낸 카드 {sent}개 포함", $"{sent} sent cards included")
            : chosen == 1 ? Tr("선택한 카드 1개 포함", "1 selected card included") : chosen > 0 ? Tr($"선택한 카드 {chosen}개 포함", $"{chosen} selected cards included")
            : Tr("보드 전체", "Whole board");
        drop.Visibility = sent > 0 ? Visibility.Visible : Visibility.Collapsed;

        IEnumerable<string> along = sent > 0 ? state.AiContextIds : state.SelectedItemIds;
        var first = along.Select(state.FindLiveItem).FirstOrDefault(i => i is not null);
        // The board selection can be different from the document in view.
        var card = first is null ? null : BoardOutlineLine.Card(first);
        string? name = card is not null && (sent > 0 ? sent : chosen) == 1
            ? card.Tail.Length > 0 ? $"{card.Tail}, {card.Title}" : card.Title
            : null;
        words.Text = name is null ? summary : $"{name}, {summary}";
        words.ToolTip = name;
        AutomationProperties.SetName(this, words.Text);
        bool picture = first?.Image is not null && pictures is not null;
        Padding = new Thickness(picture ? 4 : 9, 0, sent > 0 ? 3 : 11, 0);
        string id = first?.Id ?? "";
        if (id == leadOf) return;
        leadOf = id;
        lead.Child = card is null ? Theme.Glyph(G.Board, 13, Theme.P.TextDim)
            : picture ? BoardCardMark.Of(card, state.BoardDir, pictures, PictureWidth, PictureHeight, 5)
            : BoardCardMark.Of(card, state.BoardDir, null);
    }
}
