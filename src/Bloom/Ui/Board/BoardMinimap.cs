using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The whole board drawn small beside a document, with a ring round the card the document belongs to. A press on a card
/// or a frame opens the board there, a press beside them goes to the open card.
internal sealed class BoardMinimap : FrameworkElement
{
    private const double MostHeight = 420, RingRadius = 3, RingWidth = 2, RingGap = 2;

    /// Cards narrower than this on the map still take a press here.
    private const double LeastTarget = 8;

    private readonly BoardUiState state;
    private readonly IBoardImageProvider pictures;
    private readonly Action<string?> jump;
    private readonly DrawingGroup feedback = new();
    private readonly string hint = Tr("누르면 보드의 해당 위치로 이동합니다", "Press to open that place on the board");
    private List<string> stops = [];
    private Rect bounds;
    private string? activeId;
    private string? target;

    public TextBlock Caption { get; } = Theme.T("", TextSize.Aside, Theme.P.TextDim, ellipsis: false);

    public BoardMinimap(BoardUiState state, IBoardImageProvider pictures, Action<string?> jump)
    {
        this.state = state;
        this.pictures = pictures;
        this.jump = jump;
        Cursor = Cursors.Hand;
        ClipToBounds = true;
        Caption.TextWrapping = TextWrapping.Wrap;
        Caption.Margin = new Thickness(0, 8, 0, 0);
        TutorialParts.TabStop(this, Radii.Row);
        TutorialParts.Keys(this, Open, enter: true);
        AutomationProperties.SetHelpText(this, "← ↑ ↓ →    Home    End    Enter");
        Refresh();
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    public void SetActive(string? id)
    {
        if (activeId == id) return;
        activeId = id;
        if (IsKeyboardFocused) Aim(id ?? stops.FirstOrDefault());
        InvalidateVisual();
    }

    /// The board changed: its shape decides the map's height.
    public void Refresh()
    {
        bounds = BoardUiState.ComputeContentBounds(state.Doc);
        Focusable = !bounds.IsEmpty;
        if (IsKeyboardFocused) ReadStops();
        else if (target is not null || ToolTip is null) Aim(null);
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, Open);

    private void Open() => jump(target ?? activeId);

    // Even a card hidden under another has a stop. Keep its id across a new snapshot, or the
    // nearest remaining place in the list when it was removed. A change here never edits the board.
    private void ReadStops()
    {
        int old = target is null ? 0 : stops.IndexOf(target);
        stops = [.. state.Doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Id), .. state.Doc.Frames.Select(f => f.Id)];
        string? keep = target ?? activeId;
        Aim(keep is not null && stops.Contains(keep) ? keep : stops.Count == 0 ? null : stops[Math.Clamp(old, 0, stops.Count - 1)]);
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        ReadStops();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        stops = [];
        Aim(null);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || stops.Count == 0) return;
        int index = target is null ? 0 : stops.IndexOf(target);
        int next = e.Key switch
        {
            Key.Left or Key.Up => Math.Max(0, index - 1),
            Key.Right or Key.Down => Math.Min(stops.Count - 1, index + 1),
            Key.Home => 0,
            Key.End => stops.Count - 1,
            _ => -1,
        };
        if (next < 0) return;
        Aim(stops[next]);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!Fit(out double scale, out Vector move)) return;
        string? id = At(state.Doc, e.GetPosition(this), scale, move) ?? activeId;
        if (id != target) Aim(id);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!IsKeyboardFocused) Aim(null);
    }

    private void Aim(string? id)
    {
        target = id;
        string label = "";
        if (state.FindLiveItem(id) is { } item)
            label = BoardPanelKit.CardLabel(item, full: true);
        else if (id is not null && state.Doc.Frames.Find(f => f.Id == id) is { } frame)
            label = string.IsNullOrWhiteSpace(frame.Title) ? Tr("이름 없는 프레임", "Untitled frame") : frame.Title;
        string name = label.Length == 0 ? hint : label;
        ToolTip = name;
        AutomationProperties.SetName(this, name);
        if (Caption.Text != label && IsKeyboardFocused) Announcements.Say(this, label, "board-map");
        Caption.Text = label;
        if (Fit(out double scale, out Vector move)) DrawFeedback(scale, move);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        Rect all = bounds;
        return new Size(width, all.IsEmpty || all.Width <= 0 ? 0 : Math.Min(MostHeight, (width * all.Height / all.Width) + ((RingWidth + RingGap) * 2)));
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!Fit(out double scale, out Vector move)) return;
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        BoardCanvasColors colors = BoardCanvasColors.FromTheme();
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, move.X, move.Y));
        BoardCoverPainter.Scene(drawingContext, state.Doc, state.BoardDir, pictures, scale, colors, InvalidateVisual);
        drawingContext.Pop();

        DrawFeedback(scale, move);
        drawingContext.DrawDrawing(feedback);
    }

    // Only the ring changes as the pointer travels, not the drawing of every card under it.
    private void DrawFeedback(double scale, Vector move)
    {
        using var dc = feedback.Open();
        string? id = target ?? activeId;
        if (id is null) return;
        Rect place;
        double turn = 0;
        if (state.FindLiveItem(id) is { } item)
        {
            place = new Rect(item.X, item.Y, Math.Max(1, item.W), Math.Max(1, item.H));
            turn = item.Rotation;
        }
        else if (state.Doc.Frames.Find(f => f.Id == id) is { } frame)
            place = new Rect(frame.X, frame.Y, Math.Max(1, frame.W), Math.Max(1, frame.H));
        else return;
        Rect ring = OnMap(place, scale, move);
        ring.Inflate(RingGap, RingGap);
        if (turn != 0) dc.PushTransform(new RotateTransform(turn, ring.X + (ring.Width / 2), ring.Y + (ring.Height / 2)));
        dc.DrawRoundedRectangle(null, BoardPaintKit.Line(Theme.P.Accent.Color, RingWidth), ring, RingRadius, RingRadius);
        if (turn != 0) dc.Pop();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        e.Handled = true;
        jump(Fit(out double scale, out Vector move) ? At(state.Doc, e.GetPosition(this), scale, move) ?? activeId : activeId);
    }

    /// Within the small targets' extra reach take the nearest painted edge. For a true overlap, the last
    /// painted card wins (also on equal Z). Only when there is no card do the frames get a turn.
    internal static string? At(BoardDoc doc, Point at, double scale, Vector move)
    {
        string? best = null;
        double distance = double.PositiveInfinity, layer = double.NegativeInfinity;
        foreach (var i in doc.Items)
            if (i.DeletedAt is null) Try(i.Id, i.X, i.Y, i.W, i.H, i.Rotation, i.Z);
        if (best is not null) return best;
        foreach (var f in doc.Frames) Try(f.Id, f.X, f.Y, f.W, f.H, 0, 0);
        return best;

        void Try(string id, double x, double y, double width, double height, double turn, double z)
        {
            Rect r = OnMap(new Rect(x, y, Math.Max(1, width), Math.Max(1, height)), scale, move);
            Point p = WpfBoardSurface.Unturned(r, turn, at);
            double dx = Math.Max(0, Math.Max(r.Left - p.X, p.X - r.Right)), dy = Math.Max(0, Math.Max(r.Top - p.Y, p.Y - r.Bottom));
            if (dx > (Math.Max(LeastTarget, r.Width) - r.Width) / 2 || dy > (Math.Max(LeastTarget, r.Height) - r.Height) / 2) return;
            double d = (dx * dx) + (dy * dy);
            if (d < distance || (d == distance && z >= layer)) (best, distance, layer) = (id, d, z);
        }
    }

    private static Rect OnMap(Rect board, double scale, Vector move) =>
        new((board.X * scale) + move.X, (board.Y * scale) + move.Y, board.Width * scale, board.Height * scale);

    /// Everything on the board fitted into the map from its top left corner; false while there is nothing to show.
    private bool Fit(out double scale, out Vector move)
    {
        const double edge = RingWidth + RingGap;
        scale = 0;
        move = default;
        Rect all = bounds;
        double width = ActualWidth - (edge * 2), height = ActualHeight - (edge * 2);
        if (all.IsEmpty || all.Width <= 0 || all.Height <= 0 || width <= 0 || height <= 0) return false;
        scale = Math.Min(width / all.Width, height / all.Height);
        move = new Vector(edge - (all.X * scale), edge - (all.Y * scale));
        return true;
    }
}
