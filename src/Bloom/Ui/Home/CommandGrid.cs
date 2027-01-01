using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The commands on a plate: fill one line before the next. Even out the last line only if every command still fits.
internal static class CommandGrid
{
    private const double Single = 200, Aim = 170, Gap = 8, Least = 32;

    /// A key of a home's block: from its side to its sign, how large that is, from the side to the words, after them, and
    /// their size.
    public const double Inset = 12, Sign = 16, Words = 41, End = 10, Letter = 13;

    /// `key`: how wide a key must be for its name; there are fewer beside each other then, but never less than two.
    internal static (int Columns, int Lines) Shape(double wide, double high, int count, double key = 0)
    {
        int columns = wide < Single ? 1 : Math.Max(2, (int)Math.Round(wide / Aim, MidpointRounding.AwayFromZero));
        if (columns > 2) columns = Math.Clamp((int)(Together(wide) / (key + Gap)), 2, columns);
        int room = (int)((high + Gap) / (Least + Gap));
        if (columns > 2 && count <= (columns - 1) * room && count % columns != 0 && count % (columns - 1) == 0) columns--;
        return (columns, Math.Min((count + columns - 1) / columns, room));
    }

    /// The keys with the room after each: their planes go past the words of the head on both sides.
    private static double Together(double wide) => wide + 2 * DayRows.Out + Gap;

    internal static (int Columns, int Lines, int Count) Fit(Section s, HomeSpot at)
    {
        var (columns, lines) = Shape(at.Inner, at.Body, s.Items.Count);
        if (lines > 0 && columns > 2)
        {
            // Include names beyond the last visible line.
            double key = Math.Min(Single, Words + Math.Ceiling(s.Items.Max(item => TextWidth.Of(item.Title, Letter, Theme.Semi))) + End);
            (columns, lines) = Shape(at.Inner, at.Body, s.Items.Count, key);
        }
        return (columns, lines, Math.Min(s.Items.Count, columns * lines));
    }

    public static HomeBody Lay(Section s, HomeSpot at)
    {
        var (columns, lines, count) = Fit(s, at);
        if (lines == 0) return HomeBody.Of(0);
        double across = Together(at.Inner) / columns, down = (at.Body + Gap) / lines;
        Rect Place(int i) => new(i % columns * across - DayRows.Out, i / columns * down, across - Gap, down - Gap);
        Func<ResultItem, Row> make = item => Button(item, down - Gap);
        for (int i = 0; i < count; i++) s.Items[i].Data = make;
        return HomeBody.Of(count, new DayRows(at, Place));
    }

    /// A quiet frame identifies a command, both in the grid and next to the usage sheet.
    internal static SmoothBorder Badge(IconSpec spec)
    {
        var p = Theme.P;
        var ink = p.ContrastTheme ? p.Text : spec.Glyph switch
        {
            G.Folder or G.Document or G.Broom => p.Warn,
            G.Paste => p.Ok,
            G.Sparkle or G.Chat or G.Calendar => p.Accent,
            _ => p.TextDim,
        };
        return new SmoothBorder
        {
            Width = 21,
            Height = 21,
            BorderThickness = new Thickness(1),
            BorderBrush = p.Line,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
            Child = BareIcon.Boxed(spec, 17, spec.Glyph == G.Sparkle ? 12 : 11, ink),
        };
    }

    private static Row Button(ResultItem item, double height)
    {
        var row = new Row(item, height)
        {
            CornerRadius = Radii.Row,
            Padding = new Thickness(0, 0, End, 0),
            Cursor = Cursors.Hand,
            ToolTip = item.Tip ?? item.Subtitle ?? item.Title,
        };
        row.Cells.ColumnDefinitions[0].Width = new GridLength(Inset);
        var sign = Badge(item.Icon);
        sign.HorizontalAlignment = HorizontalAlignment.Left;
        sign.VerticalAlignment = VerticalAlignment.Center;
        row.Add(sign, new GridLength(Words - Inset));
        row.Add(Theme.T(item.Title, Letter, Theme.P.Text, Theme.Semi), new GridLength(1, GridUnitType.Star));
        return row;
    }
}
