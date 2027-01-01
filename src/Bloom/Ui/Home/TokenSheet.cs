using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ai;

namespace Bloom.Ui;

/// The token block where it is high enough for all of it: the whole number of tokens, the meter of what kinds they are with a
/// row for each, and the days as low bars. The lines keep their places whatever the numbers say; only what a line says and how
/// far a bar reaches move, so nothing on the home is laid out again as they do.
internal static class TokenSheet
{
    /// The rows it takes at the least, and the least width.
    public const int Rows = 8;
    public const double Least = 220;

    /// The middles of its lines from the top, from one kind's to the next, and where the bars begin.
    private const double Covers = 6, Total = 37, Meter = 72, Kinds = 106, Kind = 32, Days = 240;
    internal const double BarsFrom = 254;

    // Leave the summary and captions at their natural height. Only the plot grows,
    // and it stays at least three units wide for every two units of height.
    internal static double PlotLimit(double width) => width * 2 / 3;

    private const double TotalSize = 24, UnitSize = 12, UnitGap = 8, Words = 13, Small = 12;

    /// A kind's colour, where its name starts, the room of its share at the end and that before its number.
    private const double Swatch = 8, NameFrom = 18, ShareWide = 42, NumberGap = 8, Between = 16;

    /// The plane of a row under the pointer, and how far it goes past the words.
    private const double Plane = 28, Past = 6;

    private const double TagHigh = 18, TagSize = 11.5, TagSide = 6;

    /// Puts it on `on`, `wide` by `high` from its corner. `month`: the tokens of the last 30 days, which the meter and the
    /// share beside the total go by; null, or for a longer period: the period itself. `key`: the block's place on the home.
    public static void Draw(Placed on, TokenView view, double wide, double high, long? month, string key) =>
        on.Put(Summary(on, view, wide, month, key), 0, BarsFrom, wide, high - BarsFrom);

    // The overview lays out the bars separately so they can stretch without rebuilding the summary.
    internal static TokenDays Summary(Placed on, TokenView view, double wide, long? month, string key)
    {
        long all = view.Sum.Total;
        long[] counts = TokenViews.CountsOf(view.Sum);
        Head(on, view, wide);

        var tag = month is > 0 && all <= month ? Tag((double)all / month.Value) : null;
        double room = wide - (tag is null ? 0 : tag.Width + Between);
        bool whole = Fits(all, room);
        if (!whole && tag is not null && Fits(all, wide)) (tag, room, whole) = (null, wide, true);
        if (tag is not null) on.Put(tag, wide - tag.Width, Total - TagHigh / 2, tag.Width, TagHigh);
        var total = on.Line(Figure.Of("", TotalSize, Theme.P.Text, TokenViews.TokensWord, UnitSize, UnitGap), 0, Total, room);
        total.Width = room;
        AutomationProperties.SetName(total, $"{TokenViews.Whole(all)} {TokenViews.TokensWord}");

        var meter = on.Put(new TokenMeter(), 0, Meter - TokenMeter.High / 2, wide, TokenMeter.High);

        string[] names = TokenViews.KindNames;
        double numbers = wide - ShareWide - NameFrom - Math.Ceiling(names.Max(n => TextWidth.Of(n, Words, Theme.Regular))) - 2 * NumberGap;
        bool Holds(IEnumerable<double> of) => of.All(n => WideOf(TokenViews.Whole((long)n)) <= numbers);
        bool full = Holds(counts.Select(c => (double)c));
        var said = new (TextBlock Number, TextBlock Share)[counts.Length];
        for (int i = 0; i < counts.Length; i++) said[i] = KindRow(on, view.Sum, i, names[i], numbers, wide, Kinds + i * Kind);

        string span = TokenViews.Span(view), average = TokenViews.Average(view);
        on.Line(Theme.T(span, Small, Theme.P.TextFaint), 0, Days, wide);
        // Rounding the digits separately can leave the last glyph outside DesiredSize.
        // Use the remaining line, not the measured word, as the right-aligned text box.
        double averageRoom = wide - Of(span, Small) - Between;
        if (Math.Max(Of(average, Small), TextWidth.Designed(average, Small, Theme.Regular)) <= averageRoom)
        {
            var label = Theme.T(average, Small, Theme.P.TextFaint, ellipsis: false);
            (label.Width, label.TextAlignment) = (averageRoom, TextAlignment.Right);
            on.End(label, wide, Days);
        }
        var days = new TokenDays(view, quiet: true);

        void Show(TokenFrame f)
        {
            Figure.Set(total, Say(f.Counts.Sum(), whole));
            string[] shares = TokenViews.Shares(f.Counts);
            for (int i = 0; i < said.Length; i++)
            {
                Set(said[i].Number, Say(f.Counts[i], full));
                Set(said[i].Share, shares[i]);
            }
            (meter.Parts, days.Heights) = (f.Parts, f.Bars);
        }
        var rest = TokenFrame.Of(view, Math.Max(all, month ?? 0));
        _ = new TokenMotion<TokenFrame>(on, key, rest, last =>
        {
            // numbers too long for the lines would be cut on their way down: those start where they end
            bool held = (!whole || Fits((long)last.Counts.Sum(), room)) && (!full || Holds(last.Counts));
            return rest.From(held ? last : last with { Counts = rest.Counts }, view.Period);
        }, Show);
        return days;
    }

