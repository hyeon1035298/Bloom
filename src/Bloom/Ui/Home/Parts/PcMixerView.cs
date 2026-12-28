using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// The mixer: the volume of everything, and past a thin rule that of each program that plays sound, in as many lines as it
/// takes. The first column stays with the volume of everything on every line.
internal sealed class PcMixerView : PcPartView
{
    /// How wide a line's column is.
    public const double Column = 52;

    /// The least and the most between two of them, and from what width they are the wider ones.
    private const double GapLeast = 4, Gap = 16, ColumnWide = 74, GapWide = 25, WideFrom = 600;

    /// How long the upright lines are, and the room between two lines of them.
    private const double Line = 104, Between = 14;

    private readonly List<FaderColumn> columns = [];
    private readonly TextBlock none;
    private double rule; // where it stands

    public PcMixerView(PcState pc) : base(PcPart.Mixer, pc)
    {
        none = Theme.T("", PcText.Window.Words, Theme.P.TextFaint);
        none.HorizontalAlignment = HorizontalAlignment.Center;
        none.TextWrapping = TextWrapping.Wrap;
        none.TextAlignment = TextAlignment.Center;
        Children.Add(none);
        Read();
    }

    /// How the columns lie on a width: how many to a line with the first one, and from one's left to the next's.
    private readonly record struct Shape(double Wide, int Across, double Step, int Lines);

    private Shape On(double width)
    {
        var (wide, gap) = width >= WideFrom ? (ColumnWide, GapWide) : (Column, Gap);
        int across = Math.Max(3, (int)(width / (wide + GapLeast))), programs = columns.Count - 1;
        int filled = Math.Clamp(programs + 1, 2, across);
        double between = Math.Clamp((width - wide * filled) / (filled - 1), 0, gap);
        return new Shape(wide, across, wide + between, Math.Max(1, (programs + across - 2) / (across - 1)));
    }

    protected override void Read()
    {
        none.Text = Pc.Mixer is null ? PcWords.Checking : Tr("소리를 내는 앱이 없습니다", "No apps are playing sound");
        bool other = FaderColumn.Match(Children, columns, PcFader.Mixer(Pc), Pc, keyboard: true);
        none.Visibility = columns.Count > 1 ? Visibility.Hidden : Visibility.Visible;
        if (other) Regrow();
    }

    protected override (double Over, double Under) Free => (FaderColumn.FreeOver, FaderColumn.FreeUnder);

    protected override double Own(double width)
    {
        int lines = On(width).Lines;
        return lines * (FaderColumn.Around + Line) + (lines - 1) * Between;
    }

    private static double Each(Shape shape, double height) => Math.Max(0, (height - (shape.Lines - 1) * Between) / shape.Lines);

    protected override void Lay(Size room)
    {
        var shape = On(room.Width);
        foreach (var column in columns) column.Measure(new Size(shape.Wide, Each(shape, room.Height)));
        none.Measure(new Size(Math.Max(0, room.Width - shape.Step), room.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shape = On(finalSize.Width);
        double high = Each(shape, finalSize.Height);
        // A single bank shares the spare room on both sides. Wrapped banks stay on the master column.
        double start = shape.Lines == 1 && columns.Count > 1
            ? Math.Max(0, Math.Round((finalSize.Width - shape.Wide - (columns.Count - 1) * shape.Step) / 2)) : 0;
        for (int i = 0; i < columns.Count; i++)
        {
            var (line, at) = i == 0 ? (0, -1) : Math.DivRem(i - 1, shape.Across - 1);
            columns[i].Arrange(new Rect(start + (at + 1) * shape.Step, line * (high + Between), shape.Wide, high));
        }
        none.Arrange(new Rect(shape.Step, 0, Math.Max(0, finalSize.Width - shape.Step), finalSize.Height));
        rule = start + Math.Round((shape.Wide + shape.Step - 1) / 2);
        InvalidateVisual();
        return finalSize;
    }

    /// The rule is as long as the lines it stands between.
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Theme.P.Line, null, new Rect(rule, FaderColumn.Over, 1, Math.Max(0, ActualHeight - FaderColumn.Around)));
    }
}
