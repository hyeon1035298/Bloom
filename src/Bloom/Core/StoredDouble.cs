using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Core;

/// A number outside the range of a double reads as infinity, which cannot be written back to the store.
internal sealed class StoredDouble : JsonConverter<double>
{
    public override double Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.Number && reader.TryGetDouble(out double value) && double.IsFinite(value)
            ? value : throw new JsonException("number outside the stored range");

    public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
}
