using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Core;

namespace Bloom.Lab;

/// Image to Prompt's result as it is kept in the session: the prompts, the colours measured on the reference and its
/// size. Saved as out\prompt.json; reopening a session reads it back.
internal sealed class ImagePromptDoc
{
    public const string FileName = "prompt.json";

    public string OneLine { get; set; } = "";
    public List<PromptLayer> Layers { get; set; } = new();
    public List<PaletteShare> Palette { get; set; } = new();
    public int Width { get; set; }
    public int Height { get; set; }

    /// The result's file inside the session folder, relative to it.
    public static string RelativeFile => Path.Combine(LabStore.OutputsDir, FileName);

    /// The words an image model gets for the layered form: each layer's prompt in order, back to front, one per line, with
    /// no tags (a tag can be printed into the picture) and none for an empty slot.
    public string LayersText() => string.Join("\n", Layers.Select(l => l.Prompt).Where(p => p.Length > 0));

    /// The text of the form on show: the one line, or the layers.
    public string TextOf(bool layers) => layers ? LayersText() : OneLine;

    /// The slot `id` ("L3"), or null.
    public PromptLayer? Layer(string id) => Layers.Find(l => l.Id == id);

    public static ImagePromptDoc? Load(LabSession s)
    {
        string file = Path.Combine(s.Folder, RelativeFile);
        if (!File.Exists(file)) return null;
        var doc = Json.Load<ImagePromptDoc>(file);
        return doc.OneLine.Length == 0 && doc.Layers.Count == 0 ? null : doc;
    }

    public void Save(LabSession s)
    {
        if (LabStore.Deleted(s)) return; // a field left by the deletion hands over its words after it
        Directory.CreateDirectory(Path.Combine(s.Folder, LabStore.OutputsDir));
        Json.Save(Path.Combine(s.Folder, RelativeFile), this);
    }

    /// Takes the AI's prompts in; the colours and the size stay, and a layer the answer gives no place keeps the one it had.
    /// `asked`: the layers as they were when the AI was asked, so what was changed by hand since stays.
    public void Take(PromptAnswer answer, IReadOnlyList<PromptLayer>? asked = null)
    {
        OneLine = answer.OneLine;
        Layers = answer.Layers.Select(l => l.Box is null && l.Prompt.Length > 0 ? l with { Box = Layer(l.Id)?.Box } : l).Select(l => ByHand(l, asked)).ToList();
    }

    /// The AI's `next` with the words and the place its layer was given by hand since `asked`.
    private PromptLayer ByHand(PromptLayer next, IReadOnlyList<PromptLayer>? asked)
    {
        if (Layer(next.Id) is not { } now || asked?.FirstOrDefault(l => l.Id == next.Id) is not { } then) return next;
        if (now.Prompt != then.Prompt) next = next with { Prompt = now.Prompt };
        return now.Box != then.Box ? next with { Box = now.Box } : next;
    }

    /// Puts `layer` in its slot's place.
    public void Put(PromptLayer layer)
    {
        int at = Layers.FindIndex(l => l.Id == layer.Id);
        if (at >= 0) Layers[at] = layer;
    }
}
