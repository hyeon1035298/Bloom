using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The board chat's window over the right edge of the board: a rounded panel Gap in from the edges, from under the
/// header down to just above the tool pills, shown while BoardUiState.ChatOpen (in the document view too, down to the
/// bottom there). Its left edge drags it wider or narrower, MinChatWidth to MaxChatWidth and never so wide that less
/// than MinBoardRoom of the board stays in sight; the width it is let go at is kept for every board window.
internal sealed class BoardChatBubble : SmoothBorder, IDisposable
{
    public const double MinChatWidth = 300, MaxChatWidth = 640;

    /// The board left in sight beside the chat, at the least, while it is dragged wider.
    private const double MinBoardRoom = 240;

    private const double GripWidth = 8, GripMarkHeight = 28;

    private readonly BoardUiState state;
    private readonly BoardChatPanel chat;
    private readonly Border grip;
    private readonly SmoothBorder gripMark;
    private double dragFromX, dragFromWidth;
    private bool dragged, repaintQueued, disposed;

    /// `pictures`: the window's decoded pictures, for the chat's live cards (none: their pictures show as empty frames).
    public BoardChatBubble(BoardUiState state, BoardLodCache? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Stretch;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu(14);
        Visibility = Visibility.Collapsed;
        Width = KeptWidth;

        chat = new BoardChatPanel(state, pictures);
        gripMark = new SmoothBorder
        {
            Width = 3,
            Height = GripMarkHeight,
            CornerRadius = new CornerRadius(1.5),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.55,
        };
        grip = new Border
        {
            Width = GripWidth,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeWE,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = gripMark,
            ToolTip = Tr("끌어서 너비 조절", "Drag to resize"),
        };
        AutomationProperties.SetName(grip, Tr("끌어서 너비 조절", "Drag to resize"));
        grip.MouseEnter += OnGripEnter;
        grip.MouseLeave += OnGripLeave;
        grip.MouseLeftButtonDown += OnGripDown;
        grip.MouseMove += OnGripMove;
        grip.MouseLeftButtonUp += OnGripUp;
        grip.LostMouseCapture += OnGripLost;

        var layers = new Grid();
        layers.Children.Add(chat);
        layers.Children.Add(grip);
        Child = layers;

        state.UiModeChanged += Sync;
        SizeChanged += OnSized;
        Restyle();
        Sync();
    }

    /// The width kept in the settings, inside the range.
    public static double KeptWidth => Math.Clamp(Settings.Current.BoardChatWidth, MinChatWidth, MaxChatWidth);

    /// What the window takes along the board's right edge while it shows (its width and the gap left of it); 0 while closed.
    public double Room => IsVisible ? Width + BoardPanelKit.Gap : 0;

    /// The chat inside (tests, QA).
    internal BoardChatPanel Panel => chat;

    public override void Restyle()
    {
        base.Restyle();
        BoardPanelKit.PaintFloating(this);
        gripMark.Background = Theme.P.TextFaint;
        // the window's own restyle and a style switch walking the window arrive together: the chat is drawn again once
        if (disposed || repaintQueued) return;
        repaintQueued = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            repaintQueued = false;
            if (!disposed) chat.Repaint();
        }), DispatcherPriority.Render);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.UiModeChanged -= Sync;
        SizeChanged -= OnSized;
        grip.MouseEnter -= OnGripEnter;
        grip.MouseLeave -= OnGripLeave;
        grip.MouseLeftButtonDown -= OnGripDown;
        grip.MouseMove -= OnGripMove;
        grip.MouseLeftButtonUp -= OnGripUp;
        grip.LostMouseCapture -= OnGripLost;
        chat.Dispose();
    }

    /// The board the window floats over changed size: the width kept is fitted to the room there is again.
    public void Fit(double boardWidth)
    {
        if (disposed || boardWidth < 1) return;
        Width = Fitted(KeptWidth, boardWidth);
    }

    private static double Fitted(double width, double boardWidth) =>
        Math.Clamp(width, MinChatWidth, Math.Max(MinChatWidth, Math.Min(MaxChatWidth, boardWidth - (BoardPanelKit.Gap * 2) - MinBoardRoom)));

    private void Sync()
    {
        if (disposed) return;
        bool board = state.ViewMode == BoardViewMode.Board;
        double gap = BoardPanelKit.Gap;
        Margin = new Thickness(0, gap, gap, board ? BoardToolPill.BottomReserve : gap);
        Visibility = state.ChatOpen ? Visibility.Visible : Visibility.Collapsed;
        chat.SetActive(state.ChatOpen);
    }

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) chat.SetWidth(ActualWidth);
    }

    // ── the left edge ───────────────────────────────────────────────────────────────────────────

    private void OnGripEnter(object sender, MouseEventArgs e) => gripMark.Opacity = 1;

    private void OnGripLeave(object sender, MouseEventArgs e)
    {
        if (!grip.IsMouseCaptured) gripMark.Opacity = 0.55;
    }

    private void OnGripDown(object sender, MouseButtonEventArgs e)
    {
        if (Parent is not FrameworkElement board) return;
        dragFromX = e.GetPosition(board).X;
        dragFromWidth = ActualWidth;
        dragged = false;
        grip.CaptureMouse();
        e.Handled = true;
    }

    private void OnGripMove(object sender, MouseEventArgs e)
    {
        if (!grip.IsMouseCaptured || Parent is not FrameworkElement board) return;
        Width = Math.Round(Fitted(dragFromWidth + (dragFromX - e.GetPosition(board).X), board.ActualWidth));
        dragged = true;
    }

    /// QA: the edge dragged to make the window `width` wide and let go there.
    internal void ResizeForQa(double width)
    {
        if (Parent is not FrameworkElement board) return;
        Width = Math.Round(Fitted(width, board.ActualWidth));
        dragged = true;
        Keep();
    }

    private void OnGripUp(object sender, MouseButtonEventArgs e)
    {
        if (!grip.IsMouseCaptured) return;
        grip.ReleaseMouseCapture();
        e.Handled = true;
    }

    /// The drag ended (let go, or the capture taken away): the width is kept.
    private void OnGripLost(object sender, MouseEventArgs e)
    {
        if (!grip.IsMouseOver) gripMark.Opacity = 0.55;
        Keep();
    }

    /// The width dragged to, kept for every board window (a press with no drag keeps nothing).
    private void Keep()
    {
        if (!dragged) return;
        dragged = false;
        if (Math.Abs(Width - Settings.Current.BoardChatWidth) < 0.5) return;
        Settings.Current.BoardChatWidth = Width;
        Settings.Save();
    }
}
