using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// What is to be put right on one measured picture before it is measured again: what the report found, each ticked or
/// not (수정 is, 확인 필요 waits for the user), and the amounts entered by hand, which stand in for the report's. From
/// the ticked ones come the engine's moves and where each letter will lie.
internal sealed class TypeQaPlan
{
    /// The sizes a letter can be given by hand.
    public const double LeastSize = 0.5, MostSize = 2;

    private readonly IReadOnlyList<TypeQaPiece> pieces;
    private readonly IReadOnlyList<TypeQaFix> found;
    private readonly List<TypeQaFix> fixes;
    private readonly HashSet<(int, TypeQaFixKind)> ticked;

    public TypeQaPlan(IReadOnlyList<TypeQaPiece> pieces, IReadOnlyList<TypeQaFix> found)
    {
        this.pieces = pieces;
        this.found = found;
        fixes = found.ToList();
        ticked = found.Where(f => f.Verdict == TypeQaVerdict.Fix).Select(Key).ToHashSet();
    }

    /// In reading order.
    public IReadOnlyList<TypeQaFix> Fixes => fixes;

    public int Count => fixes.Count(Ticked);

    public bool Ticked(TypeQaFix f) => ticked.Contains(Key(f));

    public void Tick(TypeQaFix f, bool on)
    {
        if (on) ticked.Add(Key(f));
        else ticked.Remove(Key(f));
    }

    public IEnumerable<TypeQaFix> Of(int index) => fixes.Where(f => f.Index == index);

    /// The amount a letter is to be put right by, whether it is ticked yet or not; null for none.
    public double? Amount(int index, TypeQaFixKind kind) => fixes.FirstOrDefault(f => f.Index == index && f.Kind == kind)?.Amount;

    /// An amount entered by hand: ticked at once. One that changes nothing takes the entry back, and what the report
    /// said comes back unticked.
    public void Put(TypeQaPiece piece, TypeQaFixKind kind, double amount)
    {
        var key = (piece.Index, kind);
        fixes.RemoveAll(f => Key(f) == key);
        ticked.Remove(key);
        bool nothing = Math.Abs(kind == TypeQaFixKind.Size ? amount - 1 : amount) < 0.0005;
        if (nothing)
        {
            fixes.AddRange(found.Where(f => Key(f) == key));
        }
        else
        {
            fixes.Add(new TypeQaFix(kind, piece.Index, TypeQaRows.Name(piece), amount, ""));
            ticked.Add(key);
        }
        fixes.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Kind.CompareTo(b.Kind));
    }

    /// The frame of a letter was moved or sized by hand to `frame` (pixels of the picture).
    public void PutFrame(TypeQaPiece p, Rect frame)
    {
        double wide = frame.Width / Math.Max(1, p.Width), tall = frame.Height / Math.Max(1, p.Height);
        double size = Math.Clamp(Math.Abs(wide - 1) > Math.Abs(tall - 1) ? wide : tall, LeastSize, MostSize);
        if (Math.Abs(size - 1) * p.Height < 1) size = 1;
        // scaled about its anchor the letter lands beside the frame: the rest of the way is a move
        double dx = frame.X + frame.Width / 2 - (p.AnchorX + ((p.X0 + p.X1) / 2.0 - p.AnchorX) * size);
        double dy = frame.Bottom - (p.AnchorY + (p.Y1 - p.AnchorY) * size);
        Put(p, TypeQaFixKind.Size, Math.Round(size, 3));
        Put(p, TypeQaFixKind.Shift, Math.Round(Math.Round(dx) - Before(p), 1)); // a whole pixel where it lands
        Put(p, TypeQaFixKind.Level, Math.Round(dy));
    }

    /// The letter's left edge is to lie at `x`: as large as it is to be, with the spacing before it counted in.
    public void PutLeft(TypeQaPiece p, double x) => Put(p, TypeQaFixKind.Shift, Math.Round(x - Sized(p, SizeOf(p)).X - Before(p), 1));

    /// The letter's top edge is to lie at `y`, as large as it is to be.
    public void PutTop(TypeQaPiece p, double y) => Put(p, TypeQaFixKind.Level, Math.Round(y - Sized(p, SizeOf(p)).Y, 1));

    /// How far the ticked spacing before a letter on its line, and its own, moves it across.
    public double Before(TypeQaPiece p) => fixes.Where(f => f.Kind == TypeQaFixKind.Space && f.Index <= p.Index && Ticked(f) && LineOf(f.Index) == p.Line).Sum(f => f.Amount);

    private int LineOf(int index) => pieces.FirstOrDefault(p => p.Index == index)?.Line ?? 0;

    /// The ticked ones as the engine's moves, one for each letter that moves.
    public List<TypeQaMove> Moves() => pieces.Select(MoveOf).OfType<TypeQaMove>().ToList();

    private TypeQaMove? MoveOf(TypeQaPiece p)
    {
        double dx = Math.Round(Before(p) + Ticks(p, TypeQaFixKind.Shift, 0), 1), dy = Math.Round(Ticks(p, TypeQaFixKind.Level, 0), 1), size = SizeOf(p);
        return dx == 0 && dy == 0 && size == 1 ? null : new TypeQaMove(p.Index, dx, dy, size);
    }

    /// The ticked amount of a kind for a letter, else `none`.
    private double Ticks(TypeQaPiece p, TypeQaFixKind kind, double none) => fixes.FirstOrDefault(f => f.Index == p.Index && f.Kind == kind && Ticked(f))?.Amount ?? none;

    private double SizeOf(TypeQaPiece p) => Math.Round(Ticks(p, TypeQaFixKind.Size, 1), 3);

    /// Where a letter will lie; null when it stays.
    public Rect? Target(TypeQaPiece p) => MoveOf(p) is { } m ? Rect.Offset(Sized(p, m.Scale), m.Dx, m.Dy) : null;

    /// A letter sized about its anchor, before it is moved.
    private static Rect Sized(TypeQaPiece p, double size) =>
        new(p.AnchorX + (p.X0 - p.AnchorX) * size, p.AnchorY + (p.Y0 - p.AnchorY) * size, p.Width * size, p.Height * size);

    private static (int, TypeQaFixKind) Key(TypeQaFix f) => (f.Index, f.Kind);
}
