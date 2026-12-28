using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// A part of the PC that is a row (PcRow): its glyph on a seat, lit while it is on, beside its name over what there is to
/// say of it.
internal sealed class SeatedName : DockPanel
{
    public const double Seat = 36;

    private const double GlyphSize = 17, Gap = 12;

    /// Between the name and the words under it.
    private const double Between = 1;

    private readonly TextBlock glyph = Theme.Glyph(' ', GlyphSize, Theme.P.TileOff);
    private readonly TextBlock name = Theme.T("", PcText.Window.Name, Theme.P.Text), words = Theme.T("", PcText.Window.Words, Theme.P.TextFaint);
    private readonly SmoothBorder seat;

    public SeatedName()
    {
        seat = Icons.OnTile(glyph, Seat);
        seat.Margin = new Thickness(0, 0, Gap, 0);
        Children.Add(seat); // at the left, as a dock's children are
        Children.Add(CardRow.Words(name, words, Between));
        IsHitTestVisible = false; // the row it is on is pressed
    }

    public void Show(PcRow row)
    {
        var p = Theme.P;
        glyph.Text = row.Glyph.ToString();
        (glyph.Foreground, seat.Background) = row.Lit ? (p.OnFg, p.On) : (p.TileOff, p.Tile);
        seat.Opacity = row.Off ? ButtonLook.Unusable : 1;
        name.Text = row.Title;
        name.Foreground = row.Off ? p.TextFaint : p.Text;
        words.Text = row.Words;
        words.Visibility = row.Words.Length == 0 ? Visibility.Collapsed : Visibility.Visible; // its name stands in the middle then
    }
}
