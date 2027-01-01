using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Run = System.Windows.Documents.Run;
using Typography = System.Windows.Documents.Typography;

namespace Bloom.Ui;

/// The token blocks of the home in the place each has: what a period cost over its days with the models that used the most
/// beside or under them, those blocks drawn as one, or the days, the models or the sessions alone. From TokenSheet.Rows on the
/// numbers and the days are the whole sheet.
internal static class TokenBlock
{
    /// From how wide words on the models stand beside the days.
    private const double BesideFrom = TokenRows.ColumnsFrom;

    /// The cost, as high as two rows or in a place of three on one line of one: its size, how far it stands out to the left, the
    /// middles of it and of its word, and in one line from it to that.
    private const double CostSize = 38, Out = 2, CostMiddle = 21, WordMiddle = 55, OneCostMiddle = 18, OneWordMiddle = 24, WordAfter = 10;
    private const int OneLineRows = 3;

    /// The other numbers: from how wide a column on they stand beside the cost, each over its word, and the room between two;
    /// else they are a row of their own, from so many rows on, and all three from so wide a column on.
    private const double FactsFrom = 330, FactTop = 5, FactSize = 14, FactLine = 20, FactWord = 18, FactGap = 20, AllFactsFrom = 250;
    private const int FactsRowFrom = 7;

    /// The most rows of a narrow block with the sheet: five models under it.
    private const int SheetMost = TokenSheet.Rows + 5;

    /// The days: how high they are at the least, and at the most where the models come under them, what is free over those, and
    /// between a row of numbers and the day named over the highest one.
    private const double DaysLeast = 2 * HomeGrid.Module, DaysMost = 4 * HomeGrid.Module, DaysOver = 6, DaysUnderFacts = 8;

    /// Block `s` over `view` with the parts `keys` (TokenViews.Summary, Chart, Models, in any order), or `sessions` alone.
    /// `nothing`: what it says in place of its numbers; null: it has some. `month`: the tokens of the last 30 days, which a
    /// shorter period is measured against; null: they are not known.
    public static void Fill(Section s, TokenView view, IReadOnlyList<string> keys, IReadOnlyList<TokenItem>? sessions, string? nothing, long? month = null)
    {
        s.Size = words => SizeOf(keys, sessions is not null, words);
        s.Lay = at =>
        {
            if (nothing is not null) return EmptyBlock.In(nothing, at);
            if (sessions is not null) return TokenRows.In(sessions, at, marked: false);
            if (keys is [TokenViews.Models]) return TokenRows.In(TokenViews.ModelItems(view, HomeBlockView.ListMost), at, marked: true);
            var on = new Placed(at.Inner, at.Body);
            Typography.SetNumeralAlignment(on, FontNumeralAlignment.Tabular);
            if (keys is [TokenViews.Chart]) on.Put(new TokenDays(view), 0, 0, at.Inner, at.Body);
            else Whole(on, view, keys, at, month);
            return HomeBody.Of(on);
        };
    }

    private static HomeSpec SizeOf(IReadOnlyList<string> keys, bool sessions, double words)
    {
        const double withPeriod = 192; // the heading and the single period menu share one line
        if (sessions || keys is [TokenViews.Models]) return HomeSpec.Between(2, 8, 6, withPeriod);
        if (keys is [TokenViews.Chart]) return HomeSpec.Between(2, 6, 4, 176);
        if (!keys.Contains(TokenViews.Summary)) return words >= BesideFrom ? HomeSpec.Between(2, 8, 6, withPeriod) : HomeSpec.Between(2, 11, 6, withPeriod);
        const double least = TokenSheet.Least + 2 * HomeSpot.Side;
        return words >= BesideFrom ? HomeSpec.Between(OneLineRows, 8, TokenSheet.Rows, least) : HomeSpec.Between(2, SheetMost, TokenSheet.Rows, least);
    }

    private static void Whole(Placed on, TokenView view, IReadOnlyList<string> keys, HomeSpot at, long? month)
    {
        bool beside = at.Inner >= BesideFrom;
        double wide = beside ? at.Middle - HomeSpot.FromMiddle : at.Inner;
        if (keys.Contains(TokenViews.Summary) && at.Rows >= TokenSheet.Rows && wide >= TokenSheet.Least)
        {
            double sheet = TokenSheet.Rows * HomeGrid.Module;
            if (beside) Models(on, view, at);
            else if (at.Rows > TokenSheet.Rows) TokenRows.OnOne(on, TokenViews.ModelItems(view, at.Rows - TokenSheet.Rows), 0, sheet, wide, marked: true);
            TokenSheet.Draw(on, view, wide, beside ? at.Body : sheet - (at.Rows > TokenSheet.Rows ? DaysOver : 0), month, string.Join('+', keys));
            return;
        }
        double y = keys.Contains(TokenViews.Summary) ? Numbers(on, view, wide, at.Rows) : 0;
        double days = beside ? at.Body - y : Math.Min(at.Body - y, DaysMost);
        int rows = beside ? 0 : (int)Math.Round((at.Body - y - days) / HomeGrid.Module);
        double under = y > 2 * HomeGrid.Module ? DaysUnderFacts : 0;
        if (days >= DaysLeast) on.Put(new TokenDays(view), 0, y + under, wide, days - under - (rows > 0 ? DaysOver : 0));
        if (beside)
        {
            Models(on, view, at);
            return;
        }
        if (days >= DaysLeast && rows > 0) TokenRows.OnOne(on, TokenViews.ModelItems(view, rows), 0, y + days, wide, marked: true);
    }

