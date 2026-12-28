using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Image to Prompt's artboards: the reference, with a place on it for every layer the AI placed; beside it the pictures
/// drawn from the prompts, the newest first, and under that one the place for the next.
internal sealed class PromptBoards(StudioCanvas canvas, PromptDrawBoard draw)
{
    public const string ReferenceId = "reference", DrawId = "draw";

    /// Widths on the canvas, and the room between artboards: beside each other, and above one for its name.
    private const double ReferenceWide = 1000, PictureWide = 640, DrawTall = 376, Beside = 80, Above = 110;

    /// The proportions of a reference that can't be read any more.
    private const int LostWidth = 3, LostHeight = 4;

    private readonly Dictionary<string, StudioPicture> pictures = new(StringComparer.OrdinalIgnoreCase);
    private StudioBoard? reference;

    /// Lays the artboards out: `reference` is the file, `drawn` the pictures in the order they were made; `draws`: the
    /// next picture's place is there.
    public void Show(string file, ImagePromptDoc? doc, IReadOnlyList<(LabResult Result, string File)> drawn, bool draws)
    {
        var next = new List<StudioBoard>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        StudioPicture Read(string path)
        {
            used.Add(path);
            if (!pictures.TryGetValue(path, out var p)) pictures[path] = p = new StudioPicture(path);
            return p;
        }

        var source = Read(file);
        int width = source.Readable ? source.Width : LostWidth, height = source.Readable ? source.Height : LostHeight;
        reference = new StudioBoard
        {
            Id = ReferenceId,
            Name = Tr("레퍼런스", "Reference"),
            Note = source.Readable ? source.SizeText : Tr("이미지를 찾지 못했습니다", "Picture not found"),
            Width = width,
            Height = height,
            Scale = ReferenceWide / width,
            Picture = source.Readable ? source : null,
        };
        if (doc is not null) Spots(reference, doc);
        next.Add(reference);

        double x = ReferenceWide + Beside, under = 0;
        foreach (var (result, path) in drawn.Reverse())
        {
            var p = Read(path);
            if (!p.Readable) continue;
            var board = new StudioBoard { Id = result.Name, Name = Tr($"이미지 {result.Round}", $"Picture {result.Round}"), Note = result.Note ?? "", Width = p.Width, Height = p.Height, Scale = PictureWide / p.Width, X = x, Picture = p };
            next.Add(board);
            if (under == 0) under = board.Place.Bottom + Above;
            x += PictureWide + Beside;
        }
        if (draws)
        {
            double y = under == 0 ? 0 : Math.Max(under, reference.Place.Bottom - DrawTall);
            next.Add(new StudioBoard { Id = DrawId, Width = PictureWide, Height = DrawTall, X = ReferenceWide + Beside, Y = y, Content = draw });
        }
        canvas.Show(next, reference);
        foreach (string gone in pictures.Keys.Where(k => !used.Contains(k)).ToList()) pictures.Remove(gone);
    }

    /// A press on the reference chooses the smallest layer under it; of layers as large as each other the backmost.
    private static void Spots(StudioBoard board, ImagePromptDoc doc)
    {
        board.Spots.Clear();
        board.Spots.AddRange(doc.Layers.Where(l => l.Box is not null).Reverse().OrderByDescending(l => l.Box!.W * l.Box.H).Select(l => new StudioSpot(l.Id, Area(board, l.Box!))));
    }

    private static Rect Area(StudioBoard board, LayerBox b)
    {
        double w = board.Width / LayerBox.Full, h = board.Height / LayerBox.Full;
        return new Rect(b.X * w, b.Y * h, b.W * w, b.H * h);
    }

    /// The place of a frame drawn on the reference as a layer has it; null when nothing is left of it.
    public static LayerBox? BoxOf(StudioSelection s) =>
        LayerBox.On(s.Area.X / s.Board.Width * LayerBox.Full, s.Area.Y / s.Board.Height * LayerBox.Full, s.Area.Width / s.Board.Width * LayerBox.Full, s.Area.Height / s.Board.Height * LayerBox.Full);

    /// The layer's frame on the reference; without a place, or null for no layer, none.
    public void Frame(ImagePromptDoc doc, PromptLayer? layer)
    {
        if (reference is null) return;
        Spots(reference, doc);
        canvas.Select(layer?.Box is { } b ? new StudioSelection(reference, Area(reference, b), layer.Id, Movable: true) : null);
    }

    /// A frame round a drawn picture.
    public void Frame(LabResult picture)
    {
        if (canvas.Boards.FirstOrDefault(b => b.Id == picture.Name) is { } board) canvas.Select(new StudioSelection(board, new Rect(0, 0, board.Width, board.Height)));
    }

    /// "1000 × 1333" of a drawn picture.
    public string SizeOf(string file) => pictures.TryGetValue(file, out var p) ? p.SizeText : "";
}
