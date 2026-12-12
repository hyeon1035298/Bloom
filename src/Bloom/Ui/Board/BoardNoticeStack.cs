using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The board's notices, top centre over the board and the chat window:
/// - a guest's team chat message while the chat window is closed (it opens on its Team tab) or on its AI tab, with a chime;
/// - each guest in the share's waiting room, with 수락 and 거절 and a chime when one arrives, gone once they are let in,
///   turned away or leave;
/// - what the board posts (BoardUiState.PostNotice).
/// A notice with a key already shown takes that card's place. UI thread; the board's events come in on any thread.
internal sealed class BoardNoticeStack : StackPanel, IStyled, IDisposable
{
    private const double CardWidth = 340;
    private const string ChatKey = "chat";
    private const string JoinKeyPrefix = "join:";
    private static readonly TimeSpan ChatStay = TimeSpan.FromSeconds(6);

    private readonly BoardUiState state;
    private readonly Dictionary<string, (SmoothBorder Card, DispatcherTimer? Timer)> shown = new(StringComparer.Ordinal);
    private readonly HashSet<string> waiting = new(StringComparer.Ordinal);
    private bool disposed;

    public BoardNoticeStack(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 12, 0, 0);
        state.NoticePosted += Show;
        state.Manager.ChatAppended += OnChat;
        state.Manager.SharePeersChanged += OnPeers;
        state.Manager.ShareStatusChanged += OnShareStatus;
    }

    /// The notice as a card at the bottom of the stack (or in the place of the card with its key).
    public void Show(BoardNotice notice)
    {
        ArgumentNullException.ThrowIfNull(notice);
        if (disposed) return;
        var card = MakeCard(notice);
        DispatcherTimer? timer = null;
        if (notice.Stay is { } stay)
        {
            timer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = stay };
            timer.Tick += (_, _) => Withdraw(notice.Key);
        }
        if (shown.Remove(notice.Key, out var old))
        {
            old.Timer?.Stop();
            int at = Children.IndexOf(old.Card);
            Children.RemoveAt(at);
            Children.Insert(at, card);
        }
        else Children.Add(card);
        shown[notice.Key] = (card, timer);
        timer?.Start();
    }

    public void Withdraw(string key)
    {
        if (!shown.Remove(key, out var gone)) return;
        gone.Timer?.Stop();
        Children.Remove(gone.Card);
    }

    public void Restyle()
    {
        foreach (var (card, _) in shown.Values) Paint(card);
    }

    private SmoothBorder MakeCard(BoardNotice notice)
    {
        var glyph = Theme.Glyph(notice.Glyph, 14, Theme.P.Accent);
        glyph.VerticalAlignment = VerticalAlignment.Top;
        glyph.Margin = new Thickness(0, 2, 10, 0);

        var title = Theme.T(notice.Title, 12.5, Theme.P.Text, Theme.Semi);
        var text = Theme.T(notice.Text, 12, Theme.P.TextDim, Theme.Regular, false);
        text.TextWrapping = TextWrapping.Wrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        text.MaxHeight = 36; // two lines
        text.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel();
        words.Children.Add(title);
        if (notice.Text.Length > 0) words.Children.Add(text);
        if (notice.Buttons.Count > 0)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            foreach (var b in notice.Buttons)
            {
                var button = ActionButton.Make(b.Label, b.Primary ? ButtonTone.Accent : ButtonTone.Plain, () =>
                {
                    Withdraw(notice.Key);
                    b.Run();
                });
                button.Height = 28;
                button.Padding = new Thickness(12, 0, 12, 0);
                button.IsHitTestVisible = b.Enabled;
                button.Opacity = b.Enabled ? 1 : 0.45;
                row.Children.Add(button);
            }
            words.Children.Add(row);
        }

        var close = Theme.Glyph(G.Close, 10, Theme.P.TextFaint);
        var closeHit = new Border { Background = System.Windows.Media.Brushes.Transparent, Width = 22, Height = 22, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Top, Child = close, Margin = new Thickness(8, -2, -4, 0) };
        close.HorizontalAlignment = HorizontalAlignment.Center;
        close.VerticalAlignment = VerticalAlignment.Center;
        closeHit.ToolTip = Tr("닫기", "Close");
        closeHit.MouseLeftButtonUp += (_, e) =>
        {
            Withdraw(notice.Key);
            e.Handled = true;
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(glyph);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        Grid.SetColumn(closeHit, 2);
        grid.Children.Add(closeHit);

        var card = new SmoothBorder
        {
            Role = () => Radii.Control(12, 36),
            Width = CardWidth,
            Padding = new Thickness(14, 11, 12, 12),
            Margin = new Thickness(0, 0, 0, 8),
            BorderThickness = new Thickness(1),
            Child = grid,
        };
        if (notice.Open is { } open)
        {
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, e) =>
            {
                if (e.Handled) return;
                Withdraw(notice.Key);
                open();
                e.Handled = true;
            };
        }
        Paint(card);
        return card;
    }

    private static void Paint(SmoothBorder card)
    {
        MenuCard.Paint(card);
        if (UiStyle.Dew) card.LiftDew(DewLook.For(Theme.P.Dark).Capsule);
        else card.Lift(14, 4, Theme.P.Dark ? 0.35 : 0.14);
    }

    private void Post(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
    {
        if (!disposed) action();
    }));

    private void OnChat(BoardChatAppended e)
    {
        if (e.BoardId != state.BoardId || !e.FromPeer) return;
        var message = e.Message;
        Post(() => ChatArrived(message));
    }

    /// A guest's message: nothing while the Team tab is showing; a closed chat window opens on it.
    private void ChatArrived(BoardChatMessage message)
    {
        if (state.ChatOpen && state.ChatTab == BoardChatTab.Team) return;
        Chimes.Play("chat");
        if (!state.ChatOpen) state.SetChatOpen(true, BoardChatTab.Team);
        Show(new BoardNotice(ChatKey, G.Chat, message.AuthorNick, message.Text, [], ChatStay, () => state.SetChatOpen(true, BoardChatTab.Team)));
    }

    private void OnPeers(BoardSharePeers e)
    {
        if (e.BoardId != state.BoardId) return;
        var peers = e.Peers;
        Post(() => PeersChanged(peers));
    }

    private void OnShareStatus(BoardShareStatus e)
    {
        if (e.BoardId != state.BoardId || e.State is BoardShareState.Live or BoardShareState.Starting) return; // the share ended: nobody waits
        Post(() => PeersChanged([]));
    }

    /// A card for each guest in the waiting room (수락 once their PIN is in), a chime for each new one.
    private void PeersChanged(IReadOnlyList<WaitingClient> peers)
    {
        var pending = peers.Where(p => p.State == AdmissionState.Pending).ToList();
        foreach (string id in waiting.Where(id => pending.All(p => p.ClientId != id)).ToList())
        {
            waiting.Remove(id);
            Withdraw(JoinKeyPrefix + id);
        }
        foreach (var peer in pending)
        {
            if (waiting.Add(peer.ClientId)) Chimes.Play("waiting");
            Show(JoinNotice(peer));
        }
    }

    private BoardNotice JoinNotice(WaitingClient peer)
    {
        string id = peer.ClientId;
        string text = peer.PinPassed
            ? peer.Role == ShareRole.Edit
                ? Tr($"{peer.Nick} 님이 편집 링크로 들어오려고 합니다.", $"{peer.Nick} wants to join with the edit link.")
                : Tr($"{peer.Nick} 님이 보기 링크로 들어오려고 합니다.", $"{peer.Nick} wants to join with the view link.")
            : Tr($"{peer.Nick} 님이 PIN을 입력하고 있습니다.", $"{peer.Nick} is entering the PIN.");
        return new BoardNotice(JoinKeyPrefix + id, G.Account, Tr("참가 요청", "Join request"), text,
            [
                new BoardNotice.Button(Tr("수락", "Approve"), true, peer.PinPassed, () => state.Manager.GetShare(state.BoardId)?.ApprovePeer(id)),
                new BoardNotice.Button(Tr("거절", "Reject"), false, true, () => state.Manager.GetShare(state.BoardId)?.RejectPeer(id)),
            ],
            null);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.NoticePosted -= Show;
        state.Manager.ChatAppended -= OnChat;
        state.Manager.SharePeersChanged -= OnPeers;
        state.Manager.ShareStatusChanged -= OnShareStatus;
        foreach (var (_, timer) in shown.Values) timer?.Stop();
        shown.Clear();
        Children.Clear();
    }
}
