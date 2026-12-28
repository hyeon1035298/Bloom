using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The line over a picture card chosen alone: AI에게 보내기, the quick ways to look at it as small pictures of itself, 연결,
/// 고정, 더보기 (the work card with the rest) and 삭제. It stands above the card, below it when the board's top is too
/// near, and follows the view. With less room the pictures lose their names and stand on a row of their own.
internal sealed class BoardImageLine : SmoothBorder, IDisposable
{
    /// The ways to look at the picture that always stand here; another one stands with them while it is the one in use.
    private static readonly ImageFilter[] Quick = [ImageFilter.Normal, ImageFilter.ValueL, ImageFilter.FlipH];

    private const double Tall = 60, StackedTall = 88, Away = 16;
    private const double CellWidth = 54, StackedCell = 44, PictureWidth = 42, PictureHeight = 26, RingWidth = 2;
    private const char MoreGlyph = '\uE712';

    /// The decode the small pictures are made from.
    private const int DecodeWidth = 128;

    private readonly BoardUiState state;
    private readonly WpfBoardSurface surface;
    private readonly BoardInlineEditor editor;
    private readonly IBoardImageProvider pictures;
    private readonly FrameworkElement firstRule, secondRule;
    private readonly StackPanel filters = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<(ImageFilter Filter, SmoothBorder Face, SmoothBorder Ring, SmoothBorder Picture, TextBlock Name)> cells = [];
    private readonly SmoothBorder pin, more, delete;
    private double rowWidth, stackedWidth;
    private string pictured = "";
    private bool stacked, disposed;