    /// The models in the second half of a wide block.
    private static void Models(Placed on, TokenView view, HomeSpot at)
    {
        double x = at.Middle + HomeSpot.FromMiddle;
        bool low = at.Rows <= OneLineRows;
        var models = TokenViews.ModelItems(view, low ? at.Rows : TokenRows.InTwo(at.Body));
        if (low) TokenRows.OnOne(on, models, x, 0, at.Inner - x, marked: true);
        else TokenRows.OnTwo(on, models, x, at.Inner - x, TokenRows.High(at.Body, models.Count), marked: true);
    }

    /// What the period cost and the other numbers at the top of a column; how high they are.
    private static double Numbers(Placed on, TokenView view, double wide, int rows)
    {
        bool one = rows == OneLineRows;
        var (cost, label, tip) = TokenViews.CostFact(view);
        double end = Figure.Wide(cost, CostSize, "", Row.HomeRest, 0) - Out;
        if (one && TextWidth.Of(label, Row.HomeRest, Theme.Regular) > wide - end - WordAfter) label = TokenViews.CostWord;
        Told(on.Line(Figure.Of(cost, CostSize, Theme.P.Text), -Out, one ? OneCostMiddle : CostMiddle, wide + Out), tip);
        Told(on.Line(Theme.T(label, Row.HomeRest, Theme.P.TextFaint), one ? end + WordAfter : 0, one ? OneWordMiddle : WordMiddle, wide - (one ? end + WordAfter : 0)), tip);
        if (one) return HomeGrid.Module;
        var facts = TokenViews.Others(view.Sum);
        if (wide >= FactsFrom)
        {
            Beside(on, facts, end + FactGap, wide);
            return 2 * HomeGrid.Module;
        }
        if (rows < FactsRowFrom) return 2 * HomeGrid.Module;
        InRow(on, wide > AllFactsFrom ? facts : facts[..2], 2 * HomeGrid.Module + HomeGrid.Module / 2, wide);
        return 3 * HomeGrid.Module;
    }

    /// The numbers over their words, from the column's end back as far as `least`.
    private static void Beside(Placed on, IReadOnlyList<(string Value, string Label, string Tip)> facts, double least, double wide)
    {
        double right = wide;
        foreach (var (value, label, tip) in facts.Reverse())
        {
            double across = Math.Ceiling(Math.Max(TextWidth.Of(value, FactSize, Theme.Regular), TextWidth.Of(label, Row.HomeRest, Theme.Regular)));
            if (right - across < least) return;
            var fact = new StackPanel { Children = { Lined(value, FactSize, Theme.P.Text, FactLine), Lined(label, Row.HomeRest, Theme.P.TextFaint, FactWord) } };
            (fact.Background, fact.ToolTip) = (Brushes.Transparent, tip);
            on.Put(fact, right - across, FactTop, across, FactLine + FactWord);
            right -= across + FactGap;
        }
    }

    /// Each number with its word after it on one line, spread over the column.
    private static void InRow(Placed on, IReadOnlyList<(string Value, string Label, string Tip)> facts, double middle, double wide)
    {
        // Measure the exact mixed-script runs. Adding the widths of separate strings
        // misses the space at the font change and can clip the last label.
        var items = facts.Select(f => Fact(f, FactSize, Row.HomeRest)).ToArray();
        foreach (var item in items)
        {
            // Match what is inherited from the panel and the window once the items are attached.
            Typography.SetNumeralAlignment(item, FontNumeralAlignment.Tabular);
            TextOptions.SetTextFormattingMode(item, TextFormattingMode.Display);
            item.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        }
        double used = items.Sum(t => Math.Ceiling(t.DesiredSize.Width));
        double between = Math.Max(0, (wide - used) / Math.Max(1, items.Length - 1)), x = 0;
        foreach (var item in items)
        {
            on.Line(item, x, middle, wide - x);
            x += Math.Ceiling(item.DesiredSize.Width) + between;
        }
    }

    /// A number with its faint word after it, telling all of it.
    public static TextBlock Fact((string Value, string Label, string Tip) fact, double size, double wordSize)
    {
        var said = Theme.T("", wordSize, Theme.P.TextFaint, ellipsis: false);
        said.Inlines.Clear();
        said.Inlines.Add(new Run(fact.Value) { FontSize = size, Foreground = Theme.P.Text });
        said.Inlines.Add(new Run(" " + fact.Label));
        return Told(said, fact.Tip);
    }

    private static TextBlock Lined(string words, double size, Brush ink, double height)
    {
        var line = Theme.T(words, size, ink, ellipsis: false);
        (line.LineHeight, line.LineStackingStrategy) = (height, LineStackingStrategy.BlockLineHeight);
        return line;
    }

    /// `words` telling `tip` from between their letters too.
    private static TextBlock Told(TextBlock words, string tip)
    {
        (words.Background, words.ToolTip) = (Brushes.Transparent, tip);
        return words;
    }
}
