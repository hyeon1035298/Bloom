using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// The upright lines and the quick keys of the first page, on a region each: beside each other, where each line has one of its
/// own in a style that has the rows so too (SystemLines.Apart), or the lines over the keys where they leave those too little
/// room.
internal sealed class SystemControls : Panel
{
    /// Beside the keys the first line stands under the middle of the rows' pictures: from there to the next one, and how far the
    /// region goes past the last one.
    private const double LineStep = 68, LineEnd = 30;

    /// Over the whole width so many of them stand from there on too: the last one so far from the side, for a monitor's name.
    private const int Spread = 3;
    private const double LastEnd = 44;

    /// How long the line is at the least, and what is free over and under the lines on their region.
    private const double LineLeast = 116, LinesOver = 11, LinesUnder = 9;

    /// How high what is pressed of a key is, with the room to the next one under it, and what is free over and under the keys
    /// on their region: beside the lines, where the first keys stand by the lines' numbers, and by themselves.
    private const double KeyHigh = 79, KeyStep = 92, KeysOver = 4, KeysUnder = 12, KeysEnds = 8;

    /// From the window's side to the room of the last key.
    private const double KeysSide = 12;

    /// The most keys beside each other: beside the lines, and by themselves.
    private const int AcrossMost = 2, AcrossAlone = 4;

    private readonly SystemContext context;
    private readonly List<PcPart> faders, keys;
    private readonly List<FaderColumn> columns = [];
    private readonly List<InvokeBorder> boxes = [];
    private readonly bool top;
    private Plan drawn; // the regions as they were last drawn

    /// `parts`: those that are upright lines or quick keys. `top`: they lie in the window's upper corners.
    public SystemControls(SystemContext context, IReadOnlyList<PcPart> parts, bool top)
    {
        (this.context, this.top) = (context, top);
        faders = [.. parts.Where(part => part.Shape == PcPartShape.Fader)];
        keys = [.. parts.Except(faders)];
        Margin = new Thickness(0, 0, 0, SystemLines.Gap);
        foreach (var key in keys)
        {
            var box = KeyOf(key);
            boxes.Add(box);
            Children.Add(box);
        }
        Read();
    }

    /// The lines as they stand now, one for each monitor; the keys follow the PC by themselves.
    public void Read()
    {
        var all = faders.ConvertAll(part => PcFader.Of(part, context.Pc));
        if (FaderColumn.Match(Children, columns, [.. all.SelectMany(some => some)], context.Pc, keyboard: true)) InvalidateMeasure();
        // two lines are told apart by their icons, more of them or two of one kind are not
        bool named = columns.Count > 2 || all.Exists(some => some.Count > 1);
        foreach (var column in columns) column.Named = named;
    }

    private InvokeBorder KeyOf(PcPart part)
    {
        var view = new PcKeyView(part, context.Pc);
        var box = new InvokeBorder(() => Press(part)) { Child = view, Role = () => Radii.Raised, Background = Brushes.Transparent };
        void Say()
        {
            box.IsEnabled = !view.Now.Off;
            AutomationProperties.SetName(box, view.Now.Help is { } help ? $"{part.Name}, {help}" : part.Name);
        }
        Say();
        view.Updated += Say;
        box.TakePointer();
        box.TakeKeyboard();
        return box;
    }

    /// The window goes first where the key turns the screen off, takes a picture of it or opens something in its place.
    private void Press(PcPart part)
    {
        if (part != PcPart.Microphone && part != PcPart.DarkMode) context.Close();
        PcKey.Press(part, context.Pc, context.Run);
    }

    // ── where all of it lies ────────────────────────────────────────────────────────────────────
    /// The two regions, how many upright lines there are, and how many keys are beside each other in how many lines.
    private readonly record struct Plan(Rect Lines, Rect Keys, int Count, int Across, int Rows, bool Beside);

