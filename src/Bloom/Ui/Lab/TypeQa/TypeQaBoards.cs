using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Type QA's artboards. A glyph picture and each correction of it stand side by side, the one shown with its letters
/// marked; two versions stand beside each other with the report's own pictures after them; a font file has the report's
/// pictures only.
internal sealed class TypeQaBoards(StudioCanvas canvas)
{
    private const double Wide = 1000, Beside = 60;

    private const string InputId = "in", EvidenceId = "ev", MissingId = "missing";

    private readonly Dictionary<string, StudioPicture> pictures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> rounds = new(StringComparer.Ordinal), findings = new(StringComparer.Ordinal);
    private StudioBoard? shown;

    /// The measured round an artboard stands for (its index in the ones shown), or null.
    public int? RoundOf(StudioBoard board) => rounds.TryGetValue(board.Id, out int i) ? i : null;

    /// The finding an artboard's picture belongs to (its index in the report), or null.
    public int? FindingOf(StudioBoard board) => findings.TryGetValue(board.Id, out int i) ? i : null;

    /// The pictures put in, before anything is measured; `missing` is the place for the one still to come.
    public void ShowInputs(IReadOnlyList<string> files, string mode, FrameworkElement? missing = null)
    {
        rounds.Clear();
        findings.Clear();
        shown = null;
        var next = files.Where(PictureFiles.IsPictureName).Select((f, i) => Picture(InputId + i, NameOf(i, mode), f)).OfType<StudioBoard>().ToList();
        if (missing is not null && next.Count > 0) next.Add(new StudioBoard { Id = MissingId, Width = Wide, Height = next[0].Place.Height, Content = missing });
        Lay(next, next.FirstOrDefault());
    }

    /// The rounds measured, `index` the one shown and `best` the result.
    public void ShowRounds(IReadOnlyList<TypeQaRound> all, int index, int best, IReadOnlyList<string> files, string mode)
    {
        rounds.Clear();
        findings.Clear();
        var next = new List<StudioBoard>();
        StudioBoard? chosen = null;
        if (mode == TypeQaMode.Glyphs)
            for (int i = 0; i < all.Count; i++)
            {
                if (Picture(TypeQaRounds.Name(all[i].Number), TypeQaRounds.Label(all[i].Number), all[i].Picture) is not { } board) continue;
                if (all.Count > 1) board.Note = $"{board.Note}, {TypeQaVerdict.Name(TypeQaVerdict.Fix)} {all[i].Parsed.Fixes}" + (i == best ? ", " + Tr("결과", "Result") : "");
                rounds[board.Id] = i;
                next.Add(board);
                if (i == index) chosen = board;
            }
        else
        {
            next.AddRange(files.Where(PictureFiles.IsPictureName).Select((f, i) => Picture(InputId + i, NameOf(i, mode), f)).OfType<StudioBoard>());
            var report = all[index].Parsed;
            for (int i = 0; i < report.Findings.Count; i++)
                for (int e = 0; e < report.Findings[i].Evidence.Count; e++)
                {
                    var ev = report.Findings[i].Evidence[e];
                    if (Picture($"{EvidenceId}{i}.{e}", ev.Caption.Length > 0 ? ev.Caption : TypeQaCheckName.Short(report.Findings[i]), ev.Path) is not { } board) continue;
                    findings[board.Id] = i;
                    next.Add(board);
                }
        }
        Lay(next, chosen ?? next.FirstOrDefault());
        shown = chosen;
    }

    private static string NameOf(int index, string mode) => mode == TypeQaMode.Compare
        ? index == 0 ? Tr("앞 버전", "Earlier version") : Tr("뒤 버전", "Later version")
        : Tr("원본", "Original");

    private StudioBoard? Picture(string id, string name, string file)
    {
        if (!pictures.TryGetValue(file, out var p)) pictures[file] = p = new StudioPicture(file);
        return p.Readable ? new StudioBoard { Id = id, Name = name, Note = p.SizeText, Width = p.Width, Height = p.Height, Scale = Wide / p.Width, Picture = p } : null;
    }

    private void Lay(List<StudioBoard> next, StudioBoard? chosen)
    {
        double x = 0;
        foreach (var b in next)
        {
            b.X = x;
            x += Wide + Beside;
        }
        canvas.Show(next, chosen);
        foreach (string gone in pictures.Where(p => next.TrueForAll(b => !ReferenceEquals(b.Picture, p.Value))).Select(p => p.Key).ToList()) pictures.Remove(gone);
    }

    /// The letters of the round shown, with a place on them to press, and what was measured drawn over them.
    public void Mark(TypeQaPieces? cut, IReadOnlyList<TypeQaGap> gaps, TypeQaPlan? plan, Func<int?> chosen)
    {
        if (shown is not { } board) return;
        board.Spots.Clear();
        board.Marks = null;
        if (cut is not null && plan is not null)
        {
            board.Spots.AddRange(cut.Pieces.Select(p => new StudioSpot(p.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), TypeQaMarks.Box(p))));
            board.Marks = pen => TypeQaMarks.Draw(pen, board.Width, cut, gaps, plan, chosen());
        }
        canvas.Redraw();
    }

    /// The frame round a letter of the round shown (null: none); `movable`: it can be moved and sized by hand.
    public void Frame(TypeQaPiece? letter, bool movable) =>
        canvas.Select(letter is not null && shown is not null ? new StudioSelection(shown, TypeQaMarks.Box(letter), TypeQaRows.Name(letter), movable) : null);

    /// The report's pictures of a finding are the ones looked at: the first is framed, and brought into view.
    public void Frame(int finding)
    {
        if (canvas.Boards.FirstOrDefault(b => FindingOf(b) == finding) is not { } board) return;
        canvas.Select(new StudioSelection(board, new Rect(0, 0, board.Width, board.Height)));
        canvas.Reveal();
    }
}