    /// What the numbers cover, and at the line's end what they cost with the calls and the cache hits: the cost always, the
    /// others while they have the room.
    private static void Head(Placed on, TokenView view, double wide)
    {
        string covers = TokenViews.Covers(view);
        var others = TokenViews.Others(view.Sum);
        List<(string Value, string Label, string Tip)> facts = [TokenViews.CostFact(view), others[1], others[2]];
        double WideOf((string Value, string Label, string Tip) f) => Of(f.Value + " " + f.Label, Small);
        double Needs() => facts.Sum(WideOf) + (facts.Count - 1) * Between;
        double after = Of(covers, Small) + Between;
        while (facts.Count > 1 && after + Needs() > wide) facts.RemoveAt(facts.Count - 1);
        if (after + Needs() <= wide) on.Line(Theme.T(covers, Small, Theme.P.TextFaint, ellipsis: false), 0, Covers);
        double x = wide;
        for (int i = facts.Count - 1; i >= 0; i--)
        {
            on.End(TokenBlock.Fact(facts[i], Small, Small), x, Covers, x);
            x -= WideOf(facts[i]) + Between;
        }
    }

    private static (TextBlock Number, TextBlock Share) KindRow(Placed on, TokenCounts sum, int kind, string name, double numbers, double wide, double middle)
    {
        var line = new Placed(wide + 2 * Past, Plane);
        var row = new SmoothBorder { CornerRadius = Radii.Row, Background = Brushes.Transparent, ToolTip = TokenViews.KindTip(sum, kind), Child = line };
        row.MouseEnter += (_, _) => row.Background = Theme.P.Hover;
        row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
        line.Put(TokenMeter.Swatch(kind), Past, (Plane - Swatch) / 2, Swatch, Swatch);
        line.Line(Theme.T(name, Words, Theme.P.Text, ellipsis: false), Past + NameFrom, Plane / 2);
        // as wide whatever they say, so that a new number asks nothing of what they stand on
        TextBlock Number(double size, Brush ink, double room, double right)
        {
            var t = Theme.T("", size, ink, ellipsis: false);
            (t.Width, t.TextAlignment) = (room, TextAlignment.Right);
            return line.End(t, right, Plane / 2);
        }
        var number = Number(Words, Theme.P.Text, numbers, Past + wide - ShareWide - NumberGap);
        var share = Number(Small, Theme.P.TextFaint, ShareWide, Past + wide);
        AutomationProperties.SetName(number, TokenViews.Whole(TokenViews.CountsOf(sum)[kind]));
        on.Put(row, -Past, middle - Plane / 2, wide + 2 * Past, Plane);
        return (number, share);
    }

    /// How much of the last 30 days a period is.
    private static SmoothBorder Tag(double share)
    {
        var (words, tip) = TokenViews.OfMonth(share);
        var said = Theme.Label(words, TagSize, Theme.P.TextFaint, inBorder: true);
        said.HorizontalAlignment = HorizontalAlignment.Center;
        return new SmoothBorder { Width = Of(words, TagSize) + 2 * TagSide, Height = TagHigh, CornerRadius = Radii.Control(TagHigh), Background = Theme.P.Key, ToolTip = tip, Child = said };
    }

    private static string Say(double count, bool whole) => whole ? TokenViews.Whole((long)Math.Round(count)) : TokenViews.Count((long)Math.Round(count));

    private static bool Fits(long total, double room) => Figure.Wide(TokenViews.Whole(total), TotalSize, TokenViews.TokensWord, UnitSize, UnitGap) <= room;

    /// As wide as so many noughts: the digits are all as wide as one.
    private static double WideOf(string number) => Of(string.Concat(number.Select(c => char.IsAsciiDigit(c) ? '0' : c)), Words);

    private static double Of(string words, double size) => Math.Ceiling(TextWidth.Of(words, size, Theme.Regular));

    private static void Set(TextBlock line, string words)
    {
        if (line.Text != words) line.Text = words;
    }
}
