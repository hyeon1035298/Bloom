using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A block's lead (its first child: a running timer, what a period cost) with the rest beside it where the column is wide
/// enough, else under it. The lead takes the same width in every block, so what stands beside it starts on one line down
/// the column.
internal sealed class LeadBeside : Panel
{
    /// The lead with the room after it, and the least the rest needs beside it.
    private const double LeadWidth = 302, RestLeast = 230;

    /// The room between the lead and what is beside it, and between the lead and what is under it.
    public double Gap { get; init; }

    public double GapUnder { get; init; }

    /// How far the lead stands in from the panel's sides, where the panel is as wide as its rows' planes (a row brings
    /// its own margin).
    public double Inset { get; init; }

    private bool beside;

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsFinite(available.Width) ? available.Width : LeadWidth + RestLeast;
        beside = width - LeadWidth >= RestLeast;
        double lead = 0, rest = 0;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            double wide = i == 0 ? beside ? LeadWidth - Gap : width - 2 * Inset : beside ? width - LeadWidth : width;
            c.Measure(new Size(Math.Max(0, wide), double.PositiveInfinity));
            if (i == 0) lead = c.DesiredSize.Height;
            else rest += c.DesiredSize.Height;
        }
        return new Size(width, beside ? Math.Max(lead, rest) : lead + (rest > 0 ? GapUnder + rest : 0));
    }

    protected override Size ArrangeOverride(Size final)
    {
        if (InternalChildren.Count == 0) return final;
        var first = InternalChildren[0];
        double lead = first.DesiredSize.Height;
        first.Arrange(new Rect(Inset, 0, Math.Max(0, beside ? LeadWidth - Gap : final.Width - 2 * Inset), lead));
        double x = beside ? LeadWidth : 0, y = beside ? 0 : lead + GapUnder;
        for (int i = 1; i < InternalChildren.Count; i++)
        {
            var c = InternalChildren[i];
            // one thing alone beside the lead has the lead's height to stand in (at its foot, by its own alignment)
            double tall = beside && InternalChildren.Count == 2 ? Math.Max(lead, c.DesiredSize.Height) : c.DesiredSize.Height;
            c.Arrange(new Rect(x, y, Math.Max(0, final.Width - x), tall));
            y += tall;
        }
        return final;
    }
}
