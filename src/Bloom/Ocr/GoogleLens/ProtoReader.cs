using System;
using System.Buffers.Binary;
using System.Text;

namespace Bloom.Ocr.GoogleLens;

/// The protobuf wire format read field by field, the little of it a Lens response needs. A field Bloom does not use is
/// stepped over by its wire type, so a response with new fields still reads. Bytes that end inside a field throw
/// LensException.
internal sealed class ProtoReader
{
    private const int Varint = 0, Fixed64 = 1, Length = 2, Fixed32 = 5;

    private readonly byte[] data;
    private readonly int end;
    private int at;
    private int wire = -1;

    public ProtoReader(byte[] data) : this(data, 0, data.Length) { }

    private ProtoReader(byte[] data, int start, int end)
    {
        this.data = data;
        at = start;
        this.end = end;
    }

    /// The next field's number, or 0 at the end of the message.
    public int Next()
    {
        if (at >= end) return 0;
        ulong tag = Raw();
        wire = (int)(tag & 7);
        int field = (int)(tag >> 3);
        if (field <= 0) throw new LensException("bad field");
        return field;
    }

    public ulong UInt() => wire == Varint ? Raw() : throw new LensException("not a varint");

    public int Int() => unchecked((int)UInt());

    public float Float()
    {
        if (wire != Fixed32) throw new LensException("not a float");
        Need(4);
        float f = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(at, 4));
        at += 4;
        return f;
    }

    public string Text()
    {
        var (start, n) = Span();
        return Encoding.UTF8.GetString(data, start, n);
    }

    public ProtoReader Message()
    {
        var (start, n) = Span();
        return new ProtoReader(data, start, start + n);
    }

    public void Skip()
    {
        switch (wire)
        {
            case Varint:
                Raw();
                break;
            case Fixed64:
                Need(8);
                at += 8;
                break;
            case Length:
                Span();
                break;
            case Fixed32:
                Need(4);
                at += 4;
                break;
            default:
                throw new LensException("unknown wire type " + wire);
        }
    }

    private (int start, int n) Span()
    {
        if (wire != Length) throw new LensException("not length-delimited");
        ulong n = Raw();
        if (n > (ulong)(end - at)) throw new LensException("field past the end");
        int start = at;
        at += (int)n;
        return (start, (int)n);
    }

    private ulong Raw()
    {
        ulong v = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            Need(1);
            byte b = data[at++];
            v |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return v;
        }
        throw new LensException("varint too long");
    }

    private void Need(int n)
    {
        if (end - at < n) throw new LensException("message cut short");
    }
}