    private Plan On(double width)
    {
        int lines = columns.Count, count = boxes.Count;
        double line = lines == 0 ? 0 : LinesOver + (columns[0].Named ? FaderColumn.Around : FaderColumn.Unnamed) + LineLeast + LinesUnder;
        if (count == 0) return new Plan(new Rect(0, 0, width, line), default, lines, 0, 0, false);
        static int Rows(int count, int across) => (count + across - 1) / across;
        double lined = SystemLines.Middle + (lines - 1) * LineStep + LineEnd, left = width - lined - SystemLines.Gap;
        if (lines > 0 && left >= AcrossMost * PcKeyView.Wide)
        {
            int across = Math.Min(AcrossMost, count), rows = Rows(count, across);
            double high = Math.Max(line, KeysOver + KeysUnder + rows * KeyStep);
            return new Plan(new Rect(0, 0, lined, high), new Rect(lined + SystemLines.Gap, 0, left, high), lines, across, rows, true);
        }
        int under = Rows(count, AcrossAlone);
        double from = lines == 0 ? 0 : line + SystemLines.Gap;
        return new Plan(lines == 0 ? default : new Rect(0, 0, width, line), new Rect(0, from, width, 2 * KeysEnds + under * KeyStep), lines, AcrossAlone, under, false);
    }

    /// The place of a line.
    private Rect LineAt(Plan plan, int at)
    {
        int count = columns.Count;
        double width = plan.Lines.Width, high = plan.Lines.Height - LinesOver - LinesUnder, first = SystemLines.Middle;
        if (plan.Beside) return new Rect(first - LineEnd + at * LineStep, LinesOver, 2 * LineEnd, high);
        if (count < Spread) return new Rect(at * width / count, LinesOver, width / count, high);
        double step = (width - first - LastEnd) / (count - 1), middle = first + at * step, half = Math.Min(step / 2, Math.Min(middle, width - middle));
        return new Rect(middle - half, LinesOver, 2 * half, high);
    }

    /// The place of a key, in the middle of the height it has. By themselves the first seat of a line begins, and the last one
    /// ends, where the rows do.
    private static Rect KeyAt(Plan plan, int at)
    {
        var (over, under) = plan.Beside ? (KeysOver, KeysUnder) : (KeysEnds, KeysEnds);
        double first = SystemLines.In + PcKeyView.Seat / 2, side = KeysSide - SystemLines.Edge;
        double wide = plan.Beside ? (plan.Keys.Width - 2 * side) / plan.Across : (plan.Keys.Width - 2 * first) / (plan.Across - 1), high = (plan.Keys.Height - over - under) / plan.Rows;
        double left = plan.Beside ? side : first - wide / 2;
        return new Rect(plan.Keys.X + left + at % plan.Across * wide, plan.Keys.Y + over + Math.Floor(at / plan.Across * high + (high - KeyHigh) / 2), wide, KeyHigh);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var plan = On(availableSize.Width);
        for (int i = 0; i < columns.Count; i++) columns[i].Measure(LineAt(plan, i).Size);
        for (int i = 0; i < boxes.Count; i++) boxes[i].Measure(KeyAt(plan, i).Size);
        return new Size(availableSize.Width, Math.Max(plan.Lines.Bottom, plan.Keys.Bottom));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var plan = On(finalSize.Width);
        for (int i = 0; i < columns.Count; i++) columns[i].Arrange(LineAt(plan, i));
        for (int i = 0; i < boxes.Count; i++) boxes[i].Arrange(KeyAt(plan, i));
        if (plan != drawn) InvalidateVisual();
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var plan = drawn = On(ActualWidth);
        void Region(Rect at, CornerRadius corners) => dc.DrawGeometry(Theme.P.Card, null, SmoothBorder.Shape(at, corners));
        if (plan.Beside && SystemLines.Apart is not null)
        {
            for (int i = 0; i < plan.Count; i++) Region(LineAt(plan, i) with { Y = plan.Lines.Y, Height = plan.Lines.Height }, Radii.Tile);
        }
        else if (plan.Count > 0) Region(plan.Lines, Radii.Plate(top, top && !plan.Beside, false, false));
        if (boxes.Count > 0) Region(plan.Keys, Radii.Plate(top && plan.Count == 0, top && (plan.Beside || plan.Count == 0), false, false));
    }
}
