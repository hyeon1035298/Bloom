using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// The PC's drives, each with the room left on it over a ruler of how full it is.
internal sealed class PcStorageView : PcPartView
{
    private const double GlyphSize = 13, WordsHigh = 18;

    /// From a drive's glyph to its name, and between that and the room left.
    private const double Indent = 24, Gap = 12;

    /// From the words' top to the ruler, how tall it is, and from one drive to the next.
    private const double BarTop = 24, BarHigh = 12, Next = SystemLines.LowRow;

    private sealed record Line(TextBlock Glyph, TextBlock Name, TextBlock Free, GaugeBar Used);

    private readonly List<Line> lines = [];
    private readonly TextBlock checking = Theme.T(PcWords.Checking, PcText.Window.Words, Theme.P.TextFaint);
    private IReadOnlyList<PcDrive> shown = [];

    public PcStorageView(PcState pc) : base(PcPart.Storage, pc)
    {
        Children.Add(checking);
        Read();
    }

    protected override void Read()
    {
        var drives = Pc.Drives ?? [];
        if (drives.SequenceEqual(shown)) return;
        bool more = drives.Count != shown.Count;
        shown = drives;
        checking.Visibility = drives.Count == 0 ? Visibility.Visible : Visibility.Hidden;
        while (lines.Count > drives.Count)
        {
            foreach (var piece in Pieces(lines[^1])) Children.Remove(piece);
            lines.RemoveAt(lines.Count - 1);
        }
        while (lines.Count < drives.Count)
        {
            var p = Theme.P;
            lines.Add(new Line(Theme.Glyph(Part.Glyph, GlyphSize, p.TextDim), Theme.T("", PcText.Window.Words, p.Text),
                Theme.T("", PcText.Window.Words, p.TextDim, ellipsis: false), new GaugeBar(BarHigh)));
            lines[^1].Glyph.HorizontalAlignment = HorizontalAlignment.Left;
            foreach (var piece in Pieces(lines[^1])) Children.Add(piece);
        }
        for (int i = 0; i < lines.Count; i++)
        {
            var (drive, line) = (drives[i], lines[i]);
            string letter = drive.Root.TrimEnd('\\');
            line.Name.Text = drive.Label.Length > 0 ? $"{drive.Label} ({letter})" : letter;
            line.Free.Text = PcWords.Free(drive);
            line.Used.Share = drive.Total > 0 ? 1 - (double)drive.Free / drive.Total : 0;
        }
        if (more) Regrow();
        else InvalidateMeasure();
    }

    private static UIElement[] Pieces(Line line) => [line.Glyph, line.Name, line.Free, line.Used];

    protected override (double Over, double Under) Free => (5, 0);

    protected override double Own(double width) => (Math.Max(1, lines.Count) - 1) * Next + BarTop + BarHigh;

    protected override void Lay(Size room)
    {
        checking.Measure(room);
        foreach (var line in lines)
        {
            line.Glyph.Measure(new Size(Indent, WordsHigh));
            line.Free.Measure(new Size(room.Width, WordsHigh));
            line.Name.Measure(new Size(NameWide(line, room.Width), WordsHigh));
            line.Used.Measure(new Size(room.Width, BarHigh));
        }
    }

    private static double NameWide(Line line, double width) => Math.Max(0, width - Indent - Gap - line.Free.DesiredSize.Width);

    protected override Size ArrangeOverride(Size finalSize)
    {
        double wide = finalSize.Width, next = lines.Count > 1 ? (finalSize.Height - BarTop - BarHigh) / (lines.Count - 1) : 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            double top = i * next, free = Math.Min(wide, line.Free.DesiredSize.Width);
            line.Glyph.Arrange(new Rect(0, top, Indent, WordsHigh));
            line.Name.Arrange(new Rect(Indent, top, NameWide(line, wide), WordsHigh));
            line.Free.Arrange(new Rect(wide - free, top, free, WordsHigh));
            line.Used.Arrange(new Rect(0, top + BarTop, wide, BarHigh));
        }
        checking.Arrange(new Rect(0, 0, wide, WordsHigh));
        return finalSize;
    }
}
