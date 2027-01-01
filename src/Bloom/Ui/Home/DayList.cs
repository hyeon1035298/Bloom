using System;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Lists have the whole width while they fit, else two columns with one tab stop each, the first read before the second.
/// A short list need not ask for more height than it can use, even on a wide home.
internal static class DayList
{
    internal const int Limit = 12;
    internal const double Name = TextSize.Row, Mark = 16, AfterMark = 28, WithTime = 170;
    private const double WithTail = 300, TabGap = 20, TabShare = 0.45;

    /// From this width on what is at a row's end would stand too far from its name.
    private const double OneColumn = 720;

    public static void Bind(Section s, bool notes)
    {
        int most = Math.Clamp(s.Items.Count, 1, 10);
        s.Size = wide => HomeSpec.Between(1, most, Math.Min(5, wide >= OneColumn ? (most + 1) / 2 : most), notes ? 112 : 112 + AfterMark).UpTo(6).Fills();
        s.Lay = at =>
        {
            var (first, count) = Shape(at.Inner, at.Rows, s.Items.Count);
            bool split = count > first;
            double left = split ? at.Middle - DayRows.HalfGap : at.Inner;
            double start = at.Middle + DayRows.HalfGap;
            Column(s, 0, first, left, !notes);
            if (count > first) Column(s, first, count, at.Inner - start, !notes);
            return HomeBody.Of(count, new DayRows(at, i => i < first
                ? DayRows.Line(0, i * HomeGrid.Module, left)
                : DayRows.Line(start, (i - first) * HomeGrid.Module, at.Inner - start)));
        };
    }

    /// How many of `count` things stand in the first column, and how many are shown, in `rows` rows whose words are `wide`
    /// across. Two columns are for what does not fit under each other or gets too wide, and are as long as each other.
    internal static (int First, int Shown) Shape(double wide, int rows, int count)
    {
        int shown = Math.Min(wide >= DayRows.Split ? rows * 2 : rows, count);
        return (shown > rows || shown > 1 && wide >= OneColumn ? (shown + 1) / 2 : shown, shown);
    }

    /// One row factory shared by all the visible items of a column. Only columns with second words need a tab.
    public static void Column(Section s, int first, int end, double wide, bool mark)
    {
        double tab = 0;
        if (wide > WithTail)
        {
            double limit = wide * TabShare;
            for (int i = first; i < end && tab < limit; i++)
            {
                var item = s.Items[i];
                if (string.IsNullOrEmpty(item.Subtitle)) continue;
                double name = TextWidth.Of(item.Title, Name, Theme.Regular);
                tab = Math.Max(tab, name + TabGap + (mark ? AfterMark : 0));
            }
            tab = Math.Min(tab, limit);
        }
        Func<ResultItem, Row> make = item => Row.Words(item, item.Id.StartsWith("note:", StringComparison.Ordinal) && item.Tip is not null, wide, tab, mark);
        for (int i = first; i < end; i++) s.Items[i].Data = make;
    }
}
