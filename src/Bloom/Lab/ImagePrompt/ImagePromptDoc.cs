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
        Directory.CreateDirectory(Path.Combine(s.Folder, LabStore.OutputsDir));
        Json.Save(Path.Combine(s.Folder, RelativeFile), this);
    }

    /// Takes the AI's prompts in; the colours and the size stay.
    public void Take(PromptAnswer answer)
    {
        OneLine = answer.OneLine;
        Layers = answer.Layers.ToList();
    }
}
