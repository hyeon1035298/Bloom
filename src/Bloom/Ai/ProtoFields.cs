using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Bloom.Ai;

/// The fields asked for of one protobuf message, read the way T3 Code's Antigravity usage reader reads them
/// (antigravityUsageReader.ts `fields`, so both count the same calls): one pass keeps the varint and length-delimited
/// entries of the wanted field numbers, by where they are in the message (the bytes are not copied; each look is handed
/// the same message again); fixed 32- and 64-bit entries are stepped over. What T3 refuses throws InvalidDataException
/// here too: a group, field 0, a varint longer than 64 bits, a tag past 2^53, a length past the end. A number past 2^53
/// reads as 0, as T3's does. Not the Lens reader (Ocr\GoogleLens\ProtoReader): that one walks a byte[] it owns.
internal readonly struct ProtoFields
{
    private const int Varint = 0, Fixed64 = 1, Length = 2, Fixed32 = 5;
    private const ulong SafeMost = (1UL << 53) - 1; // JavaScript's Number.MAX_SAFE_INTEGER

    /// One entry kept: a varint (Length -1, Number its value, -1 past SafeMost) or bytes at Start.
    private readonly record struct Entry(int Field, long Number, int Start, int Length);

    private readonly List<Entry>? entries;

    private ProtoFields(List<Entry> entries) => this.entries = entries;

    /// The entries of `wanted` in `message`, in their order.
    public static ProtoFields Read(ReadOnlySpan<byte> message, ReadOnlySpan<int> wanted)
    {
        var kept = new List<Entry>();
        int at = 0;
        while (at < message.Length)
        {
            ulong tag = Raw(message, ref at);
            if (tag > SafeMost) throw new InvalidDataException("protobuf: bad tag");
            ulong number = tag >> 3;
            int wire = (int)(tag & 7);
            if (number == 0) throw new InvalidDataException("protobuf: field 0");
            int field = number > int.MaxValue ? -1 : (int)number;
            bool want = field > 0 && wanted.Contains(field);
            switch (wire)
            {
                case Varint:
                    ulong value = Raw(message, ref at);
                    if (want) kept.Add(new Entry(field, value > SafeMost ? -1 : (long)value, 0, -1));
                    break;
                case Fixed64 or Fixed32 or Length:
                    ulong length = wire == Length ? Raw(message, ref at) : wire == Fixed64 ? 8UL : 4UL;
                    if (length > SafeMost) throw new InvalidDataException("protobuf: bad length");
                    if (length > (ulong)(message.Length - at)) throw new InvalidDataException("protobuf: field past the end");
                    if (wire == Length && want) kept.Add(new Entry(field, 0, at, (int)length));
                    at += (int)length;
                    break;
                default:
                    throw new InvalidDataException("protobuf: wire type " + wire);
            }
        }
        return new ProtoFields(kept);
    }

    /// The first entry of `field` as a number; 0 when there is none, it is bytes or it is past 2^53.
    public long Number(int field) => First(field) is { Length: < 0, Number: >= 0 } e ? e.Number : 0;

    /// The first entry of `field` as bytes of `message` (the one read); false when there is none or it is a number.
    public bool Bytes(ReadOnlySpan<byte> message, int field, out ReadOnlySpan<byte> bytes)
    {
        if (First(field) is { Length: >= 0 } e)
        {
            bytes = message.Slice(e.Start, e.Length);
            return true;
        }
        bytes = default;
        return false;
    }

    /// The first entry of `field` as UTF-8 text, trimmed; "" when there is none. Bytes that aren't UTF-8 throw.
    public string Text(ReadOnlySpan<byte> message, int field)
    {
        if (!Bytes(message, field, out var bytes)) return "";
        try
        {
            return Strict.GetString(bytes).Trim();
        }
        catch (DecoderFallbackException e)
        {
            throw new InvalidDataException("protobuf: text not UTF-8", e);
        }
    }

    /// The wanted fields of the first entry of `field` (a message inside this one); none when it isn't bytes.
    public ProtoFields Nested(ReadOnlySpan<byte> message, int field, ReadOnlySpan<int> wanted, out ReadOnlySpan<byte> inner) =>
        Bytes(message, field, out inner) ? Read(inner, wanted) : new ProtoFields([]);

    /// Every entry of `field`, in order: (Start, Length) of its bytes, Length -1 for a number.
    public IEnumerable<(int Start, int Length)> All(int field)
    {
        foreach (var e in entries ?? [])
            if (e.Field == field) yield return (e.Start, e.Length);
    }

    private Entry? First(int field)
    {
        foreach (var e in entries ?? [])
            if (e.Field == field) return e;
        return null;
    }

    private static readonly UTF8Encoding Strict = new(false, true);

    /// A varint of at most 10 bytes whose last byte, at bit 63, holds no more than that bit.
    private static ulong Raw(ReadOnlySpan<byte> message, ref int at)
    {
        ulong v = 0;
        for (int shift = 0; shift < 70; shift += 7)
        {
            if (at >= message.Length || (shift == 63 && message[at] > 1)) throw new InvalidDataException("protobuf: bad varint");
            byte b = message[at++];
            v |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80) return v;
        }
        throw new InvalidDataException("protobuf: bad varint");
    }
}
