using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The mixer as a home block: the volume of everything, and past a rule that of each program that plays sound, on upright
/// lines. Where there are more than fit beside each other a high block has a second line of them; what has no place even so
/// is on the page the block's head opens.
internal sealed class PcMixView : PcView, IHomePart
{
    /// About how wide a column is, the most it gets where there are few, and what stays free beside its words.
    private const double Column = 74, ColumnMost = 120, Beside = 6;

    /// From this height on there are two lines, and the room between them.
    private const double TwoFrom = 7 * HomeGrid.Module, Between = HomeGrid.Gap;

    /// From the rule to the words that stand for the programs.
    private const double NoneFrom = 16;

    private const double NoneSize = TextSize.Aside;

    /// How far its plane goes past what it shows.
    public static readonly Thickness Past = new(HomeSpot.Side - HomeSpot.RowSide, 6, HomeSpot.Side - HomeSpot.RowSide, 6);

    private readonly List<PcLevel> columns = [];
    private readonly TextBlock none = Theme.T("", NoneSize, Theme.P.TextFaint, ellipsis: false);
    private IReadOnlyList<Knob> knobs = [];

    public PcMixView(PcState pc) : base(PcPart.Mixer, pc)
    {
        none.TextWrapping = TextWrapping.Wrap;
        none.LineHeight = HomeGrid.Module / 2;
        Children.Add(none);
        Read();
    }

    public static HomeSpec Size { get; } = HomeSpec.Between(3, 8, 5, 2 * (LevelPlaces.Column + Beside) + Past.Left + Past.Right);

    protected override void Read()
    {
        var faders = PcFader.Mixer(Pc);
        List<Knob> now = faders.ConvertAll(fader => fader.Knob);
        if (!now.SequenceEqual(knobs))
        {
            foreach (var column in columns) Children.Remove(column);
            columns.Clear();
            columns.AddRange(faders.ConvertAll(fader => new PcLevel(fader, Pc, room => LevelPlaces.InColumn(new Rect(room), keyed: false))));
            foreach (var column in columns) Children.Add(column);
            knobs = now;
            InvalidateMeasure();
            InvalidateVisual();
        }
        else
            for (int i = 0; i < columns.Count; i++) columns[i].Show(faders[i]);
        none.Text = Pc.Mixer is null ? PcWords.Checking : Tr("소리를 내는 앱이 없습니다", "No apps are playing sound");
        none.Visibility = columns.Count > 1 ? Visibility.Hidden : Visibility.Visible;
    }

    /// The volume of everything.
    public override bool Step(int steps) => PcFader.Step(PcFader.Of(PcPart.Volume, Pc), Pc, steps);

    // ── what it says ────────────────────────────────────────────────────────────────────────────
    public bool Pressed => false;

    public bool Lit => false;

    public string Said => Part.Name;

    public (Panel Place, UIElement Over)? Digit => columns[0].Digit;

    // ── its place ───────────────────────────────────────────────────────────────────────────────
    /// How its columns lie: how wide one is, how many a line has with the first, and how high a line of them is.
    private readonly record struct Shape(double Wide, int Across, int Lines, double High);

    private Shape In(Size size)
    {
        double wide = Math.Max(1, size.Width - Past.Left - Past.Right), high = Math.Max(0, size.Height - Past.Top - Past.Bottom);
        int most = Math.Max(2, (int)(wide / Column)), across = Math.Clamp(columns.Count, 2, most);
        int lines = columns.Count > across && high >= TwoFrom ? 2 : 1;
        return new Shape(Math.Min(wide / across, ColumnMost), across, lines, (high - (lines - 1) * Between) / lines);
    }

    /// The first one stays at the left of both lines. Null: it has no place.
    private static Rect? PlaceOf(int i, Shape shape)
    {
        var (line, at) = i == 0 ? (0, -1) : Math.DivRem(i - 1, shape.Across - 1);
        return line >= shape.Lines ? null
            : new Rect(Past.Left + (at + 1) * shape.Wide + Beside / 2, Past.Top + line * (shape.High + Between), shape.Wide - Beside, shape.High);
    }

    protected override double Own(double width) => Size.Least * HomeGrid.Module + Past.Top + Past.Bottom;

    protected override void Lay(Size room)
    {
        var shape = In(room);
        for (int i = 0; i < columns.Count; i++)
        {
            var at = PlaceOf(i, shape);
            columns[i].Visibility = at is null ? Visibility.Hidden : Visibility.Visible;
            columns[i].Measure(at?.Size ?? default);
        }
        OnLine.Fit(none, room.Width - Past.Left - Past.Right - shape.Wide - NoneFrom);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var shape = In(finalSize);
        for (int i = 0; i < columns.Count; i++) columns[i].Arrange(PlaceOf(i, shape) ?? default);
        none.Arrange(new Rect(new Point(Past.Left + shape.Wide + NoneFrom, Past.Top + (HomeGrid.Module - none.LineHeight) / 2), none.DesiredSize));
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Theme.P.Line, null, new Rect(Math.Round(Past.Left + In(RenderSize).Wide), Past.Top, 1, Math.Max(0, ActualHeight - Past.Top - Past.Bottom)));
    }
}
