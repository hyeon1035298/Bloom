using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Bloom.Lab;

/// A finished glyphs run cut into glyphs (`pieces`): the source image, its size, the page background type-qa measured
/// against, whether the segmentation was confirmed (Sure) or estimated, the text lines and the glyphs. File is
/// pieces.json; mask paths are absolute.
internal sealed record TypeQaPieces(
    string File,
    string Image,
    int Width,
    int Height,
    IReadOnlyList<int> Background,
    string Segmentation,
    bool Sure,
    IReadOnlyList<TypeQaLine> Lines,
    IReadOnlyList<TypeQaPiece> Pieces)
{
    public const string FileName = "pieces.json";

    public static TypeQaPieces Load(string file) => Parse(System.IO.File.ReadAllText(file), file);

    /// Parses pieces.json written at `file` (mask paths are relative to its folder). Throws InvalidDataException when it
    /// is not that shape.
    public static TypeQaPieces Parse(string json, string file)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var size = r.GetProperty("size");
            var lines = r.GetProperty("lines").EnumerateArray().Select(l => new TypeQaLine(
                l.GetProperty("line").GetInt32(),
                l.GetProperty("slope").GetDouble(),
                l.GetProperty("families").EnumerateObject().ToDictionary(f => f.Name, f => new TypeQaFamily(
                    f.Value.GetProperty("method").GetString() ?? "",
                    Number(f.Value, "intercept"),
                    f.Value.GetProperty("flat_edges").GetInt32()), StringComparer.Ordinal))).ToList();
            var pieces = r.GetProperty("pieces").EnumerateArray().Select(p => Piece(p, folder)).ToList();
            return new TypeQaPieces(Path.GetFullPath(file), r.GetProperty("image").GetString() ?? "", size[0].GetInt32(), size[1].GetInt32(),
                r.GetProperty("background").EnumerateArray().Select(v => v.GetInt32()).ToList(),
                r.TryGetProperty("segmentation", out var s) ? s.GetString() ?? "" : "", r.GetProperty("sure").GetBoolean(), lines, pieces);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            throw new InvalidDataException("type-qa pieces: " + e.Message, e);
        }
    }

    private static TypeQaPiece Piece(JsonElement p, string folder)
    {
        var box = p.GetProperty("bbox");
        var anchor = p.GetProperty("anchor");
        string mask = p.GetProperty("mask").GetString() ?? throw new InvalidDataException("mask is null");
        string full = Path.GetFullPath(Path.Combine(folder, mask));
        if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"mask «{mask}» is outside the pieces folder");
        return new TypeQaPiece(
            p.GetProperty("index").GetInt32(),
            p.TryGetProperty("char", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null,
            p.GetProperty("line").GetInt32(),
            p.TryGetProperty("space_before", out var sp) && sp.ValueKind == JsonValueKind.True,
            box[0].GetInt32(), box[1].GetInt32(), box[2].GetInt32(), box[3].GetInt32(),
            Number(p, "baseline"), Number(p, "xheight"), Number(p, "cap"),
            anchor[0].GetDouble(), anchor[1].GetDouble(),
            full);
    }

    private static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
