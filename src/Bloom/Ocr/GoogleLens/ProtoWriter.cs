using System;
using System.IO;
using System.Text;

namespace Bloom.Ocr.GoogleLens;

/// The protobuf wire format, the little of it a Lens request needs: varints, strings, bytes and nested messages. Written
/// by hand rather than with Google.Protobuf and generated code: a request is a dozen fields, and the package would be
/// shipped for them alone.
internal sealed class ProtoWriter
{
    private const int Varint = 0, Length = 2;

    private readonly MemoryStream bytes = new();

    public byte[] ToArray() => bytes.ToArray();

    public ProtoWriter UInt(int field, ulong value)
    {
        Tag(field, Varint);
        Raw(value);
        return this;
    }

    public ProtoWriter Int(int field, long value) => UInt(field, unchecked((ulong)value));

    /// A string field; an empty one is left out, as proto3 leaves out a field at its default.
    public ProtoWriter Text(int field, string value) => value.Length == 0 ? this : Bytes(field, Encoding.UTF8.GetBytes(value));

    public ProtoWriter Bytes(int field, ReadOnlySpan<byte> value)
    {
        Tag(field, Length);
        Raw((ulong)value.Length);
        bytes.Write(value);
        return this;
    }

    public ProtoWriter Message(int field, Action<ProtoWriter> fill)
    {
        var inner = new ProtoWriter();
        fill(inner);
        return Bytes(field, inner.bytes.GetBuffer().AsSpan(0, (int)inner.bytes.Length));
    }

    private void Tag(int field, int wire) => Raw((ulong)((field << 3) | wire));

    private void Raw(ulong v)
    {
        while (v >= 0x80)
        {
            bytes.WriteByte((byte)(v | 0x80));
            v >>= 7;
        }
        bytes.WriteByte((byte)v);
    }
}
