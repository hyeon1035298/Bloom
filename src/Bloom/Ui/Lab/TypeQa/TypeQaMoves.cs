using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Bloom.Lab;

namespace Bloom.Ui;

/// The moves an AI answer proposes for a correction round, read strictly: the first JSON array in the answer (a bare
/// array, one inside a code fence, or {"moves": [...]}), objects whose index names a piece, finite numbers only. Each
/// move is cut to small bounds so one answer cannot throw a glyph across the picture; moves that change nothing go.
internal static class TypeQaMoves
{
    /// The largest shift, as a share of the glyph's own height, and in pixels whatever the glyph.
    public const double MaxShiftShare = 0.25, MaxShiftPx = 80;

    public const double MinScale = 0.85, MaxScale = 1.15;

    /// Below these a move is no move (the engine draws to whole pixels).
    private const double ShiftEpsilon = 0.05, ScaleEpsilon = 0.0005;

    /// The valid moves in `answer` for `pieces`, in the answer's order; the first move of an index wins. Empty when the
    /// answer holds no readable array.
    public static List<TypeQaMove> Parse(string? answer, IReadOnlyList<TypeQaPiece> pieces)
    {
        var moves = new List<TypeQaMove>();
        if (Array(answer) is not { } json) return moves;
        var byIndex = pieces.ToDictionary(p => p.Index);
        var seen = new HashSet<int>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var list = doc.RootElement;
            if (list.ValueKind == JsonValueKind.Object && list.TryGetProperty("moves", out var inner)) list = inner;
            if (list.ValueKind != JsonValueKind.Array) return moves;
            foreach (var m in list.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object || Number(m, "index") is not { } i || i != Math.Floor(i)) continue;
                int index = (int)i;
                if (!byIndex.TryGetValue(index, out var piece) || !seen.Add(index)) continue;
                double dx = Number(m, "dx") ?? 0, dy = Number(m, "dy") ?? 0, scale = Number(m, "scale") ?? 1;
                if (!double.IsFinite(dx) || !double.IsFinite(dy) || !double.IsFinite(scale) || scale <= 0) continue;
                var move = Clamp(new TypeQaMove(index, dx, dy, scale), piece);
                if (Math.Abs(move.Dx) >= ShiftEpsilon || Math.Abs(move.Dy) >= ShiftEpsilon || Math.Abs(move.Scale - 1) >= ScaleEpsilon) moves.Add(move);
            }
        }
        catch (JsonException)
        {
            moves.Clear();
        }
        return moves;
    }

    /// `move` within the bounds for `piece`: the shift to MaxShiftShare of its height (and MaxShiftPx), the scale to
    /// MinScale–MaxScale; shifts to 0.1 px, the scale to 0.001.
    public static TypeQaMove Clamp(TypeQaMove move, TypeQaPiece piece)
    {
        double limit = Math.Min(MaxShiftPx, Math.Max(1, piece.Height * MaxShiftShare));
        return move with
        {
            Dx = Math.Round(Math.Clamp(move.Dx, -limit, limit), 1, MidpointRounding.AwayFromZero),
            Dy = Math.Round(Math.Clamp(move.Dy, -limit, limit), 1, MidpointRounding.AwayFromZero),
            Scale = Math.Round(Math.Clamp(move.Scale, MinScale, MaxScale), 3, MidpointRounding.AwayFromZero),
        };
    }

    /// The moves as the engine's place command reads them: [{index, dx, dy, scale}].
    public static string ToJson(IEnumerable<TypeQaMove> moves)
    {
        var sb = new StringBuilder("[");
        foreach (var m in moves)
        {
            if (sb.Length > 1) sb.Append(", ");
            sb.Append(CultureInfo.InvariantCulture, $"{{\"index\": {m.Index}, \"dx\": {m.Dx}, \"dy\": {m.Dy}, \"scale\": {m.Scale}}}");
        }
        return sb.Append(']').ToString();
    }

    /// The JSON text of the answer's array: from its first '[' (or the '{' before it when that object holds "moves") to
    /// the bracket that closes it. Null when there is none.
    private static string? Array(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return null;
        int open = answer.IndexOf('[');
        if (open < 0) return null;
        int brace = answer.LastIndexOf('{', open);
        if (brace >= 0 && answer.IndexOf("\"moves\"", brace, StringComparison.Ordinal) is int key and >= 0 && key < open) open = brace;
        int close = Closing(answer, open);
        return close < 0 ? null : answer[open..(close + 1)];
    }

    /// The index of the bracket that closes the one at `open`, outside strings; -1 when it is never closed.
    private static int Closing(string s, int open)
    {
        int depth = 0;
        bool inString = false;
        for (int i = open; i < s.Length; i++)
        {
            char c = s[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"':
                    inString = true;
                    break;
                case '[' or '{':
                    depth++;
                    break;
                case ']' or '}':
                    if (--depth == 0) return i;
                    break;
            }
        }
        return -1;
    }

    private static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d) ? d : null;
}
