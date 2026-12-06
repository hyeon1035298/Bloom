using System.Text.Json;

namespace Bloom.Lab;

/// A page script's value read leniently: `undefined`, null and a value of another kind give the empty answer.
internal static class JsonValues
{
    public static string? GetStringOrNull(this JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static int GetInt32OrZero(this JsonElement value) => value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double n) ? (int)n : 0;
}
