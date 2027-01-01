using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Whatever is pressed as a whole on the home, a switch of the PC, its sound output or what is done once, in the form that
/// suits its place (PcTileForm): its icon, on a seat that is lit while it is on, its name, and how it stands.
internal sealed class PcTileView : PcView, IHomePart
{
    private const double NameSize = 14, KeyNameSize = 12, WordsSize = TextSize.Aside, ArrowSize = 9;

    /// A plate under this width is a key, and one under this height low: a wider one is a strip then.
    private const double StripFrom = 150, HighFrom = 90;

    /// How large the seat is on a plate of its own.
    private const double Seat = 36;

    /// A key: its icon stands so far over the middle of the plate, its name so far under the icon, on a low plate and on a
    /// higher one; the room beside the name.
    private const double KeyOver = 9, KeyApart = 22, KeyOverHigh = 12, KeyApartHigh = 26, KeySide = 6;

    /// A strip: from the seat to the words, what stands at the end and the room before each of that, and from what width on
    /// there is some for the switch, and for the level of the microphone before it.
    private const double StripGap = 14, EndGap = 12, MeterWide = 86, MeterHigh = 12, SwitchFrom = 230, MeterFrom = 316;

    /// Tall: from the plate's side and top to the seat, from its foot to the middle of the name, and from the top to that of
    /// how it stands.
    private const double TallSide = 14, TallTop = 12, TallName = 22, TallWords = 30;

    /// A row of 시스템: what its plane goes past it at the start and at the end; how high one with two lines of words is at the
    /// least, its seat, high and low, from that to the words, and from what width on a low one says how it stands.
    public const double LineStart = LauncherSpace.RowPad, LineEnd = 8;
    private const double LineHigh = 43, LineSeat = 32, LineSeatLow = 28, LineGap = 11, LineStateFrom = 170;

    /// A tile: how high and how wide one with a seat is at the least; from its side to that and to the bare icon, the room
    /// over and under the seat together, from the seat to the words, from the side to those of a low one, and what is free
    /// after them.
    public const double TileHigh = 44, SnugWide = 118;
    private const double TileSide = 12, TileEnds = 14, TileGap = 11, TileWordsLow = 38, TileEnd = 8;

    /// Under this width a tile with a seat is a snug one, and what that has in place of the above.
    private const double SnugUnder = 130, SnugSide = 8, SnugGap = 8, SnugEnd = 6;

    /// From the middle of two lines of words up to the name's and down to that of what is under it.
    private const double NameUp = 8.5, WordsDown = 9.5;

