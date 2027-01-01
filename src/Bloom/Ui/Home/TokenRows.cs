using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// Models or sessions under one another in a token block, each on one line of the home or, where there is the height for it,
/// on two: the name over the fainter words, and at the end the cost over the tokens. `marked`: with the mark of its AI.
internal static class TokenRows
{
    /// The least and the most two lines take, and under how much room the rows are of one line.
    private const double Least = 48, Most = 72, TwoFrom = 108;

    /// From the middle of a row of two lines to those of its lines, where its words start after a mark, and that one's size.
    private const double Up = 9.5, Down = 10.5, WordsAt = 49, Mark = 16;

    /// The cost's size on a row of two lines, and the room before what is at a row's end.
    private const double CostSize = 14, Gap = 12;

    /// A row no wider than this has no cost on its one line, and one of two lines no tokens under it.
    private const double CostFrom = 170, TokensFrom = 250;

    /// From how wide words on a list stands in two columns.
    public const double ColumnsFrom = 580;

    /// `items` in a block of their own, `lines` a row's height each, in two columns where it is wide.
    public static HomeBody In(IReadOnlyList<TokenItem> items, HomeSpot at, bool marked)
    {
        var on = new Placed(at.Inner, at.Body);
        bool low = at.Body < TwoFrom;
        int fit = low ? at.Rows : InTwo(at.Body), columns = at.Inner >= ColumnsFrom && items.Count > 1 ? 2 : 1, lines = Math.Min(fit, (items.Count + columns - 1) / columns);
        double second = at.Middle + HomeSpot.FromMiddle;
        for (int c = 0; c < columns; c++)
        {
            var part = items.Skip(c * lines).Take(lines).ToList();
            double x = c == 0 ? 0 : second, wide = c > 0 ? at.Inner - second : columns > 1 ? at.Middle - HomeSpot.FromMiddle : at.Inner;
            if (low) OnOne(on, part, x, 0, wide, marked);
            else OnTwo(on, part, x, wide, High(at.Body, lines), marked);
        }
        return HomeBody.Of(on);
    }

    /// How many rows of two lines a height holds, and how high each of `count` is there.
    public static int InTwo(double height) => Math.Max(1, (int)(height / Least));
    public static double High(double height, int count) => Math.Min(Most, height / Math.Max(1, count));

    /// `items` on one line each, from `x` and `y` on, `wide` across.
    public static void OnOne(Placed on, IReadOnlyList<TokenItem> items, double x, double y, double wide, bool marked)
    {
        double lead = marked ? Row.LinedLead : 0, end = wide > CostFrom && items.Count > 0 ? Math.Ceiling(items.Max(i => TextWidth.Of(i.Cost, Row.HomeRest, Theme.Regular))) + Gap : 0;
        double from = NameAndMore.From([.. items.Select(i => (i.Name, (string?)i.More))], Row.LinedSize, lead, end, wide);
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var (row, start) = Line(on, item, x, y + i * HomeGrid.Module, wide, HomeGrid.Module);
            if (marked) row.Put(AiMark.Of(item.Kind, Mark), start, (HomeGrid.Module - Mark) / 2, Mark, Mark);
            row.Put(new NameAndMore(Theme.T(item.Name, Row.LinedSize, Theme.P.Text), Theme.T(item.More, Row.HomeRest, Theme.P.TextFaint), from), start + lead, 0, wide - lead - end, HomeGrid.Module);
            if (end > 0) row.End(Number(item.Cost, Row.HomeRest, Theme.P.TextFaint), start + wide, HomeGrid.Module / 2);
        }
    }

    /// `items` on two lines each, `high` a row, from `x` on and `wide` across.
    public static void OnTwo(Placed on, IReadOnlyList<TokenItem> items, double x, double wide, double high, bool marked)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var (row, start) = Line(on, item, x, i * high, wide, high);
            double middle = high / 2, words = marked ? WordsAt : 0;
            bool both = wide > TokensFrom;
            var cost = Number(item.Cost, CostSize, item.Priced ? Theme.P.Text : Theme.P.TextFaint);
            double taken = TextWidth.Of(item.Cost, CostSize, Theme.Regular);
            if (both)
            {
                taken = Math.Max(taken, TextWidth.Of(item.Tokens, Row.HomeRest, Theme.Regular));
                row.End(Number(item.Tokens, Row.HomeRest, Theme.P.TextFaint), start + wide, middle + Down);
            }
            row.End(cost, start + wide, both ? middle - Up : middle);
            if (marked) row.Put(AiMark.Tile(item.Kind, Row.SeatSize, glyph: Mark), start, middle - Row.SeatSize / 2, Row.SeatSize, Row.SeatSize);
            double room = wide - words - Math.Ceiling(taken) - Gap;
            row.Line(Theme.T(item.Name, Row.LinedSize, Theme.P.Text), start + words, middle - Up, room);
            row.Line(Theme.T(item.More, Row.HomeRest, Theme.P.TextFaint), start + words, middle + Down, room);
        }
    }

    /// The place of one row, which tells all its numbers wherever it is pointed at, and where its words start in it. One that
    /// opens something has a plane past its words under the pointer.
    private static (Placed Row, double Start) Line(Placed on, TokenItem item, double x, double y, double wide, double high)
    {
        double pad = LauncherSpace.RowPad;
        var row = new Placed(wide + 2 * pad, high);
        UIElement part = row;
        if (item.Open is { } open)
        {
            var hit = new InvokeBorder(open) { CornerRadius = Radii.Row, Child = row, ToolTip = item.Tip };
            hit.TakePointer(plane: true);
            AutomationProperties.SetName(hit, item.Name);
            part = hit;
        }
        else (row.Background, row.ToolTip) = (Brushes.Transparent, item.Tip);
        on.Put(part, x - pad, y, wide + 2 * pad, high);
        return (row, pad);
    }

    private static System.Windows.Controls.TextBlock Number(string words, double size, Brush ink)
    {
        var number = Theme.T(words, size, ink, ellipsis: false);
        Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
        return number;
    }
}
