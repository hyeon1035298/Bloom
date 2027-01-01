using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Bloom.Ui;

/// What one row of a tool's list is made of: a small picture, a name with a fainter line under it, and what stands at the
/// end. The pictures and the ends are on the same lines down the whole list.
internal static class ToolLine
{
    /// A picture's seat, and the room of a bare glyph, which is as wide so that both kinds of row line up.
    public const double Seat = 24;

    private const double SeatGap = 10, EndGap = 10, GlyphSize = 15;
    private const double NameSize = 13, NameHeight = 18, DetailSize = 12, DetailHeight = 17, EndSize = 11.5;

    public static Grid Make(FrameworkElement? lead, FrameworkElement words, FrameworkElement? end)
    {
        var line = new Grid { MinHeight = Seat };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (lead is not null)
        {
            line.Children.Add(new Border { Width = Seat, Margin = new Thickness(0, 0, SeatGap, 0), VerticalAlignment = VerticalAlignment.Center, Child = lead });
        }
        words.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        if (end is not null)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            end.Margin = new Thickness(EndGap, 0, 0, 0);
            Grid.SetColumn(end, 2);
            line.Children.Add(end);
        }
        return line;
    }

    public static TextBlock Glyph(char glyph) => Theme.Glyph(glyph, GlyphSize, Theme.P.TextDim);

    public static TextBlock Name(string text) => TutorialParts.Lines(Theme.T(text, NameSize, Theme.P.Text, Theme.Medium), NameHeight);

    public static TextBlock Detail(string text) => TutorialParts.Lines(Theme.T(text, DetailSize, Theme.P.TextFaint), DetailHeight);

    /// `detail` null or empty: the name alone, in the middle of the row.
    public static FrameworkElement Words(TextBlock name, string? detail) =>
        string.IsNullOrEmpty(detail) ? name : new StackPanel { Children = { name, Detail(detail) } };

    /// A time or a number at the end of a row, its digits all as wide.
    public static TextBlock End(string text)
    {
        var end = Theme.T(text, EndSize, Theme.P.TextFaint, ellipsis: false);
        Typography.SetNumeralAlignment(end, FontNumeralAlignment.Tabular);
        return end;
    }
}
