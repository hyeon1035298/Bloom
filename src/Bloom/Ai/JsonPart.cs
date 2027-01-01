using System;
using System.Text.Json;

namespace Bloom.Ai;

/// JsonDocument rents a token index sized for its input. For a large CLI file that pool can keep
/// megabytes between reads. Validate the whole file, but build an index only for the part in use.
internal static class JsonPart
{
    public static ReadOnlyMemory<byte> Property(ReadOnlyMemory<byte> json, ReadOnlySpan<byte> name)
    {
        var reader = new Utf8JsonReader(json.Span);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject) throw new JsonException();
        ReadOnlyMemory<byte> found = default;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            bool match = reader.ValueTextEquals(name);
            if (!reader.Read()) throw new JsonException();
            if (match) found = Value(json, ref reader); // the last occurrence wins, as in TryGetProperty
            else reader.Skip();
        }
        return found;
    }

    public static ReadOnlyMemory<byte> Value(ReadOnlyMemory<byte> json, ref Utf8JsonReader reader)
    {
        int start = (int)reader.TokenStartIndex;
        reader.Skip();
        return json[start..(int)reader.BytesConsumed];
    }
}
