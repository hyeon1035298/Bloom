using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The board's notices, top centre over the board:
/// - a guest's message while the chat column is closed or shows AI, with a chime; the card opens the chat on 팀원;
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
    private readonly Dictionary<string, (SmoothBorder Card, DispatcherTimer? Timer, ToastMotion Motion)> shown = new(StringComparer.Ordinal);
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
            long began = Environment.TickCount64;
            card.MouseEnter += (_, _) =>
            {
                if (!timer.IsEnabled) return;
                timer.Stop();
                timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, timer.Interval.TotalMilliseconds - (Environment.TickCount64 - began)));
            };
            card.MouseLeave += (_, _) =>
            {
                if (!shown.TryGetValue(notice.Key, out var current) || current.Card != card) return;
                began = Environment.TickCount64;
                timer.Start();
            };
        }
        var motion = new ToastMotion();
        if (shown.Remove(notice.Key, out var old))
        {
            old.Timer?.Stop();
            old.Motion.Stop();
            int at = Children.IndexOf(old.Card);
            double height = old.Card.ActualHeight;
            Children.RemoveAt(at);
            Children.Insert(at, card);
            if (Motion.Moves && IsVisible && height > 0)
            {
                UpdateLayout();
                double shift = height - card.ActualHeight;
                if (shift != 0) ShiftBelow(at, shift);
                if (shift < 0)
                {
                    var clip = new RectangleGeometry();
                    card.Clip = clip;
                    new MotionTrack().Settle(card, shift, d =>
                    {
                        if (d == 0) card.Clip = null;
                        else clip.Rect = new Rect(0, 0, card.ActualWidth, Math.Max(0, card.ActualHeight + d));
                    });
                }
            }
        }
        else
        {
            Children.Add(card);
            motion.Enter(card, above: true, notice: true);
        }
        shown[notice.Key] = (card, timer, motion);
        timer?.Start();
    }

    public void Withdraw(string key)
    {
        if (!shown.Remove(key, out var gone)) return;
        gone.Timer?.Stop();
        int at = Children.IndexOf(gone.Card);
        double height = gone.Card.ActualHeight + gone.Card.Margin.Bottom;
        gone.Motion.Stop();
        Children.Remove(gone.Card);
        if (!Motion.Fades || !IsVisible) return;
        // The old card keeps its picture but gives up its place and its buttons in the same frame.
        var layer = new Canvas { Height = 0, Width = CardWidth, IsHitTestVisible = false };
        layer.Children.Add(gone.Card);
        Children.Insert(at, layer);
        if (Motion.Moves) ShiftBelow(at, height);
        gone.Motion.Leave(gone.Card, () =>
        {
            if (!disposed) Children.Remove(layer);
        });
    }

    private void ShiftBelow(int at, double dy)
    {
        foreach (var (card, _, motion) in shown.Values)
            if (Children.IndexOf(card) > at) motion.Shift(card, dy);
    }

    public void Restyle()
    {
        foreach (var (card, _, _) in shown.Values) card.Restyle();
    }

    private SmoothBorder MakeCard(BoardNotice notice)
    {
        const double TitleLine = 19, TextLine = 18, CloseSide = 28;
        var glyph = Theme.Glyph(notice.Glyph, 14, Theme.P.TextDim);
        glyph.VerticalAlignment = VerticalAlignment.Top;
        glyph.Margin = new Thickness(0, 2, 10, 0);

        var title = TutorialParts.Lines(Theme.T(notice.Title, 14, Theme.P.Text, Theme.Semi), TitleLine);
        title.Margin = new Thickness(0, 0, CloseSide, 0);
        var text = TutorialParts.Lines(Theme.T(notice.Text, TextSize.Aside, Theme.P.TextDim), TextLine);
        text.TextWrapping = TextWrapping.Wrap;
        text.MaxHeight = TextLine * 2;
        text.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel();
        words.Children.Add(title);
        if (notice.Text.Length > 0) words.Children.Add(text);

        var close = BoardPanelKit.IconButton(G.Close, Tr("닫기", "Close"), () => Withdraw(notice.Key), CloseSide, 11);
        (close.HorizontalAlignment, close.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Top);
        close.Margin = new Thickness(0, (TitleLine - CloseSide) / 2, -6, 0); // on the title's line, its glyph where the words end

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(glyph);
        Grid.SetColumn(words, 1);
        grid.Children.Add(words);
        Grid.SetColumn(close, 1);
        grid.Children.Add(close);
        UIElement content = grid;
        if (notice.Buttons.Count > 0)
        {
            var steps = ActionButton.Line([.. notice.Buttons.Select(b => Step(notice, b))]);
            steps.Margin = new Thickness(0, 12, 0, 0);
            var both = new StackPanel();
            both.Children.Add(grid);
            both.Children.Add(steps);
            content = both;
        }

        var card = new SmoothBorder
        {
            Role = () => Radii.Raised,
            Width = CardWidth,
            Padding = new Thickness(14, 12, 14, notice.Buttons.Count > 0 ? 14 : 12),
            Margin = new Thickness(0, 0, 0, 8),
            Child = content,
        };
        FloatCard.Follow(card);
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
        return card;
    }

    private SmoothBorder Step(BoardNotice notice, BoardNotice.Button step)
    {
        var button = (InvokeBorder)ActionButton.Make(step.Label, step.Primary, () =>
        {
            Withdraw(notice.Key);
            step.Run();
        });
        button.TakeKeyboard();
        BoardPanelKit.SetEnabled(button, step.Enabled);
        return button;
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

    /// A guest's message: nothing while the team's talk is showing. A closed column stays closed (opening it would
    /// narrow the board under someone drawing); the card opens it on 팀원, whose button counts the message.
    private void ChatArrived(BoardChatMessage message)
    {
        if (state.ChatOpen && state.ChatTab == BoardChatTab.Team) return;
        Chimes.Play("chat");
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
        foreach (var (_, timer, motion) in shown.Values)
        {
            timer?.Stop();
            motion.Stop();
        }
        shown.Clear();
        Children.Clear();
    }
}