    private readonly PcTileForm form;
    private readonly double seatSize; // 0: its icon has no seat
    private readonly TextBlock glyph, name, words, arrow = Theme.Glyph(G.Down, ArrowSize, Theme.P.TextFaint);
    private readonly SmoothBorder? seat;
    private readonly StackPanel digit = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-Row.CapLead, 0, 0, 0) };
    private readonly SwitchKey? turn;
    private readonly GaugeBar? meter;
    private PcRow shown;

    /// `high`: how high its place is, which a tile's seat follows.
    public PcTileView(PcPart part, PcState pc, PcTileForm form, double high) : base(part, pc)
    {
        this.form = form;
        seatSize = form switch
        {
            PcTileForm.Strip or PcTileForm.Tall => Seat,
            PcTileForm.Line => LineSeat,
            PcTileForm.LowLine => LineSeatLow,
            PcTileForm.Tile or PcTileForm.SnugTile => Math.Min(Seat, high - TileEnds),
            _ => 0,
        };
        glyph = Theme.Glyph(' ', form switch { PcTileForm.Tile or PcTileForm.SnugTile => 16, PcTileForm.Line or PcTileForm.LowTile => 15, PcTileForm.LowLine => 14, _ => 17 }, Theme.P.TileOff);
        if (seatSize > 0) seat = Icons.OnTile(glyph, seatSize);
        (name, words) = (Theme.T("", form == PcTileForm.Key ? KeyNameSize : NameSize, Theme.P.Text), Theme.T("", WordsSize, Theme.P.TextFaint));
        foreach (var piece in (UIElement[])[Mark, name, words, arrow, digit]) Children.Add(piece);
        if (form == PcTileForm.Strip) Children.Add(turn = new SwitchKey(on => PcRow.Turn(part, pc, on)));
        if (form == PcTileForm.Strip && part == PcPart.Microphone)
        {
            Children.Add(meter = new GaugeBar(MeterHigh));
            IsVisibleChanged += (_, _) =>
            {
                pc.LevelChanged -= Hear;
                if (IsVisible) pc.LevelChanged += Hear;
            };
        }
        shown = PcRow.Of(part, pc, home: true)!;
        Draw();
    }

    /// The form of one with a plate to itself, of a row of 시스템 and of a tile there.
    public static PcTileForm OnPlate(Size plate) => plate.Width < StripFrom ? PcTileForm.Key : plate.Height < HighFrom ? PcTileForm.Strip : PcTileForm.Tall;
    public static PcTileForm InLine(double high) => high < LineHigh ? PcTileForm.LowLine : PcTileForm.Line;
    public static PcTileForm AsTile(Size tile) => tile.Height < TileHigh || tile.Width < SnugWide ? PcTileForm.LowTile : tile.Width < SnugUnder ? PcTileForm.SnugTile : PcTileForm.Tile;

    /// From the top of a row of 시스템 `high` high to the middle of its name.
    public static double NameIn(double high) => high / 2 - (InLine(high) == PcTileForm.Line ? NameUp : 0);

    /// The heights it has a design for on a plate of its own.
    public static HomeSpec Size => HomeSpec.Between(1, 2, 1, PcKeyView.Wide, 2);

    /// Whether a press on it turns its switch: where the switch stands apart at its end, the rest opens what there is to choose.
    public bool Turns => shown.Switch is not null && turn?.Visibility != Visibility.Visible;

    private FrameworkElement Mark => seat ?? (FrameworkElement)glyph;

    protected override IEnumerable<PcWant> Wants => meter is null ? Part.Wants : [.. Part.Wants, PcWant.Level];

    private void Hear() => meter!.Share = Pc.Level;

    // ── what it says ────────────────────────────────────────────────────────────────────────────
    public bool Pressed => true;

    /// The plane of a key and of a tile is lit with it.
    public bool Lit => shown.Lit && form is PcTileForm.Key or PcTileForm.Tile or PcTileForm.SnugTile or PcTileForm.LowTile;

    public string Said => shown.Words.Length == 0 ? shown.Title : $"{shown.Title}, {shown.Words}";

    public (Panel Place, UIElement Over)? Digit => (digit, Mark);

    protected override void Read()
    {
        var now = PcRow.Of(Part, Pc, home: true)!;
        if (now == shown) return;
        shown = now;
        Draw();
        InvalidateMeasure();
    }

    private bool OnItsPlate => form is PcTileForm.Key or PcTileForm.Strip or PcTileForm.Tall;

    /// In 시스템 a switch says only whether it is on, on a plate of its own what it is connected to.
    private string Stands => !OnItsPlate && shown.Switch is { } on ? PcWords.Stands(on) : shown.Words;

    /// A sound output that can be changed for another.
    private bool Opens => Part == PcPart.Output && Pc.Outputs is { Count: > 1 };

    private void Draw()
    {
        var p = Theme.P;
        glyph.Text = shown.Glyph.ToString();
        (name.Text, words.Text) = (shown.Title, Stands);
        glyph.Foreground = shown.Off ? p.TextFaint : seat is null ? shown.Lit ? p.Text : p.TextDim : shown.Lit ? p.OnFg : p.TileOff;
        name.Foreground = shown.Off ? p.TextFaint : form == PcTileForm.Key && !shown.Lit ? p.TextDim : p.Text;
        words.Foreground = Lit ? p.TextDim : p.TextFaint; // faint words are too little on the lit tile
        // where what is on has a colour the lit tile under it takes too, the seat is a shade on that
        bool sinks = Lit && (p.On.Color == p.TileOn.Color || p.On.Color == p.TileOnHover.Color);
        seat?.Background = sinks ? p.TileKey : shown.Lit ? p.On : p.Tile;
        turn?.Show(shown.Title, shown.Switch == true);
        // a key and a low tile do not say how they stand
        ToolTip = form is not (PcTileForm.Key or PcTileForm.LowTile) ? shown.Help : shown.Help is null ? Said : $"{Said}\n{shown.Help}";
    }

    // ── its place ───────────────────────────────────────────────────────────────────────────────
    /// Where its pieces stand: the middle of the seat or the icon, the name from `NameX` on and how wide it is at the most,
    /// how it stands under the name, or up to `End` where that is given; `WordsAt` null: it is not said.
    private readonly record struct Places(Point Mark, double NameX, double NameAt, double NameWide, double? WordsAt = null, double? End = null);

    private Places In(Size room)
    {
        double wide = room.Width, high = room.Height, half = high / 2;
        bool two = words.Text.Length > 0;
        double first = two ? half - NameUp : half;
        double? second = two ? half + WordsDown : null;
        switch (form)
        {
            case PcTileForm.Key:
                bool low = high < HighFrom;
                double at = half - (low ? KeyOver : KeyOverHigh);
                return new(new(wide / 2, at), KeySide, at + (low ? KeyApart : KeyApartHigh), wide - 2 * KeySide);
            case PcTileForm.Tall:
                return new(new(TallSide + Seat / 2, TallTop + Seat / 2), TallSide, high - TallName, wide - 2 * TallSide, two ? TallWords : null, wide - TallSide);
            case PcTileForm.Strip:
                double from = HomeSpot.Side + Seat + StripGap;
                return new(new(HomeSpot.Side + Seat / 2, half), from, first, wide - HomeSpot.Side - AtEnd(wide - 2 * HomeSpot.Side) - from, second);
            case PcTileForm.Line:
                from = LineStart + LineSeat + LineGap;
                return new(new(LineStart + LineSeat / 2, half), from, first, wide - LineEnd - Arrow - from, second);
            case PcTileForm.LowLine:
                from = LineStart + LineSeatLow + LineGap;
                double end = wide - LineEnd - Arrow;
                return two && end - LineStart >= LineStateFrom
                    ? new(new(LineStart + LineSeatLow / 2, half), from, half, end - from - TextWidth.Of(words.Text, WordsSize, Theme.Regular) - EndGap, half, end)
                    : new(new(LineStart + LineSeatLow / 2, half), from, half, end - from);
            case PcTileForm.Tile or PcTileForm.SnugTile:
                bool snug = form == PcTileForm.SnugTile;
                double corner = Math.Min(Radii.Tile.TopLeft, half), side = corner > seatSize / 2 ? corner - seatSize / 2 : snug ? SnugSide : TileSide; // in a round end as far from all of it
                from = side + seatSize + (snug ? SnugGap : TileGap);
                return new(new(side + seatSize / 2, half), from, first, wide - from - (snug ? SnugEnd : TileEnd), second);
            default:
                return new(new(TileSide + glyph.FontSize / 2, half), TileWordsLow, half, wide - TileWordsLow - TileEnd);
        }
    }

    /// What the arrow of an output takes at the end of a row.
    private double Arrow => Opens ? ArrowSize + EndGap : 0;

    /// What stands at the end of a strip whose words have `inner` takes so much of it.
    private double AtEnd(double inner) => Arrow + (Switches(inner) ? Switch.Wide + EndGap : 0) + (Hears(inner) ? MeterWide + EndGap : 0);

    private bool Switches(double inner) => shown.Switch is not null && inner >= SwitchFrom;

    private bool Hears(double inner) => meter is not null && shown.Switch is not null && inner >= MeterFrom;

    protected override double Own(double width) => HomeGrid.High(2);

    protected override void Lay(Size room)
    {
        static Visibility Seen(bool there) => there ? Visibility.Visible : Visibility.Hidden;
        var at = In(room);
        OnLine.Fit(Mark, double.PositiveInfinity);
        OnLine.Fit(digit, double.PositiveInfinity);
        OnLine.Fit(arrow, double.PositiveInfinity);
        OnLine.Fit(name, at.NameWide);
        OnLine.Fit(words, at.End is null ? at.NameWide : double.PositiveInfinity);
        words.Visibility = Seen(at.WordsAt is not null);
        arrow.Visibility = Seen(Opens && form is PcTileForm.Strip or PcTileForm.Line or PcTileForm.LowLine);
        double inner = room.Width - 2 * HomeSpot.Side;
        if (turn is not null)
        {
            turn.Visibility = Seen(Switches(inner));
            turn.Measure(room);
        }
        if (meter is null) return;
        meter.Visibility = Seen(Hears(inner));
        meter.Measure(new Size(MeterWide, MeterHigh));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var at = In(finalSize);
        double wide = finalSize.Width, half = finalSize.Height / 2, end = wide - HomeSpot.Side;
        OnLine.Centre(Mark, at.Mark.X, at.Mark.Y);
        OnLine.Centre(digit, at.Mark.X, at.Mark.Y);
        if (form == PcTileForm.Key) OnLine.Centre(name, at.Mark.X, at.NameAt);
        else OnLine.Start(name, at.NameX, at.NameAt);
        if (at.End is { } right) OnLine.End(words, right, at.WordsAt ?? half);
        else OnLine.Start(words, at.NameX, at.WordsAt ?? half);
        OnLine.End(arrow, form == PcTileForm.Strip ? end : wide - LineEnd, half);
        if (turn is not null) OnLine.End(turn, end, half);
        meter?.Arrange(new Rect(end - Switch.Wide - EndGap - MeterWide, half - MeterHigh / 2, MeterWide, MeterHigh));
        return finalSize;
    }
}
