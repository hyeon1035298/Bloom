using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The first card of a result's preview: an answer or a question with a small line over and under it, a colour filling the
/// card, or an icon in its middle.
internal sealed class LeadCard : SmoothBorder
{
    private const double FillHeight = 168, IconHeight = 184, GlyphTile = 72, SmallLine = 18, SmallGap = 4, FigureGap = 8; // a figure's line has no room over its digits

    /// An answer in figures up to this long is one figure, not words.
    private const int LongestFigure = 18;

    public LeadCard(PreviewLead lead)
    {
        Role = () => Radii.Raised;
        Background = NoteCard.Plane;
        if (lead.Fill is { } fill)
        {
            Height = FillHeight;
            Background = fill;
            BorderBrush = Theme.P.CardLine;
            BorderThickness = new Thickness(1);
        }
        else if (lead.Icon is { } icon)
        {
            Height = IconHeight;
            var mark = Icons.Build(icon, GlyphTile);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            mark.VerticalAlignment = VerticalAlignment.Center;
            Child = mark;
        }
        else Child = Words(lead);
    }

    private static StackPanel Words(PreviewLead lead)
    {
        var words = new StackPanel { Margin = TextCard.Pad };
        var large = Large(lead);
        if (lead.Above is { Length: > 0 } above) words.Children.Add(Small(above, new Thickness(0, 0, 0, large is Viewbox ? FigureGap : SmallGap)));
        words.Children.Add(large);
        if (lead.Below is { Length: > 0 } below) words.Children.Add(Small(below, new Thickness(0, SmallGap, 0, 0)));
        return words;
    }

    private static FrameworkElement Large(PreviewLead lead)
    {
        string text = lead.Text ?? "";
        if (lead.Answer && text.Length <= LongestFigure && text.Any(char.IsAsciiDigit)) return Figure.Fitted(Figure.Of(text, TextSize.FigureSmall, Theme.P.Text));
        var block = TextCard.Words(text, code: false);
        Typography.SetNumeralAlignment(block, FontNumeralAlignment.Tabular);
        return block;
    }

    private static TextBlock Small(string text, Thickness room)
    {
        var t = PreviewText.Block(text, TextSize.Note, Theme.P.TextFaint, SmallLine);
        t.Margin = room;
        return t;
    }
}
