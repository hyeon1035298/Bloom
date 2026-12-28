using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Bloom.Core;

namespace Bloom.Board.OpenUi;

/// Bloom's own LibrarySpec for live cards (Board\OpenUi\Library\bloom-board.library.json, built into the dll): the
/// components, their traits and the table and chart limits, plus what its custom function does. Validation, the web
/// viewer and the guide given to agents all read this one file. The web viewer's copy of the function is
/// 61-livecard-library.js; both are held to the same vectors (Board\OpenUi\Vectors\bloom-board).
internal static class BloomBoardLibrary
{
    /// The library's name and version as a card stores it (`ui.library`).
    public const string Id = "bloom-board@1.0.0";

    private const string ResourceName = "Bloom.Board.OpenUi.Library.bloom-board.library.json";

    private static readonly Lazy<OpenUiLibrary> Parsed = new(() => OpenUiLibrary.FromJson(Spec()));

    /// The parsed library, read once and kept (it never changes while Bloom runs).
    public static OpenUiLibrary Library => Parsed.Value;

    /// The implementations of the library's custom functions.
    public static OpenUiFunctions Functions { get; } = new(
    [
        new("CountChecked", args => OpenUiValue.Num(CountChecked(args.TryGetValue("value", out var v) ? v : OpenUiValue.Null))),
    ]);

    /// The LibrarySpec JSON as built in, a fresh copy on each call.
    public static JsonObject Spec()
    {
        using var stream = EmbeddedFile.Open(ResourceName)
            ?? throw new FileNotFoundException("The build has no embedded " + ResourceName + ".");
        return JsonNode.Parse(stream)!.AsObject();
    }

    /// How many entries of a CheckBoxGroup value (an object of item → boolean) are true. Anything else counts 0: the
    /// built-in functions cannot count an object's fields, and a checklist's progress needs exactly that.
    public static int CountChecked(OpenUiValue value) =>
        value.Kind == OpenUiValueKind.Object ? value.Fields.Values.Count(f => f.Kind == OpenUiValueKind.Boolean && f.Boolean) : 0;

    /// The table and chart limits of the library's `traits.limits` (columns, rows, series and so on), by name.
    public static IReadOnlyDictionary<string, int> Limits()
    {
        var limits = new Dictionary<string, int>(StringComparer.Ordinal);
        if (Spec()["traits"]?["limits"] is JsonObject o)
            foreach (var (name, n) in o)
                if (n is JsonValue v && v.TryGetValue(out int i)) limits[name] = i;
        return limits;
    }
}
