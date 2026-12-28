using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// What was measured, drawn over the picture: the lines the letters stand on, a box round each letter, the room between
/// two of them, and for what is to be put right where the letter will lie, an arrow there and by how much.
internal static class TypeQaMarks
{
    /// Distances on the screen: the room's bracket under the letters and its number under that, the arrow and its words
    /// over a letter (clear of the chosen one's tag), and the next words over those.
    private const double BracketUnder = 11, NumberUnder = 27, ArrowOver = 27, WordsOver = 45, WordsStep = 23, ArrowBeside = 9;

    private const double TargetLine = 1.75;

    /// `width`: the picture's; `chosen`: the letter that is framed.
    public static void Draw(StudioPen pen, double width, TypeQaPieces cut, IReadOnlyList<TypeQaGap> gaps, TypeQaPlan plan, int? chosen)
    {
        foreach (var line in cut.Lines)
            foreach (double at in line.Families.Values.Select(f => f.Intercept).OfType<double>().Distinct()) pen.Level(at, line.Slope, width, StudioInk.Mark);
        foreach (var p in cut.Pieces)
            if (p.Index != chosen) pen.Box(Box(p), StudioInk.Mark);
        var letters = cut.Pieces.ToDictionary(p => p.Index);
        foreach (var gap in gaps)
            if (letters.TryGetValue(gap.Left, out var left) && letters.TryGetValue(gap.Right, out var right)) Room(pen, gap, left, right);
        foreach (var p in cut.Pieces)
            if (plan.Target(p) is { } target) pen.Box(target, StudioInk.FixLine, TargetLine, dashed: true);
        foreach (var p in cut.Pieces) Amounts(pen, p, plan.Of(p.Index).Where(f => p.Index == chosen || plan.Ticked(f)));
    }

    public static Rect Box(TypeQaPiece p) => new(p.X0, p.Y0, p.Width, p.Height);

    private static void Room(StudioPen pen, TypeQaGap gap, TypeQaPiece left, TypeQaPiece right)
    {
        double under = Math.Max(left.Y1, right.Y1);
        if (right.X0 > left.X1) pen.Gap(left.X1, right.X0, under + pen.Own(BracketUnder), gap.Open ? StudioInk.FixLine : StudioInk.Mark);
        var at = pen.At((left.X1 + right.X0) / 2.0, under);
        pen.Pill(TypeQaFix.Whole(Math.Round(gap.Room)), new Point(at.X, at.Y + NumberUnder), gap.Open ? StudioInk.FixPlate : StudioInk.Mark, gap.Open ? StudioInk.OnFixPlate : StudioInk.OnMark);
    }

    private static void Amounts(StudioPen pen, TypeQaPiece p, IEnumerable<TypeQaFix> fixes)
    {
        var box = pen.At(Box(p));
        double over = WordsOver;
        foreach (var f in fixes)
        {
            double middle = box.X + box.Width / 2;
            double way = f.Kind == TypeQaFixKind.Size ? 0 : f.Amount / pen.Own(1);
            Brush ink = StudioInk.FixLine;
            switch (f.Kind)
            {
                case TypeQaFixKind.Space or TypeQaFixKind.Shift:
                    double y = box.Top - over + WordsOver - ArrowOver;
                    pen.Arrow(new Point(box.Left, y), new Point(box.Left + way, y), ink);
                    middle = box.Left + way / 2;
                    break;
                case TypeQaFixKind.Level:
                    double edge = way > 0 ? box.Bottom : box.Top;
                    pen.Arrow(new Point(box.Right + ArrowBeside, edge), new Point(box.Right + ArrowBeside, edge + way), ink);
                    break;
            }
            pen.Pill(f.Mark, new Point(middle, box.Top - over), StudioInk.FixPlate, StudioInk.OnFixPlate);
            over += WordsStep;
        }
    }
}
