using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// A mark at the board's edge pointing to a draft card out of sight, so the user sees where it is being written without
/// the view moving: a pill with the accent's dot, the card's title, 작성 중 and an arrow toward the card. A press goes
/// there (the owner moves the view); for screen readers it is a button that does the same.
internal sealed class BoardDraftEdgeMarker : FrameworkElement
{
    /// The pill's height (surface pixels).
    public const double PillHeight = 26;

    /// The longest title shown, in characters; a longer one is cut with an ellipsis.
    public const int MaxTitle = 16;

    private const double PadStart = 10, PadEnd = 9, Gap = 6, DotRadius = 2.5, ArrowWidth = 10;
    private const double TitleSize = 11.5, StateSize = 11, ArrowSize = 9;

    /// Chevrons toward the card: right, left, down, up (Segoe Fluent Icons).
    private const char ArrowRight = '', ArrowLeft = '', ArrowDown = '', ArrowUp = '';

    private readonly Action go;
    private string title = "";
    private Vector toward = new(1, 0);
    private bool pressed;

    /// `go`: what a press does (the view goes to the card).
    public BoardDraftEdgeMarker(Action go)
    {
        ArgumentNullException.ThrowIfNull(go);
        this.go = go;
        Cursor = Cursors.Hand;
        Focusable = false;
        SnapsToDevicePixels = true;
    }

    /// The card's title as far as it has come.
    public string Title
    {
        get => title;
        set
        {
            value ??= "";
            if (value == title) return;
            title = value;
            AutomationProperties.SetName(this, Tr($"{Shown(value)} 작성 중, 카드로 가기", $"{Shown(value)} being written, go to card"));
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// Which way the card is from the mark: (1, 0) right, (-1, 0) left, (0, 1) below, (0, -1) above.
    public Vector Toward
    {
        get => toward;
        set
        {
            if (value == toward) return;
            toward = value;
            InvalidateVisual();
        }
    }

    /// Where the layer puts the mark (surface pixels).
    internal Rect At { get; set; }

    /// Where a mark of `size` stands for a card at `card` out of `sight` (both in surface pixels): on the edge the card is
    /// furthest past, `inset` in from it (`bottomInset` from the bottom, clear of the tool pills), its position along the
    /// edge following the card's centre and kept inside the edge; and which way the card is from it.
    public static (Rect At, Vector Toward) Spot(Rect sight, Rect card, Size size, double inset, double bottomInset)
    {
        double right = card.Left - sight.Right, left = sight.Left - card.Right, below = card.Top - sight.Bottom, above = sight.Top - card.Bottom;
        double most = Math.Max(Math.Max(right, left), Math.Max(below, above));
        var centre = new Point(card.X + (card.Width / 2), card.Y + (card.Height / 2));
        double y = Along(centre.Y - (size.Height / 2), sight.Top + inset, sight.Bottom - bottomInset - size.Height);
        double x = Along(centre.X - (size.Width / 2), sight.Left + inset, sight.Right - inset - size.Width);
        if (most == right) return (new Rect(new Point(sight.Right - inset - size.Width, y), size), new Vector(1, 0));
        if (most == left) return (new Rect(new Point(sight.Left + inset, y), size), new Vector(-1, 0));
        if (most == below) return (new Rect(new Point(x, sight.Bottom - bottomInset - size.Height), size), new Vector(0, 1));
        return (new Rect(new Point(x, sight.Top + inset), size), new Vector(0, -1));
    }

    /// `value` kept between `low` and `high`; at `low` when there is no room between them.
    private static double Along(double value, double low, double high) => Math.Max(low, Math.Min(value, high));

    /// `title` as the mark shows it: at most MaxTitle characters (a surrogate pair kept whole), then an ellipsis.
    public static string Shown(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        title = title.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (title.Length <= MaxTitle) return title;
        int cut = char.IsHighSurrogate(title[MaxTitle - 1]) ? MaxTitle - 1 : MaxTitle;
        return title[..cut].TrimEnd() + "…";
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var (name, state) = Words(Colors());
        double words = name.Text.Length > 0 ? name.Width + Gap : 0;
        return new Size(Math.Ceiling(PadStart + (DotRadius * 2) + Gap + words + state.Width + Gap + ArrowWidth + PadEnd), PillHeight);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var dc = drawingContext;
        var c = Colors();
        var pill = new Rect(RenderSize);
        double r = pill.Height / 2, mid = r;
        // a soft shadow under it, as the board's floating pills have
        var shadow = BoardPaintKit.Alpha(Color.FromRgb(0x08, 0x08, 0x10), c.Dark ? (byte)0x40 : (byte)0x18);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(shadow), null, new Rect(pill.X - 1, pill.Y + 2, pill.Width + 2, pill.Height + 1), r + 1, r + 1);
        dc.DrawRoundedRectangle(BoardPaintKit.Fill(c.CardBg), BoardPaintKit.Line(c.Accent, 1), Rect.Inflate(pill, -0.5, -0.5), r - 0.5, r - 0.5);

        double x = PadStart;
        dc.DrawEllipse(BoardPaintKit.Fill(c.Accent), null, new Point(x + DotRadius, mid), DotRadius, DotRadius);
        x += (DotRadius * 2) + Gap;
        var (name, state) = Words(c);
        if (name.Text.Length > 0)
        {
            BoardPaintKit.DrawMid(dc, name, x, mid);
            x += name.Width + Gap;
        }
        BoardPaintKit.DrawMid(dc, state, x, mid);
        char arrow = toward.X > 0 ? ArrowRight : toward.X < 0 ? ArrowLeft : toward.Y > 0 ? ArrowDown : ArrowUp;
        BoardPaintKit.Glyph(dc, arrow, ArrowSize, c.TextDim, new Point(pill.Right - PadEnd - (ArrowWidth / 2), mid));
    }

    /// The press is the mark's: the board under it does not start a selection or a drag.
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left) return;
        pressed = true;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseLeftButtonUp(e);
        if (!pressed) return;
        pressed = false;
        e.Handled = true;
        go();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        pressed = false;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private static BoardCanvasColors Colors() => BoardCanvasColors.FromTheme();

    /// The title and 작성 중 as drawn: the title in the card's ink, the state in the accent made readable on the pill.
    private (FormattedText Name, FormattedText State) Words(BoardCanvasColors c)
    {
        var name = BoardPaintKit.Text(Shown(title), BoardPaintKit.Medium, TitleSize, c.Text);
        var state = BoardPaintKit.Text(Tr("작성 중", "Writing"), BoardPaintKit.Medium, StateSize, BoardPaintKit.Readable(c.Accent, c.CardBg));
        return (name, state);
    }

    private sealed class Peer(BoardDraftEdgeMarker owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => "Button";

        public override object? GetPattern(PatternInterface patternInterface) => patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);

        public void Invoke() => owner.Dispatcher.BeginInvoke(owner.go); // after UI Automation's call returns, as a press's work runs
    }
}
