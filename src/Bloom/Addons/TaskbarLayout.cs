using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;

namespace Bloom.Addons;

/// What 작업표시줄 꾸미기 shows of a taskbar: the taskbar itself, held out, or its island with the taskbar away.
internal enum TaskbarView { Bar = 1, Island = 2 }

/// One thing on the taskbar or its island: what it is (the protocol's id: "bar", "folder", "usage", "tray.volume",
/// "island"…), a folder's or an app's name, and where it is in screen pixels.
internal readonly record struct TaskbarPart(string Id, string Name, Int32Rect Rect, long Arrival = 0);

/// Where a taskbar's parts are, as PillTaskbar told them (protocol 9). `There`: the taskbar, or the island, is shown
/// now. `Edge`: 1 top, 2 bottom, 3 left, 4 right.
internal sealed record TaskbarLayout(TaskbarView View, bool There, int Edge, double Scale, Int32Rect Taskbar, IReadOnlyList<TaskbarPart> Parts)
{
    /// Along the left or right side of the screen.
    public bool Upright => Edge is 3 or 4;

    /// Of the taskbar's window, which runs from one end of its monitor's edge to the other (px).
    public int Length => Upright ? Taskbar.Height : Taskbar.Width;

    /// Null when the text is not a layout.
    public static TaskbarLayout? Read(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject o || AddonSchema.Int(o["mode"]) is not (1 or 2) || Box(o["taskbar"]) is not { } taskbar) return null;
            var parts = new List<TaskbarPart>();
            foreach (var p in (o["parts"] as JsonArray ?? []).OfType<JsonObject>())
                if (Text(p["id"]) is { Length: > 0 } id && Box(p["rect"]) is { } rect)
                {
                    long arrival = !p.ContainsKey("arrival") ? 0 :
                        p["arrival"] is JsonValue v && v.TryGetValue<long>(out var n) && n > 0 ? n : -1;
                    parts.Add(new TaskbarPart(id, Text(p["name"]) ?? "", rect, arrival));
                }
            int dpi = AddonSchema.Int(o["dpi"]) is int d and > 0 ? d : 96;
            return new TaskbarLayout((TaskbarView)AddonSchema.Int(o["mode"])!.Value, o["there"]?.GetValueKind() == JsonValueKind.True,
                AddonSchema.Int(o["edge"]) is int e and >= 1 and <= 4 ? e : 2, dpi / 96.0, taskbar, parts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// Never resolve a running app through another cell with the same name.
    public TaskbarPart? App(string id) => There && View == TaskbarView.Bar && id.Length > 0 &&
        Parts.Where(p => p.Id == "app" && p.Name == id).Take(2).ToArray() is [var app] ? app : null;

    /// The part under a point (screen pixels): the smallest one, so a thing on the bar comes before the bar.
    public TaskbarPart? At(double x, double y)
    {
        TaskbarPart? found = null;
        foreach (var p in Parts)
            if (x >= p.Rect.X && y >= p.Rect.Y && x < p.Rect.X + p.Rect.Width && y < p.Rect.Y + p.Rect.Height
                && (found is not { } f || Area(p.Rect) <= Area(f.Rect))) found = p;
        return found;
    }

    /// What the parts cover together, or the taskbar's own window without any.
    public Int32Rect Bounds
    {
        get
        {
            if (Parts.Count == 0) return Taskbar;
            int left = Parts.Min(p => p.Rect.X), top = Parts.Min(p => p.Rect.Y);
            return new Int32Rect(left, top, Parts.Max(p => p.Rect.X + p.Rect.Width) - left, Parts.Max(p => p.Rect.Y + p.Rect.Height) - top);
        }
    }

    private static long Area(Int32Rect r) => (long)r.Width * r.Height;

    private static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue(out string? s) ? s : null;

    /// [left, top, right, bottom]; null for anything else, or one without room.
    private static Int32Rect? Box(JsonNode? n)
    {
        if (n is not JsonArray { Count: 4 } a) return null;
        var v = a.Select(AddonSchema.Int).ToArray();
        if (v.Any(x => x is null)) return null;
        int width = v[2]!.Value - v[0]!.Value, height = v[3]!.Value - v[1]!.Value;
        return width > 0 && height > 0 ? new Int32Rect(v[0]!.Value, v[1]!.Value, width, height) : null;
    }
}
