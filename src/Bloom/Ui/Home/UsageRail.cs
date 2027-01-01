using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;

namespace Bloom.Ui;

/// The account's name and reading share a line. All gauges in the band have the same centre,
/// including a ruler, even if a neighbour has a long name, two limits or no gauge at all.
internal static class UsageRail
{
    public const double Between = 18, Full = 170;

    private const double Side = 6, From = UsageFace.MarkSize + Side;
    private const double Figure = 21, CompactFigure = 17, CompactBelow = 146, StackBelow = 110;
    // Leave the system font's full line above the meter, including the optical shift of its ink.
    private const double First = 16, Meter = 34, After = 22, NoteGap = 7;
    private const double StackedFirst = 10, StackedMeter = 46, ClosestNote = 12;

    public static Placed Draw(UsageFace f, double wide, double high, bool full = false)
    {
        var on = new Placed(wide, high);
        double extra = Math.Clamp(high - 2 * HomeGrid.Module, 0, 2 * HomeGrid.Module);
        bool stack = wide < StackBelow;
        double first = (stack ? StackedFirst : First) + Math.Round(extra / 6);
        double rail = (stack ? StackedMeter : Meter) + Math.Round(extra * 3 / 8);
        if (full)
        {
            first = Math.Round((high - 78) / 2) + 15;
            rail = first + 26;
        }
        var value = f.RailValue(full ? 26 : wide < CompactBelow ? CompactFigure : Figure, wide);
        value.Measure(new Size(wide, high));
        // An odd line height rounds the top and the centred ink separately on a pixel-aligned home.
        if (value is InkText) value.MinHeight = 2 * Math.Ceiling(value.DesiredSize.Height / 2);
        // Long balances and the full sign-in button can use the line the gauge would have taken.
        bool under = stack || f.Says.Page is null && value.DesiredSize.Width + From + Side + UsageFace.MarkSize * 2 > wide;
        double to = under ? wide : wide - Math.Ceiling(value.DesiredSize.Width) - Side;
        double room = Math.Max(0, to - From);
        var name = f.RailName(room, out var plan);
        name.Measure(new Size(room, high));
        on.Put(f.Mark(), 0, first - UsageFace.MarkSize / 2, UsageFace.MarkSize, UsageFace.MarkSize);
        if (room >= UsageFace.MarkSize) on.Line(name, From, first, room);
        on.Tag = new UsageCard.ToolLine(Math.Min(to, From + name.DesiredSize.Width + Side), to, first);
        if (under) on.Line(value, 0, stack ? rail - UsageFace.LineHigh : rail, wide);
        else on.End(value, wide, first, wide);
        var bar = f.Bar(full);
        if (bar is not null) on.Put(bar, 0, rail - bar.Height / 2, wide, bar.Height);

        double last = high - Math.Ceiling(UsageFace.LineHigh / 2);
        int rows = 1 + Math.Max(0, (int)((last - rail - ClosestNote) / UsageFace.LineHigh));
        var lines = Lines(f.RailNotes(wide, plan), wide, full ? Math.Min(2, rows) : rows, !full && extra >= HomeGrid.Module);
        double step = UsageFace.LineHigh + (extra >= HomeGrid.Module && lines.Count == 2 ? 3 : 0);
        // Keep the first note clear of the tallest ticks without dropping a reading or moving the rail.
        if (bar is not null && lines.Count > 1)
            step = Math.Min(step, (last - rail - (bar.Height + UsageFace.LineHigh) / 2) / (lines.Count - 1));
        double y = Math.Min(rail + After + Math.Round(extra / 6), last - step * (lines.Count - 1));
        foreach (var line in lines)
        {
            on.Line(line, 0, y, wide);
            y += step;
        }
        return on;
    }

    /// Wrap between complete readings. Only if all rows fill up does a less important item give way.
    private static List<InLine> Lines(List<(FrameworkElement Part, int Priority)> notes, double wide, int rows, bool tall)
    {
        if (notes.Count == 0) return [];
        if (notes.Count == 1) return [new InLine(0, notes[0].Part)];
        const string separator = "·";
        double gap = 2 * NoteGap + Math.Ceiling(TextWidth.Of(separator, UsageFace.RailWordSize, Theme.Regular));
        foreach (var (part, _) in notes) part.Measure(new Size(wide, double.PositiveInfinity));
        List<List<FrameworkElement>> lines = [];
        while (true)
        {
            lines.Clear();
            double used = 0;
            foreach (var (part, _) in notes)
            {
                double width = Math.Ceiling(part.DesiredSize.Width);
                if (lines.Count == 0 || used + gap + width > wide)
                {
                    lines.Add([]);
                    used = 0;
                }
                if (lines[^1].Count != 0) used += gap;
                lines[^1].Add(part);
                used += width;
            }
            if (lines.Count <= rows) break;
            int drop = 0;
            for (int i = 1; i < notes.Count; i++)
                if (notes[i].Priority <= notes[drop].Priority) drop = i;
            notes.RemoveAt(drop);
        }
        // A hand-stretched card can separate the main reset from the secondary windows.
        // Leave a crowded card's wrapping alone so making it taller never hides a reading.
        if (tall && rows > 1 && lines is [{ Count: > 1 } single])
        {
            lines.Insert(0, [single[0]]);
            single.RemoveAt(0);
        }
        return lines.ConvertAll(parts =>
        {
            var line = new InLine(NoteGap);
            foreach (var part in parts)
            {
                if (line.Children.Count > 0) line.Children.Add(Theme.Label(separator, UsageFace.RailWordSize, Theme.P.TextFaint));
                line.Children.Add(part);
            }
            return line;
        });
    }
}
