using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Bloom.Ai;

/// What a turn of a T3 thread changed, from the checkpoint T3 writes at its end: a JSON list with the path of each file
/// and its counts of lines. `Cut`: T3 sent only the start of a long list, so there are more files than these.
internal sealed class ChangedFiles
{
    public IReadOnlyList<ChangedFile> Files { get; }
    public bool Cut { get; }
    public int Added { get; }
    public int Removed { get; }

    private ChangedFiles(List<ChangedFile> files, bool cut)
    {
        (Files, Cut) = (files, cut);
        Added = files.Sum(f => f.Added);
        Removed = files.Sum(f => f.Removed);
    }

    /// The files in `text`; null when it says none, or not how many lines of any. A file without both counts is left out
    /// rather than shown with a number T3 did not give, and what comes after a cut or a broken piece is not read.
    public static ChangedFiles? Read(string text, bool cut)
    {
        var files = new List<ChangedFile>();
        var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(text), isFinalBlock: !cut, default);
        try
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray) return null;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
            {
                if (!JsonElement.TryParseValue(ref reader, out var one)) break;
                if (File(one.Value) is { } file) files.Add(file);
            }
        }
        catch (JsonException)
        {
            // broken from here on: the files before it stand
        }
        return files.Count == 0 ? null : new ChangedFiles(files, cut);
    }

    private static ChangedFile? File(JsonElement one) =>
        one.ValueKind == JsonValueKind.Object
        && one.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.String && path.GetString() is { Length: > 0 } name
        && Count(one, "additions") is { } added && Count(one, "deletions") is { } removed
            ? new ChangedFile(name, added, removed) : null;

    private static int? Count(JsonElement one, string name) =>
        one.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out int count) && count >= 0 ? count : null;
}
