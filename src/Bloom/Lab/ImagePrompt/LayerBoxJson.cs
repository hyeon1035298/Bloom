using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bloom.Lab;

/// A LayerBox in prompt.json as [x, y, w, h]; one that can't be read is no box, so the rest of the file still opens.
internal sealed class LayerBoxJson : JsonConverter<LayerBox>
{
    public override LayerBox? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        return LayerBox.Read(doc.RootElement);
    }

    public override void Write(Utf8JsonWriter writer, LayerBox value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.W);
        writer.WriteNumberValue(value.H);
        writer.WriteEndArray();
    }
}
