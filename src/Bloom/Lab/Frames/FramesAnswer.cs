using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Bloom.Lab;

/// What the AI's answer to a frame request says, checked against the catalog. The answer is one JSON object (it may come
/// wrapped in a code fence or a sentence): a key that is missing, or present with a value that does not fit, keeps the
/// current setting; only a device the catalog does not have fails the answer.
internal static class FramesAnswer
{
    private const int ReasonMax = 240;

    /// → (the settings the answer gives, its reason, null), or (null, null, why not).
    public static (FramesSettings? settings, string? reason, string? error) Parse(string? text, FramesSettings current)
    {
        string unreadable = Tr("AI의 답을 읽지 못했습니다", "Could not read the AI's answer");
        string body = text ?? "";
        int open = body.IndexOf('{'), close = body.LastIndexOf('}');
        if (open < 0 || close <= open) return (null, null, unreadable);
        try
        {
            using var doc = JsonDocument.Parse(body[open..(close + 1)], new JsonDocumentOptions { AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, null, unreadable);
            var s = current.Normalized();
            string? reason = null;
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                var v = p.Value;
                switch (p.Name.ToLowerInvariant())
                {
                    case "device":
                        string id = (v.ValueKind == JsonValueKind.String ? v.GetString() : null)?.Trim() ?? "";
                        var spec = DeviceCatalog.All.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
                        if (spec is null) return (null, null, Tr($"AI가 없는 기기를 골랐습니다 ({id})", $"The AI chose a device that does not exist ({id})"));
                        s = s with { Device = spec.Id };
                        break;
                    case "landscape":
                        if (Bool(v) is { } landscape) s = s with { Landscape = landscape };
                        break;
                    case "background":
                        if (v.ValueKind == JsonValueKind.String) s = s with { Background = Background(v.GetString()!, s.Background) };
                        break;
                    case "padding":
                        if (Number(v) is { } padding) s = s with { Padding = (int)Math.Round(Math.Clamp(padding, 0, FramesSettings.MaxPadding)) };
                        break;
                    case "fit":
                        if (FramesSettings.TryFit(v.ValueKind == JsonValueKind.String ? v.GetString() : null, out var fit)) s = s with { Fit = fit };
                        break;
                    case "shadow":
                        if (Bool(v) is { } shadow) s = s with { Shadow = shadow };
                        break;
                    case "reason":
                        if (v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is { Length: > 0 } r) reason = r.Length > ReasonMax ? r[..ReasonMax] : r;
                        break;
                }
            }
            return (s.Normalized(), reason, null);
        }
        catch (JsonException)
        {
            return (null, null, unreadable);
        }
    }

    /// "transparent" (or none) and "#RRGGBB" are the two backgrounds; anything else keeps `kept`.
    private static string Background(string value, string kept)
    {
        string t = value.Trim();
        if (t.Length == 0 || t.Equals(FramesSettings.Transparent, StringComparison.OrdinalIgnoreCase) || t.Equals("none", StringComparison.OrdinalIgnoreCase)) return FramesSettings.Transparent;
        return FramesSettings.TryColour(t, out var c) ? FramesSettings.Hex(c) : kept;
    }

    private static bool? Bool(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(v.GetString(), out bool b) => b,
        _ => null,
    };

    private static double? Number(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.String when double.TryParse(v.GetString()?.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) => n,
        _ => null,
    };
}
