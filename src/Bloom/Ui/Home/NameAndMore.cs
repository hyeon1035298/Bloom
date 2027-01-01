using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A name and the fainter words after it in a list whose rows all have those on one line down (`from`, from where the names
/// start). Both are cut where their room ends; with no `more` the name has all of it.
internal sealed class NameAndMore : Panel
{
    /// From the longest name to the words after it, and from a cut one to them.
    private const double After = 20, Gap = 12;

    /// How much of the row the names take at the most where not all the words fit, and the least that is left for those after
    /// them; in a row no wider than `WideLeast` there are none.
    private const double NameMost = 0.45, MoreLeast = 44, WideLeast = 300;

    private readonly TextBlock name;
    private readonly TextBlock? more;
    private readonly double from;

    public NameAndMore(TextBlock name, TextBlock? more, double from)
    {
        (this.name, this.more, this.from) = (name, from > 0 ? more : null, from);
        Children.Add(name);
        if (this.more is not null) Children.Add(this.more);
    }

    /// Where the words after the name of each of `rows` start in rows `wide` across, from where the names do, which is `lead`
    /// from the row's start; `end` is what the row's end takes. 0: there is no room for them.
    public static double From(IReadOnlyCollection<(string Name, string? More)> rows, double size, double lead, double end, double wide)
    {
        if (wide <= WideLeast || rows.Count == 0) return 0;
        double after = Math.Ceiling(lead + rows.Max(r => TextWidth.Of(r.Name, size, Theme.Regular)) + After);
        double at = after + Math.Ceiling(rows.Max(r => TextWidth.Of(r.More ?? "", Row.HomeRest, Theme.Regular))) <= wide - end ? after : Math.Min(after, NameMost * wide);
        return wide - end - at >= MoreLeast ? Math.Round(at) - lead : 0;
    }

    protected override Size MeasureOverride(Size available)
    {
        double wide = double.IsFinite(available.Width) ? available.Width : from + MoreLeast;
        name.Measure(new Size(more is null ? wide : Math.Clamp(from - Gap, 0, wide), available.Height));
        more?.Measure(new Size(Math.Max(0, wide - from), available.Height));
        return new Size(more is null ? name.DesiredSize.Width : Math.Min(wide, from + more.DesiredSize.Width), Math.Max(name.DesiredSize.Height, more?.DesiredSize.Height ?? 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        name.Arrange(new Rect(0, 0, name.DesiredSize.Width, final.Height));
        more?.Arrange(new Rect(from, 0, more.DesiredSize.Width, final.Height));
        return final;
    }
}