    public BoardImageLine(BoardUiState state, WpfBoardSurface surface, BoardInlineEditor editor, IBoardImageProvider pictures)
    {
        this.state = state;
        this.surface = surface;
        this.editor = editor;
        this.pictures = pictures;
        Height = Tall;
        Padding = new Thickness(6, 0, 6, 0);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu;
        Visibility = Visibility.Collapsed;

        var mark = Theme.Sparkle(14, Theme.P.Text);
        mark.VerticalAlignment = VerticalAlignment.Center;
        var sendWords = Theme.Label(Tr("AI에게 보내기", "Send to AI"), 13, Theme.P.Text, inBorder: true);
        sendWords.Margin = new Thickness(8, 0, 0, 0);
        var sendRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        sendRow.Children.Add(mark);
        sendRow.Children.Add(sendWords);
        var send = Button(sendRow, Tr("AI에게 보내기", "Send to AI"), () => With(card => state.SendToAi([card.Id])));
        send.Padding = new Thickness(10, 0, 12, 0);

        firstRule = Rule();
        secondRule = Rule();
        foreach (var (filter, name, tip) in BoardImageFilters.All()) AddCell(filter, name, tip);

        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        tools.Children.Add(Tool(G.Link, Tr("연결", "Connect"), () => With(card => surface.Connect(card.Id))));
        pin = Tool(G.Pin, "", () => With(card => Set(card.Id, "locked", !card.Locked)));
        more = Tool(MoreGlyph, Tr("더보기", "More"), () => state.SetWorkCardAsked(!state.WorkCardAsked));
        delete = Tool(G.Delete, Tr("삭제", "Delete"), surface.DeleteChosen, Theme.P.Danger);
        tools.Children.Add(pin);
        tools.Children.Add(more);
        tools.Children.Add(delete);

        var grid = new Grid();
        for (int i = 0; i < 5; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        UIElement[] parts = [send, firstRule, filters, secondRule, tools];
        for (int i = 0; i < parts.Length; i++)
        {
            Grid.SetColumn(parts[i], i);
            grid.Children.Add(parts[i]);
        }
        Child = grid;

        state.SelectionChanged += Place;
        state.SnapshotChanged += Place;
        state.UiModeChanged += Place;
        state.WorkCardAskedChanged += Place;
        state.ViewportChanged += Place;
        surface.DragChanged += Place;
        surface.SizeChanged += OnSurfaceSized;
        editor.IsVisibleChanged += OnEditorShown;
        Restyle();
        Place();
    }

    /// QA: the pictures stand on a row of their own.
    internal bool StackedForQa => stacked;

    public override void Restyle()
    {
        base.Restyle();
        BoardPanelKit.PaintFloating(this);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.SelectionChanged -= Place;
        state.SnapshotChanged -= Place;
        state.UiModeChanged -= Place;
        state.WorkCardAskedChanged -= Place;
        state.ViewportChanged -= Place;
        surface.DragChanged -= Place;
        surface.SizeChanged -= OnSurfaceSized;
        editor.IsVisibleChanged -= OnEditorShown;
    }

    /// The line's place for a card at `card` (screen) on a board of `stage`: over the card from its left edge, under it when
    /// the top is too near, at the board's top when neither has room.
    internal static Point Where(Rect card, Size stage, double w, double h)
    {
        double gap = BoardPanelKit.Gap;
        double x = Math.Clamp(card.Left, gap, Math.Max(gap, stage.Width - gap - w));
        double y = card.Top - Away - h;
        if (y < gap) y = card.Bottom + Away + h <= stage.Height - BoardToolRow.BottomReserve ? card.Bottom + Away : gap;
        return new Point(Math.Round(x), Math.Round(Math.Min(y, stage.Height - BoardToolRow.BottomReserve - h)));
    }

    private void OnSurfaceSized(object sender, SizeChangedEventArgs e) => Place();

    private void OnEditorShown(object sender, DependencyPropertyChangedEventArgs e) => Place();

    private void Place()
    {
        if (disposed) return;
        var stage = new Size(surface.ActualWidth, surface.ActualHeight);
        if (state.LonePicture is not { } card || state.ViewMode != BoardViewMode.Board || editor.IsEditing || surface.Dragging || stage.Width < 1)
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Rect at = state.Viewport.WorldToScreen(new Rect(card.X, card.Y, Math.Max(1, card.W), Math.Max(1, card.H)));
        if (!new Rect(stage).IntersectsWith(at))
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Show(card);
        Fit(stage.Width - (BoardPanelKit.Gap * 2));
        Point place = Where(at, stage, Width, Height);
        Margin = new Thickness(place.X, place.Y, 0, 0);
        Visibility = Visibility.Visible;
    }

    /// The card's state on the buttons, and its small pictures when it is another picture than before.
    private void Show(BoardItem card)
    {
        var chosen = card.Image!.Filter;
        foreach (var (filter, face, ring, _, name) in cells)
        {
            bool on = filter == chosen;
            var seen = on || Array.IndexOf(Quick, filter) >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (face.Visibility != seen)
            {
                face.Visibility = seen;
                rowWidth = 0; // measured again
            }
            ring.BorderBrush = on ? Theme.P.Text : Brushes.Transparent;
            name.Foreground = on ? Theme.P.Text : Theme.P.TextDim;
            AutomationProperties.SetItemStatus(face, on ? Tr("선택됨", "Selected") : "");
        }
        Light(pin, card.Locked);
        string pinName = card.Locked ? Tr("고정 해제", "Unpin") : Tr("고정", "Pin");
        pin.ToolTip = pinName;
        AutomationProperties.SetName(pin, pinName);
        Light(more, state.WorkCardAsked);
        BoardPanelKit.SetEnabled(delete, !card.Locked); // a pinned card is not deleted

        if (pictured == card.Image.AssetHash) return;
        pictured = card.Image.AssetHash;
        foreach (var cell in cells) cell.Picture.Background = Theme.P.Tile;
        Fill();
    }

    /// The small pictures, now or when the picture has been read.
    private void Fill()
    {
        if (disposed || state.LonePicture is not { Image: { } image } || image.AssetHash != pictured) return;
        if (pictures.GetImage(state.BoardDir, image.AssetHash, image.Extension, DecodeWidth, Fill) is not BitmapSource picture) return;
        foreach (var cell in cells) cell.Picture.Background = BoardImageFilters.Brush(picture, cell.Filter);
    }

    /// One row when `room` is wide enough for it, else two.
    private void Fit(double room)
    {
        if (rowWidth <= 0)
        {
            Stack(false);
            rowWidth = Wide();
            Stack(true);
            stackedWidth = Wide();
        }
        Stack(room < rowWidth);
        Width = stacked ? stackedWidth : rowWidth;
    }

    /// The width the parts take as they stand now (the line itself may be hidden and measures nothing then).
    private double Wide()
    {
        Child!.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(Child.DesiredSize.Width + Padding.Left + Padding.Right + BorderThickness.Left + BorderThickness.Right);
    }

    private void Stack(bool on)
    {
        if (stacked == on) return;
        stacked = on;
        Height = stacked ? StackedTall : Tall;
        firstRule.Visibility = secondRule.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetRow(filters, stacked ? 1 : 0);
        Grid.SetColumn(filters, stacked ? 0 : 2);
        Grid.SetColumnSpan(filters, stacked ? 5 : 1);
        filters.Margin = new Thickness(0, 0, 0, stacked ? 6 : 0);
        foreach (var cell in cells)
        {
            cell.Face.Width = stacked ? StackedCell : CellWidth;
            cell.Name.Visibility = stacked ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    // ── the pieces ──────────────────────────────────────────────────────────────────────────────

    private void AddCell(ImageFilter filter, string name, string tip)
    {
        var picture = new SmoothBorder { Width = PictureWidth, Height = PictureHeight, CornerRadius = new CornerRadius(6), Background = Theme.P.Tile };
        var ring = new SmoothBorder { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(RingWidth), HorizontalAlignment = HorizontalAlignment.Center, Child = picture };
        var words = Theme.T(name, 12, Theme.P.TextDim, ellipsis: false);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.Margin = new Thickness(-4, 2, -4, 0);
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(ring);
        column.Children.Add(words);
        var face = new InvokeBorder(() => With(card => Set(card.Id, "image.filter", filter)))
        {
            Role = () => Radii.Row,
            Width = CellWidth,
            Background = Brushes.Transparent,
            ToolTip = tip,
            Child = column,
        };
        AutomationProperties.SetName(face, tip);
        face.TakePointer();
        face.TakeKeyboard();
        cells.Add((filter, face, ring, picture, words));
        filters.Children.Add(face);
    }

    private static SmoothBorder Tool(char glyph, string name, Action press, Brush? ink = null)
    {
        var button = Button(Theme.Glyph(glyph, 14, ink ?? Theme.P.Text), name, press);
        button.Width = ActionButton.SmallHeight;
        button.Margin = new Thickness(1, 0, 0, 0);
        return button;
    }

    private static InvokeBorder Button(UIElement content, string name, Action press)
    {
        var button = new InvokeBorder(press)
        {
            Role = () => Radii.Control(ActionButton.SmallHeight),
            Height = ActionButton.SmallHeight,
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
            Child = content,
        };
        AutomationProperties.SetName(button, name);
        ButtonPress.On(button, _ => Paint(button));
        button.TakePointer();
        button.TakeKeyboard();
        Paint(button);
        return button;
    }

    /// A button that is on keeps the chosen plane (Tag).
    private static void Light(SmoothBorder button, bool on)
    {
        button.Tag = on;
        AutomationProperties.SetItemStatus(button, on ? Tr("켜짐", "On") : "");
        Paint(button);
    }

    private static void Paint(SmoothBorder button) => button.Background = button.Tag is true ? Theme.P.Selected : button.IsMouseOver ? Theme.P.Hover : Brushes.Transparent;

    private static PartLine Rule() => new(upright: true) { Height = 20, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };

    private void With(Action<BoardItem> act)
    {
        if (state.LonePicture is { } card) act(card);
    }

    private void Set<T>(string id, string field, T value) => state.ApplyOps([state.Session.Ops.SetField(id, field, value, BoardOpFactory.NewBatchId())]);
}
