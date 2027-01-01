using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Lab;

/// About where a layer lies on the picture, in tenths of its sides as the grid the AI reads them off has them: the left
/// and top edge, the width and the height. Kept as [x, y, w, h].
[JsonConverter(typeof(LayerBoxJson))]
internal sealed record LayerBox(double X, double Y, double W, double H)
{
    /// A side of the picture.
    public const double Full = 10;

    private const double Least = 0.1, Percent = 100;

    /// The box kept on the picture, to one decimal; null when nothing of it is left.
    public static LayerBox? On(double x, double y, double w, double h)
    {
        if (!(double.IsFinite(x) && double.IsFinite(y) && double.IsFinite(w) && double.IsFinite(h))) return null;
        double left = Tidy(x), top = Tidy(y), right = Tidy(x + w), bottom = Tidy(y + h);
        return right - left < Least || bottom - top < Least ? null : new LayerBox(left, top, Math.Round(right - left, 1), Math.Round(bottom - top, 1));
    }

    private static double Tidy(double v) => Math.Round(Math.Clamp(v, 0, Full), 1);

    /// The box as an AI wrote it: four numbers (in a list, as words, or under the names x, y, w, h or left, top, width,
    /// height), in tenths or, when one is past ten, in percent; null for anything else.
    public static LayerBox? Read(JsonElement e)
    {
        List<double> n;
        if (e.ValueKind == JsonValueKind.Array) n = e.EnumerateArray().Select(Number).OfType<double>().ToList();
        else if (e.ValueKind == JsonValueKind.Object)
        {
            double? Side(params string[] names) => e.EnumerateObject().Where(p => names.Contains(p.Name, StringComparer.OrdinalIgnoreCase)).Select(p => Number(p.Value)).FirstOrDefault();
            n = new[] { Side("x", "left"), Side("y", "top"), Side("w", "width"), Side("h", "height") }.OfType<double>().ToList();
        }
        else return null;
        if (n.Count != 4) return null;
        double k = n.Max() > Full ? Full / Percent : 1;
        return On(n[0] * k, n[1] * k, n[2] * k, n[3] * k);
    }

    private static double? Number(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => e.GetDouble(),
        JsonValueKind.String when double.TryParse(e.GetString()?.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) => v,
        _ => null,
    };
}
