using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;

namespace Bloom.Ui;

/// A quick key: its glyph on a large seat, lit while it is on, over its name. It is pressed as a whole.
internal sealed class PcKeyView : PcPartView
{
    /// Its seat, the glyph on that, from the seat to the name, and the name's line.
    public const double Seat = 48;
    private const double GlyphSize = 20, Gap = 6, NameHigh = 17, High = Seat + Gap + NameHigh;

    /// The room under the name's letters in their line.
    private const double Under = 4;

    /// The least room it needs from one key to the next.
    public const double Wide = 72;

    private readonly TextBlock glyph, name;
    private readonly SmoothBorder seat;
    private PcKey? shown;

    public PcKeyView(PcPart part, PcState pc) : base(part, pc)
    {
        glyph = Theme.Glyph(part.Glyph, GlyphSize, Theme.P.TileOff);
        seat = Icons.OnTile(glyph, Seat);
        name = Theme.T(part.Name, PcText.Window.Words, Theme.P.TextDim);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(seat);
        Children.Add(name);
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        Read();
    }

    /// The key as it is shown.
    public PcKey Now => shown!;

    protected override void Read()
    {
        var now = PcKey.Of(Part, Pc, home: false)!;
        if (now == shown) return;
        shown = now;
        (glyph.Foreground, name.Foreground) = now.Lit ? (Theme.P.OnFg, Theme.P.Text) : (Theme.P.TileOff, Theme.P.TextDim);
        Opacity = now.Off ? ButtonLook.Unusable : 1;
        ToolTip = now.Help;
        Paint();
    }

    private void Paint()
    {
        var p = Theme.P;
        seat.Background = shown!.Lit ? p.On : IsMouseOver ? p.BtnHover : p.Tile;
        if (!IsMouseOver) SelectedTone.Rested(seat);
    }

    protected override (double Over, double Under) Free => (0, Under);

    protected override double Own(double width) => High;

    protected override Size ArrangeOverride(Size finalSize)
    {
        double top = (finalSize.Height - High) / 2;
        seat.Arrange(new Rect((finalSize.Width - Seat) / 2, top, Seat, Seat));
        name.Arrange(new Rect(0, top + Seat + Gap, finalSize.Width, NameHigh));
        return finalSize;
    }
}
