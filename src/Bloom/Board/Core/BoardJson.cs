using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bloom.Core;

namespace Bloom.Board.Core;

/// The board's JSON forms: board.json as Json.Options writes it, each ops.jsonl line compact (one op per line).
internal static class BoardJson
{
    /// Json.Options without the indentation: one op per line.
    public static readonly JsonSerializerOptions Line = new(Json.Options) { WriteIndented = false };

    /// Preserves explicit null properties so cleared nullable fields produce null writes in LWW registers.
    public static readonly JsonSerializerOptions Full = new(Json.Options)
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static readonly JsonElement Null = Parse("null");
    public static readonly JsonElement True = Parse("true");
    public static readonly JsonElement False = Parse("false");

    /// The value of a field that holds an object whose own fields are kept one by one ("sticky" for "sticky.text").
    public static readonly JsonElement EmptyObject = Parse("{}");

    public static readonly JsonElement EmptyArray = Parse("[]");

    public static JsonElement ToElement<T>(T value) => JsonSerializer.SerializeToElement(value, Full);

    /// A deep copy through JSON.
    public static T Clone<T>(T value) where T : class =>
        JsonSerializer.Deserialize<T>(JsonSerializer.SerializeToUtf8Bytes(value, Line), Line) ?? throw new InvalidDataException("a copy came back empty");

    /// The op as one ops.jsonl line, without the line break.
    public static string OpLine(BoardOp op) => JsonSerializer.Serialize(op, Line);

    /// The op on a line of ops.jsonl; null for a blank, broken (a write cut short) or incomplete line.
    public static BoardOp? ParseOp(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            var op = JsonSerializer.Deserialize<BoardOp>(line, Line);
            return op is { IsWellFormed: true } ? op : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// A value that owns its memory (no document to keep alive or dispose).
    public static JsonElement Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    /// JSON bytes as a value that owns its memory.
    public static JsonElement Parse(byte[] utf8)
    {
        using var doc = JsonDocument.Parse(utf8);
        return doc.RootElement.Clone();
    }
}
