using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Bloom.Lab;

namespace Bloom.Ui;

/// Reads a report's table rows against the letters the engine cut: which letter a row is about, the room between two of
/// them, and what the report says to put right. A row names its letter by the character and the line; where a line has
/// the same character twice, the one the row's measure fits is meant. Nothing is measured or judged here.
internal static class TypeQaRows
{
    // the report's columns and words, as the engine writes them
    private const string LineColumn = "줄", LetterColumn = "글자", PairColumn = "쌍", RoomColumn = "빈 폭(px)", SpaceFixColumn = "고칠 값(px)";
    private const string EndColumn = "끝", FamilyColumn = "묶음", ShapeColumn = "꼴", OffsetColumn = "편차(px, +아래)";
    private const string MeasureColumn = "잰 값(px)", MedianColumn = "중앙값 대비";
    private const string Flat = "평평", Top = "위", Height = "높이", WordPair = "(낱말 사이)";
    private const string Spacing = "I7", Lines = "I2", Baseline = "I8", Sizes = "I3";

    /// A letter as the report names it: its character, or its number when it has none.
    public static string Name(TypeQaPiece p) => p.Char ?? $"#{p.Index}";

    /// The room between each two letters of a line.
    public static List<TypeQaGap> Gaps(TypeQaReport report, IReadOnlyList<TypeQaPiece> pieces)
    {
        var gaps = new List<TypeQaGap>();
        foreach (var f in report.Findings.Where(f => f.Check == Spacing))
            foreach (var (row, left, right) in Pairs(f, pieces))
                if (Number(Cell(row, RoomColumn)) is { } room) gaps.Add(new TypeQaGap(left.Index, right.Index, room, Cell(row, TypeQaFinding.VerdictColumn)));
        return gaps;
    }

    /// What the report gives an amount to put right by: spacing (고칠 값), a flat end off its line (편차), a letter too
    /// large or small beside its like (중앙값 대비). At most one of each kind for a letter, the larger; in reading order.
    public static List<TypeQaFix> Fixes(TypeQaReport report, IReadOnlyList<TypeQaPiece> pieces, IReadOnlyList<TypeQaLine> lines)
    {
        var found = new List<TypeQaFix>();
        foreach (var f in report.Findings.Where(f => f.Verdict is TypeQaVerdict.Fix or TypeQaVerdict.Review))
            found.AddRange(f.Check switch
            {
                Spacing => Pairs(f, pieces).Where(p => Open(p.Row)).Select(p => Make(TypeQaFixKind.Space, p.Right, Number(Cell(p.Row, SpaceFixColumn)), p.Row)).OfType<TypeQaFix>(),
                Lines or Baseline => f.Open().Select(row => Level(row, pieces, lines)).OfType<TypeQaFix>(),
                Sizes => f.Open().Select(row => Size(row, pieces)).OfType<TypeQaFix>(),
                _ => [],
            });
        return found.GroupBy(x => (x.Index, x.Kind)).Select(g => g.OrderBy(x => x.Verdict == TypeQaVerdict.Fix ? 0 : 1).ThenByDescending(Weight).First())
            .OrderBy(x => x.Index).ThenBy(x => x.Kind).ToList();
    }

    private static double Weight(TypeQaFix f) => Math.Abs(f.Kind == TypeQaFixKind.Size ? f.Amount - 1 : f.Amount);

    private static bool Open(IReadOnlyList<KeyValuePair<string, string>> row) => Cell(row, TypeQaFinding.VerdictColumn) is not (TypeQaVerdict.Pass or TypeQaVerdict.Measured);

    private static TypeQaFix? Make(TypeQaFixKind kind, TypeQaPiece piece, double? amount, IReadOnlyList<KeyValuePair<string, string>> row)
    {
        const double Least = 0.05; // under it the shown value is 0
        if (amount is not { } a || Math.Abs(kind == TypeQaFixKind.Size ? (a - 1) * piece.Height : a) < Least) return null;
        return new TypeQaFix(kind, piece.Index, Name(piece), a, Cell(row, TypeQaFinding.VerdictColumn));
    }

    /// The pairs of the spacing table with their two letters; the same pair twice on a line is taken in order.
    private static IEnumerable<(IReadOnlyList<KeyValuePair<string, string>> Row, TypeQaPiece Left, TypeQaPiece Right)> Pairs(TypeQaFinding f, IReadOnlyList<TypeQaPiece> pieces)
    {
        var used = new HashSet<int>();
        foreach (var row in f.Items)
        {
            if (LineOf(row) is not { } line) continue;
            string pair = Cell(row, PairColumn);
            var on = pieces.Where(p => p.Line == line).OrderBy(p => p.Index).ToList();
            for (int i = 1; i < on.Count; i++)
            {
                string a = Name(on[i - 1]), b = Name(on[i]);
                if (pair != a + b && pair != $"{a} {b}{WordPair}" || !used.Add(on[i].Index)) continue;
                yield return (row, on[i - 1], on[i]);
                break;
            }
        }
    }

    private static TypeQaFix? Level(IReadOnlyList<KeyValuePair<string, string>> row, IReadOnlyList<TypeQaPiece> pieces, IReadOnlyList<TypeQaLine> lines)
    {
        // a round or pointed end belongs a little over its line: its offset is no amount to move by
        string shape = Cell(row, ShapeColumn);
        if (shape.Length > 0 && shape != Flat) return null;
        if (LineOf(row) is not { } line || Number(Cell(row, OffsetColumn)) is not { } off) return null;
        string end = Cell(row, EndColumn), family = Cell(row, FamilyColumn);
        bool top = end.Contains(Top, StringComparison.Ordinal);
        if (family.Length == 0) family = end.Split('(')[0];
        var own = lines.FirstOrDefault(l => l.Line == line);
        double Miss(TypeQaPiece p) => own?.Y(family, (p.X0 + p.X1) / 2.0) is { } y ? Math.Abs((top ? p.Y0 : p.Y1) - (y + off)) : 0;
        return pieces.Where(p => p.Line == line && Name(p) == Cell(row, LetterColumn)).OrderBy(Miss).FirstOrDefault() is { } piece ? Make(TypeQaFixKind.Level, piece, -off, row) : null;
    }

    private static TypeQaFix? Size(IReadOnlyList<KeyValuePair<string, string>> row, IReadOnlyList<TypeQaPiece> pieces)
    {
        string measure = Cell(row, MeasureColumn);
        if (!measure.StartsWith(Height, StringComparison.Ordinal) || Number(measure[Height.Length..]) is not { } tall || Number(Cell(row, MedianColumn)) is not { } off) return null;
        double share = 1 + off / 100;
        if (share <= 0) return null;
        return pieces.Where(p => Name(p) == Cell(row, LetterColumn)).OrderBy(p => Math.Abs(p.Height - tall)).FirstOrDefault() is { } piece ? Make(TypeQaFixKind.Size, piece, 1 / share, row) : null;
    }

    private static int? LineOf(IReadOnlyList<KeyValuePair<string, string>> row) => int.TryParse(Cell(row, LineColumn), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : null;

    private static string Cell(IReadOnlyList<KeyValuePair<string, string>> row, string column)
    {
        foreach (var (key, value) in row)
            if (key == column) return value;
        return "";
    }

    /// A number as the report writes it ("+2.5", "-70.7", "+1.3%", " 190"); null for "—" and words.
    private static double? Number(string text) =>
        double.TryParse(text.Trim().TrimEnd('%').Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
}
