using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The glyph and the name at the start of a row on one of the system view's sheets. Both stand under those of the mixer
/// (MixerLines), each with its ink in the middle of the row.
internal sealed class SheetName : DockPanel
{
    /// From the row's start to the middle of the glyph and to the name.
    private const double Middle = 19, Words = 39;

    private const double GlyphSize = 16;

    /// `lit`: it is on, or the one in use. `off`: there is nothing to press. `strong`: the one in use among its kind.
    public SheetName(char glyph, string name, bool lit = false, bool off = false, bool strong = false)
    {
        var p = Theme.P;
        Children.Add(new Border
        {
            Width = 2 * Middle,
            Margin = new Thickness(0, 0, Words - 2 * Middle, 0),
            Child = Theme.Glyph(glyph, GlyphSize, lit ? p.Text : p.TileOff),
        });
        Children.Add(Theme.Label(name, TextSize.Note, off ? p.TextFaint : p.Text, strong ? Theme.Medium : Theme.Regular, ellipsis: true));
        IsHitTestVisible = false; // the row it is on is pressed
    }
}
