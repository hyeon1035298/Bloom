using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Extract Taste's artboards: the pieces of the taste, each its own at its own size, laid as one sheet; before there are
/// any, the pictures the run works from. A chosen piece is framed, a chosen colour is framed wherever a piece has it.
internal sealed class TasteBoards(StudioCanvas canvas)
{
    /// The sheet's width on the canvas, the room beside and above its artboards, and the proportion of the room it is
    /// shown in.
    private const double Wide = 1000, Beside = 26, Above = 66, Room = 1.05;

    private const double UseLine = 2.5;
    private const string SourceId = "source", WholeId = "whole";

    private readonly Dictionary<string, StudioPicture> pictures = new(StringComparer.OrdinalIgnoreCase);

    /// The pieces; with none of them drawn, `whole` (the canvas's one picture) in their place.
    public void Show(IReadOnlyList<TastePiece> pieces, string? whole, string name)
    {
        var next = pieces.Select(p => Board(p.Id, ShortName(p.Name), p.Shot, TasteChecker.ItemScale)).OfType<StudioBoard>().ToList();
        if (next.Count == 0 && whole is not null && Board(WholeId, name, whole, 1) is { } one) next.Add(one);
        Lay(next);
    }

    public void ShowSources(IReadOnlyList<(string Name, string File)> shots) =>
        Lay(shots.Select((s, i) => Board(SourceId + i, s.Name, s.File, 1)).OfType<StudioBoard>().ToList());

    /// "Palette" of "Palette · ground, ink and one accent".
    public static string ShortName(string name) => name.Split('·', 2)[0].Trim() is { Length: > 0 } kind ? kind : name;

    /// `scale`: how many pixels of the picture one of the piece's own is.
    private StudioBoard? Board(string id, string name, string file, double scale)
    {
        if (!pictures.TryGetValue(file, out var p)) pictures[file] = p = new StudioPicture(file);
        if (!p.Readable) return null;
        double width = p.Width / scale, height = p.Height / scale;
        return new StudioBoard { Id = id, Name = name, Note = $"{width:0} × {height:0}", Width = width, Height = height, Picture = p };
    }

    private void Lay(List<StudioBoard> next)
    {
        var places = StudioRows.Lay(next.Select(b => b.Width / b.Height).ToList(), Wide, Beside, Above, Room);
        for (int i = 0; i < next.Count; i++) (next[i].X, next[i].Y, next[i].Scale) = (places[i].X, places[i].Y, places[i].Width / next[i].Width);
        canvas.Show(next, next.FirstOrDefault());
        foreach (string gone in pictures.Where(p => next.TrueForAll(b => !ReferenceEquals(b.Picture, p.Value))).Select(p => p.Key).ToList()) pictures.Remove(gone);
    }

    /// The frame round a piece; null: none.
    public void Frame(string? piece)
    {
        var board = piece is null ? null : canvas.Boards.FirstOrDefault(b => b.Id == piece);
        canvas.Select(board is null ? null : new StudioSelection(board, new Rect(0, 0, board.Width, board.Height)));
    }

    /// The places (0–1 of a piece's sides) by piece where the chosen colour lies; null: none is chosen.
    public void Mark(IReadOnlyDictionary<string, IReadOnlyList<Rect>>? uses)
    {
        foreach (var b in canvas.Boards)
        {
            var places = uses?.GetValueOrDefault(b.Id);
            b.Marks = places is not { Count: > 0 } ? null : pen =>
            {
                foreach (var r in places) pen.Dc.DrawRectangle(null, StudioPen.Line(StudioInk.Mark, UseLine, false), pen.At(new Rect(r.X * b.Width, r.Y * b.Height, r.Width * b.Width, r.Height * b.Height)));
            };
        }
        canvas.Redraw();
    }
}
