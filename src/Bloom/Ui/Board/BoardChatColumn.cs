using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The chat's column at the window's right, beside the board and the document view while BoardUiState.ChatOpen. Its
/// left edge drags it wider or narrower between the layout's limits, and the width it is let go at is kept for every
/// board window. How wide it is shown is the window's to say (BoardWindowLayout): it only says what it wants.
internal sealed class BoardChatColumn : Grid, IStyled, IDisposable
{
    private const double GripWidth = 8, GripMarkWidth = 3, GripMarkHeight = 28;

    private readonly BoardUiState state;
    private readonly BoardChatPanel chat;

    private readonly Border grip;
    private readonly SmoothBorder gripMark;
    private double dragFromX, dragFromWidth;
    private double? dragWidth;
    private bool repaintQueued, disposed;

    /// `pictures`: the window's decoded pictures, for the chat's live cards (none: their pictures show as empty frames).
    public BoardChatColumn(BoardUiState state, BoardLodCache? pictures = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        Visibility = Visibility.Collapsed;

        chat = new BoardChatPanel(state, pictures) { Margin = new Thickness(PartLine.Thick, 0, 0, 0) };
        gripMark = new SmoothBorder
        {
            Width = GripMarkWidth,
            Height = GripMarkHeight,
            CornerRadius = new CornerRadius(GripMarkWidth / 2),
            Background = Theme.P.TextFaint,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0,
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

        Children.Add(new ContentCard(default) { Child = chat });
        Children.Add(new PartLine(upright: true) { HorizontalAlignment = HorizontalAlignment.Left });
        Children.Add(grip);

        state.UiModeChanged += Sync;
        chat.SizeChanged += OnSized;
        Restyle();
        Sync();
    }

    /// The width kept in the settings, inside the range.
    public static double KeptWidth => Math.Clamp(Settings.Current.BoardChatWidth, BoardWindowLayout.ChatMin, BoardWindowLayout.ChatMax);

    /// The width it asks for: the kept one, or the one it is being dragged to; 0 while closed.
    public double Wanted => state.ChatOpen ? dragWidth ?? KeptWidth : 0;

    /// It is being dragged: Wanted changed.
    public event Action? WantedChanged;

    /// The chat inside (tests, QA).
    internal BoardChatPanel Panel => chat;

    public void Restyle()
    {
        // the window's own restyle and a style switch walking the window arrive together: the chat is drawn again once
        if (disposed || repaintQueued) return;
        double air = BoardWindowLayout.Air;
        grip.Margin = new Thickness(air > 0 ? -(air + GripWidth) / 2 : 0, 0, 0, 0); // in the middle of the room beside the plate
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
        chat.SizeChanged -= OnSized;
        grip.MouseEnter -= OnGripEnter;
        grip.MouseLeave -= OnGripLeave;
        grip.MouseLeftButtonDown -= OnGripDown;
        grip.MouseMove -= OnGripMove;
        grip.MouseLeftButtonUp -= OnGripUp;
        grip.LostMouseCapture -= OnGripLost;
        chat.Dispose();
    }

    /// QA: the edge dragged to make the column `width` wide and let go there.
    internal void ResizeForQa(double width)
    {
        Drag(width);
        Keep();
    }

    private void Sync()
    {
        if (disposed) return;
        Visibility = state.ChatOpen ? Visibility.Visible : Visibility.Collapsed;
        chat.SetActive(state.ChatOpen);
    }

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) chat.SetWidth(e.NewSize.Width);
    }

    // ── the left edge ───────────────────────────────────────────────────────────────────────────

    private void OnGripEnter(object sender, MouseEventArgs e) => gripMark.Opacity = 1;

    private void OnGripLeave(object sender, MouseEventArgs e)
    {
        if (!grip.IsMouseCaptured) gripMark.Opacity = 0;
    }

    private void OnGripDown(object sender, MouseButtonEventArgs e)
    {
        if (Parent is not FrameworkElement page) return;
        dragFromX = e.GetPosition(page).X;
        dragFromWidth = ActualWidth;
        grip.CaptureMouse();
        e.Handled = true;
    }

    private void OnGripMove(object sender, MouseEventArgs e)
    {
        if (!grip.IsMouseCaptured || Parent is not FrameworkElement page) return;
        double width = dragFromWidth + (dragFromX - e.GetPosition(page).X);
        if (dragWidth is not null || Math.Abs(width - dragFromWidth) >= 1) Drag(width);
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
        if (!grip.IsMouseOver) gripMark.Opacity = 0;
        Keep();
    }

    private void Drag(double width)
    {
        dragWidth = Math.Clamp(Math.Round(width), BoardWindowLayout.ChatMin, BoardWindowLayout.ChatMax);
        WantedChanged?.Invoke();
    }

    /// The width it was let go at, as wide as the window let it be (a press with no drag keeps nothing).
    private void Keep()
    {
        if (dragWidth is not { } wanted) return;
        dragWidth = null;
        double kept = double.IsNaN(Width) ? wanted : Math.Min(wanted, Width);
        if (Math.Abs(kept - Settings.Current.BoardChatWidth) < 0.5) return;
        Settings.Current.BoardChatWidth = kept;
        Settings.Save();
    }
}
