using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bloom.Core;

namespace Bloom.Clip;

/// One thing that was copied: text, a picture (kept as a PNG next to the history) or files.
internal sealed class ClipEntry : IJsonOnDeserialized
{
    public string Id { get; set; } = ""; // "clip:" + content hash: the same copy twice is one entry
    public string Kind { get; set; } = "text"; // text | image | files
    public string? Text { get; set; }
    public List<string>? Files { get; set; }
    public string? Image { get; set; } // file name under Local\clipboard
    public int Width { get; set; }
    public int Height { get; set; }
    public string? Source { get; set; } // the app it was copied from
    public long Copied { get; set; }
    public bool Pinned { get; set; }

    public DateTime CopiedAt => DateTimeOffset.FromUnixTimeMilliseconds(Copied).LocalDateTime;

    /// A path copied as text and the file itself can have identical bytes. The same pixels can also
    /// form different rectangles. Qualify the old content ids both on load and on a new copy.
    internal void Identify()
    {
        const string prefix = "clip:";
        if (!Id.StartsWith(prefix, StringComparison.Ordinal) || Id.AsSpan(prefix.Length).Contains(':')) return;
        if (Kind == "files") Id += ":files";
        else if (Kind == "image") Id += $":{Width}x{Height}";
    }

    void IJsonOnDeserialized.OnDeserialized()
    {
        Identify();
        Json.CheckTime(Copied);
        if (Image is { } name && (name != Path.GetFileName(name) || !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)))
            throw new JsonException("not a clipboard picture");
    }
}

internal sealed class ClipFile
{
    public List<ClipEntry> Items { get; set; } = new();
}
