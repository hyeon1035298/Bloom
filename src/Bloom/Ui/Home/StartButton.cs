using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// One of the four experiments. In a single line the sign stands over its name; in two it stands beside it, as in the keys
/// of 명령 (CommandGrid) where it is wide enough for that.
internal static class StartButton
{
    private const double Sign = 15, Large = 18, Inset = 11, Words = 35, Top = 11, Side = 12, Name = 13;

    /// Under this width the sign, the words and what is beside them are smaller.
    private const double SnugUnder = 160;

    public static Row Of(ResultItem item, double height = 32, bool tall = false, double wide = 0)
    {
        bool snug = !tall && wide < SnugUnder;
        var row = new Row(item, height)
        {
            CornerRadius = Radii.Raised,
            Padding = default,
            Cursor = Cursors.Hand,
            Rest = Theme.P.Raised,
            Background = Theme.P.Raised,
            ToolTip = item.Tip,
        };
        var glyph = Theme.Glyph(item.Icon.Glyph, tall ? Large : snug ? Sign : CommandGrid.Sign, Theme.P.TextDim);
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        var name = Theme.T(item.Title, snug ? Name : CommandGrid.Letter, Theme.P.Text);
        var face = new Grid();
        if (tall)
        {
            glyph.VerticalAlignment = VerticalAlignment.Top;
            glyph.Margin = new Thickness(Side, Top, 0, 0);
            name.VerticalAlignment = VerticalAlignment.Bottom;
            name.Height = 20;
            name.Margin = new Thickness(Side, 0, Side, 8);
        }
        else
        {
            glyph.Margin = new Thickness(snug ? Inset : CommandGrid.Inset, 0, 0, 0);
            name.Margin = new Thickness(snug ? Words : CommandGrid.Words, 0, 6, 0);
        }
        face.Children.Add(glyph);
        face.Children.Add(name);
        var digit = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center,
            Height = 20,
            Margin = new Thickness(0, tall ? Top : 0, 0, 0),
        };
        face.Children.Add(digit);
        row.CapPlace = digit;
        row.CapOver = glyph;
        HomeCard.Dress(row, face, Theme.P.Raised);
        return row;
    }
}
