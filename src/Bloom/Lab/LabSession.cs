using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Lab;

/// One run of an experiment: what went in, what came out and where it stands. Kept as session.json in its own folder
/// (LabStore); `Inputs` are the files copied to in\, relative to that folder.
internal sealed class LabSession
{
    public string Id { get; set; } = "";
    [JsonConverter(typeof(JsonStringEnumConverter))] public LabKind Kind { get; set; }
    public string Title { get; set; } = "";
    public DateTime Created { get; set; }
    public LabAiChoice Ai { get; set; } = LabAiChoice.Default();
    public int Rounds { get; set; } = 1;
    public List<string> Inputs { get; set; } = new();
    public Dictionary<string, string> Options { get; set; } = new();
    public string Status { get; set; } = LabStatus.New;
    public List<LabResult> Results { get; set; } = new();
    public string? ChatThreadId { get; set; }
    public string? Error { get; set; }

    /// True from the end of a run nobody was looking at until the session is opened; left out of the file otherwise.
    public bool? Unseen { get; set; }

    /// Keep fields from a newer version when crash recovery updates the status.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    /// Where the session lives; set by the store, not saved.
    [JsonIgnore] public string Folder { get; set; } = "";
}
