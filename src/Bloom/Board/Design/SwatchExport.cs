using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Board.Design;

/// One named colour swatch exported across CSS, Tailwind, DTCG, ASE, GPL and SVG formats.
internal readonly record struct NamedSwatch(string Name, Color Color);

/// Pure C# swatch and tonal-scale exporters: CSS custom properties, Tailwind v4 @theme, W3C DTCG JSON,
/// Adobe Swatch Exchange (.ase v1.0 big-endian), GIMP Palette (.gpl) and pasteable SVG colour strips.
internal static class SwatchExport
{
    private const ushort AseMajorVersion = 1;
    private const ushort AseMinorVersion = 0;
    private const ushort AseBlockGroupStart = 0xC001;
    private const ushort AseBlockGroupEnd = 0xC002;
    private const ushort AseBlockColor = 0x0001;
    private const ushort AseColorTypeGlobal = 0;
    private const int MaxAseNameChars = 256;

    /// Converts an 11-step TonalScale into named swatches (`{prefix}-50` .. `{prefix}-950`).
    public static NamedSwatch[] SwatchesFromScale(TonalScale scale, string prefix = "brand")
    {
        ArgumentNullException.ThrowIfNull(scale);
        string slug = SanitizeTokenName(prefix);
        var list = new NamedSwatch[scale.Stops.Count];
        for (int i = 0; i < scale.Stops.Count; i++)
        {
            var stop = scale.Stops[i];
            list[i] = new NamedSwatch($"{slug}-{stop.Step}", stop.Color);
        }
        return list;
    }

    /// Exports a TonalScale as CSS custom properties with `:root`, `[data-theme="light"]` and `[data-theme="dark"]` blocks.
    public static string ToCssVariables(TonalScale scale, string prefix = "brand")
    {
        ArgumentNullException.ThrowIfNull(scale);
        string slug = SanitizeTokenName(prefix);
        var sb = new StringBuilder(1024);

        sb.Append(":root {\n");
        for (int i = 0; i < scale.Stops.Count; i++)
        {
            var stop = scale.Stops[i];
            AppendCssVar(sb, $"{slug}-{stop.Step}", stop.Color);
        }
        AppendSemanticCssVars(sb, slug, scale.Light);
        sb.Append("}\n\n[data-theme=\"light\"] {\n");
        AppendSemanticCssVars(sb, slug, scale.Light);
        sb.Append("}\n\n[data-theme=\"dark\"] {\n");
        AppendSemanticCssVars(sb, slug, scale.Dark);
        sb.Append("}\n");

        return sb.ToString();
    }

    /// Exports named swatches as `:root` CSS custom properties, with an optional `[data-theme="dark"]` block.
    public static string ToCssVariables(IReadOnlyList<NamedSwatch> swatches, IReadOnlyList<NamedSwatch>? darkSwatches = null)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        var sb = new StringBuilder(swatches.Count * 32 + 64);

        sb.Append(":root {\n");
        var seenLight = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < swatches.Count; i++) AppendCssVar(sb, UniqueSlug(seenLight, swatches[i].Name), swatches[i].Color);
        sb.Append("}\n");

        if (darkSwatches is { Count: > 0 })
        {
            sb.Append("\n[data-theme=\"dark\"] {\n");
            var seenDark = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < darkSwatches.Count; i++) AppendCssVar(sb, UniqueSlug(seenDark, darkSwatches[i].Name), darkSwatches[i].Color);
            sb.Append("}\n");
        }

        return sb.ToString();
    }

    /// Exports a TonalScale as a Tailwind CSS v4 `@theme` block (`--color-{prefix}-{step}`).
    public static string ToTailwindV4Theme(TonalScale scale, string prefix = "brand") =>
        ToTailwindV4Theme(SwatchesFromScale(scale, prefix));

    /// Exports named swatches as a Tailwind CSS v4 `@theme { --color-...: ...; }` block.
    public static string ToTailwindV4Theme(IReadOnlyList<NamedSwatch> swatches)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        var sb = new StringBuilder(swatches.Count * 36 + 32);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        sb.Append("@theme {\n");
        for (int i = 0; i < swatches.Count; i++)
        {
            string slug = SanitizeTokenName(swatches[i].Name);
            string baseVar = slug.StartsWith("color-", StringComparison.Ordinal) ? slug : "color-" + slug;
            string varName = UniqueName(seen, baseVar);
            AppendCssVar(sb, varName, swatches[i].Color);
        }
        sb.Append("}\n");
        return sb.ToString();
    }

    /// Exports a TonalScale in W3C Design Tokens Community Group (DTCG) JSON format.
    public static string ToDtcgJson(TonalScale scale, string prefix = "brand")
    {
        ArgumentNullException.ThrowIfNull(scale);
        string slug = SanitizeTokenName(prefix);
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject(slug);
            writer.WriteString("$type", "color");

            for (int i = 0; i < scale.Stops.Count; i++)
            {
                var stop = scale.Stops[i];
                WriteDtcgToken(writer, stop.Step.ToString(CultureInfo.InvariantCulture), stop.Color);
            }

            WriteSemanticDtcgGroup(writer, "light", scale.Light);
            WriteSemanticDtcgGroup(writer, "dark", scale.Dark);

            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    /// Exports named swatches in W3C Design Tokens Community Group (DTCG) JSON format.
    public static string ToDtcgJson(IReadOnlyList<NamedSwatch> swatches, string groupName = "palette")
    {
        ArgumentNullException.ThrowIfNull(swatches);
        string group = SanitizeTokenName(groupName);
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteStartObject(group);
            writer.WriteString("$type", "color");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < swatches.Count; i++)
            {
                string key = UniqueSlug(seen, swatches[i].Name);
                WriteDtcgToken(writer, key, swatches[i].Color);
            }
            writer.WriteEndObject();
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray()).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
    }

    /// Exports a TonalScale as Adobe Swatch Exchange (.ase) v1.0 big-endian binary bytes.
    public static byte[] ToAseBytes(TonalScale scale, string groupName = "Brand") =>
        ToAseBytes(SwatchesFromScale(scale, groupName), groupName);

    /// Exports named swatches as Adobe Swatch Exchange (.ase) v1.0 big-endian binary bytes.
    public static byte[] ToAseBytes(IReadOnlyList<NamedSwatch> swatches, string? groupName = null)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        bool hasGroup = !string.IsNullOrWhiteSpace(groupName);
        uint blockCount = (uint)swatches.Count + (hasGroup ? 2u : 0u);

        using var ms = new MemoryStream(12 + swatches.Count * 48);
        Span<byte> buf4 = stackalloc byte[4];
        Span<byte> buf2 = stackalloc byte[2];

        // Header: "ASEF" + version 1.0 + block count.
        ms.Write("ASEF"u8);
        WriteUInt16Be(ms, buf2, AseMajorVersion);
        WriteUInt16Be(ms, buf2, AseMinorVersion);
        WriteUInt32Be(ms, buf4, blockCount);

        if (hasGroup)
        {
            string cleanGroup = SingleLineBounded(groupName!, MaxAseNameChars);
            byte[] groupBytes = Encoding.BigEndianUnicode.GetBytes(cleanGroup);
            uint groupBlockLen = (uint)(2 + groupBytes.Length + 2);
            WriteUInt16Be(ms, buf2, AseBlockGroupStart);
            WriteUInt32Be(ms, buf4, groupBlockLen);
            WriteUInt16Be(ms, buf2, (ushort)(cleanGroup.Length + 1));
            ms.Write(groupBytes);
            ms.Write("\0\0"u8);
        }

        for (int i = 0; i < swatches.Count; i++)
        {
            string cleanName = SingleLineBounded(string.IsNullOrWhiteSpace(swatches[i].Name) ? $"Color {i + 1}" : swatches[i].Name, MaxAseNameChars);
            byte[] nameBytes = Encoding.BigEndianUnicode.GetBytes(cleanName);
            // Block body: uint16 nameLen + UTF-16BE name + NUL (2 bytes) + "RGB " (4 bytes) + 3*float32 (12 bytes) + uint16 colorType (2 bytes).
            uint blockLen = (uint)(2 + nameBytes.Length + 2 + 4 + 12 + 2);

            WriteUInt16Be(ms, buf2, AseBlockColor);
            WriteUInt32Be(ms, buf4, blockLen);
            WriteUInt16Be(ms, buf2, (ushort)(cleanName.Length + 1));
            ms.Write(nameBytes);
            ms.Write("\0\0"u8);

            ms.Write("RGB "u8);
            Color c = swatches[i].Color;
            WriteSingleBe(ms, buf4, c.R / 255f);
            WriteSingleBe(ms, buf4, c.G / 255f);
            WriteSingleBe(ms, buf4, c.B / 255f);
            WriteUInt16Be(ms, buf2, AseColorTypeGlobal);
        }

        if (hasGroup)
        {
            WriteUInt16Be(ms, buf2, AseBlockGroupEnd);
            WriteUInt32Be(ms, buf4, 0u);
        }

        return ms.ToArray();
    }

    /// Exports a TonalScale in GIMP Palette (.gpl) text format.
    public static string ToGplText(TonalScale scale, string paletteName = "Brand", int columns = 0) =>
        ToGplText(SwatchesFromScale(scale, paletteName), paletteName, columns);

    /// Exports named swatches in GIMP Palette (.gpl) text format.
    public static string ToGplText(IReadOnlyList<NamedSwatch> swatches, string paletteName = "Palette", int columns = 0)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        string safeTitle = SingleLine(string.IsNullOrWhiteSpace(paletteName) ? "Palette" : paletteName);
        int cols = columns > 0 ? columns : Math.Clamp(swatches.Count, 1, 11);

        var sb = new StringBuilder(64 + swatches.Count * 32);
        sb.Append("GIMP Palette\n");
        sb.Append("Name: ").Append(safeTitle).Append('\n');
        sb.Append("Columns: ").Append(cols.ToString(CultureInfo.InvariantCulture)).Append('\n');
        sb.Append("#\n");

        for (int i = 0; i < swatches.Count; i++)
        {
            Color c = swatches[i].Color;
            string label = SingleLine(string.IsNullOrWhiteSpace(swatches[i].Name) ? ColorBook.Hex(c) : swatches[i].Name);
            sb.AppendFormat(CultureInfo.InvariantCulture, "{0,3} {1,3} {2,3}\t{3}\n", c.R, c.G, c.B, label);
        }

        return sb.ToString();
    }

    /// Exports a TonalScale as a crisp horizontal SVG swatch strip pasteable into Figma and Illustrator.
    public static string ToSvgChips(TonalScale scale, string prefix = "brand", int chipWidth = 80, int chipHeight = 80) =>
        ToSvgChips(SwatchesFromScale(scale, prefix), chipWidth, chipHeight);

    /// Exports named swatches as a crisp horizontal SVG swatch strip pasteable into Figma and Illustrator.
    public static string ToSvgChips(IReadOnlyList<NamedSwatch> swatches, int chipWidth = 80, int chipHeight = 80)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(chipWidth, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(chipHeight, 0);

        int totalWidth = checked(Math.Max(1, swatches.Count) * chipWidth);
        var sb = new StringBuilder(160 + swatches.Count * 120);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        sb.AppendFormat(
            CultureInfo.InvariantCulture,
            "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{0}\" height=\"{1}\" viewBox=\"0 0 {0} {1}\" shape-rendering=\"crispEdges\">\n",
            totalWidth,
            chipHeight);

        for (int i = 0; i < swatches.Count; i++)
        {
            string hex = ColorBook.Hex(swatches[i].Color);
            string id = EscapeXml(UniqueSlug(seen, swatches[i].Name, xmlId: true));
            string title = EscapeXml($"{SingleLine(swatches[i].Name)} {hex}".Trim());
            int x = checked(i * chipWidth);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "  <rect id=\"{0}\" x=\"{1}\" y=\"0\" width=\"{2}\" height=\"{3}\" fill=\"{4}\"><title>{5}</title></rect>\n",
                id,
                x,
                chipWidth,
                chipHeight,
                hex,
                title);
        }

        sb.Append("</svg>\n");
        return sb.ToString();
    }

    private static void AppendSemanticCssVars(StringBuilder sb, string slug, SemanticTokens tokens)
    {
        AppendCssVar(sb, $"{slug}-bg", tokens.Background);
        AppendCssVar(sb, $"{slug}-surface", tokens.Surface);
        AppendCssVar(sb, $"{slug}-border", tokens.Border);
        AppendCssVar(sb, $"{slug}-text", tokens.Text);
        AppendCssVar(sb, $"{slug}-text-muted", tokens.TextMuted);
        AppendCssVar(sb, $"{slug}-accent", tokens.Accent);
        AppendCssVar(sb, $"{slug}-accent-ink", tokens.AccentInk);
    }

    private static void AppendCssVar(StringBuilder sb, string name, Color color) =>
        sb.Append("  --").Append(name).Append(": ").Append(ColorBook.Hex(color)).Append(";\n");

    private static void WriteSemanticDtcgGroup(Utf8JsonWriter writer, string name, SemanticTokens tokens)
    {
        writer.WriteStartObject(name);
        WriteDtcgToken(writer, "background", tokens.Background);
        WriteDtcgToken(writer, "surface", tokens.Surface);
        WriteDtcgToken(writer, "border", tokens.Border);
        WriteDtcgToken(writer, "text", tokens.Text);
        WriteDtcgToken(writer, "text-muted", tokens.TextMuted);
        WriteDtcgToken(writer, "accent", tokens.Accent);
        WriteDtcgToken(writer, "accent-ink", tokens.AccentInk);
        writer.WriteEndObject();
    }

    private static void WriteDtcgToken(Utf8JsonWriter writer, string name, Color color)
    {
        writer.WriteStartObject(name);
        writer.WriteString("$type", "color");
        writer.WriteString("$value", ColorBook.Hex(color));
        writer.WriteEndObject();
    }

    private static void WriteUInt16Be(Stream stream, Span<byte> buf, ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(buf, value);
        stream.Write(buf);
    }

    private static void WriteUInt32Be(Stream stream, Span<byte> buf, uint value)
    {
        BinaryPrimitives.WriteUInt32BigEndian(buf, value);
        stream.Write(buf);
    }

    private static void WriteSingleBe(Stream stream, Span<byte> buf, float value)
    {
        BinaryPrimitives.WriteSingleBigEndian(buf, value);
        stream.Write(buf);
    }

    private static string UniqueSlug(HashSet<string> seen, string? rawName, bool xmlId = false)
    {
        string baseSlug = SanitizeTokenName(rawName);
        if (xmlId && char.IsAsciiDigit(baseSlug[0])) baseSlug = "swatch-" + baseSlug;
        return UniqueName(seen, baseSlug);
    }

    private static string UniqueName(HashSet<string> seen, string baseSlug)
    {
        if (seen.Add(baseSlug)) return baseSlug;
        for (int n = 2; ; n++)
        {
            string candidate = $"{baseSlug}-{n.ToString(CultureInfo.InvariantCulture)}";
            if (seen.Add(candidate)) return candidate;
        }
    }

    /// Normalizes a token label into a lowercase ASCII CSS/JSON identifier slug.
    private static string SanitizeTokenName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "color";
        var sb = new StringBuilder(name.Length);
        bool prevDash = true;
        foreach (char ch in name)
        {
            char c = ch is >= 'A' and <= 'Z' ? (char)(ch + 32) : ch;
            if ((c is >= 'a' and <= 'z') || (c is >= '0' and <= '9'))
            {
                sb.Append(c);
                prevDash = false;
            }
            else if (!prevDash)
            {
                sb.Append('-');
                prevDash = true;
            }
        }
        while (sb.Length > 0 && sb[^1] == '-') sb.Length--;
        return sb.Length > 0 ? sb.ToString() : "color";
    }

    private static string SingleLine(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\r' or '\n') sb.Append(' ');
            else if (!char.IsControl(c)) sb.Append(c);
        }
        return sb.ToString().Trim();
    }

    private static string SingleLineBounded(string text, int maxChars)
    {
        string clean = SingleLine(text);
        if (clean.Length <= maxChars) return clean;
        int len = maxChars;
        if (len > 0 && char.IsHighSurrogate(clean[len - 1])) len--;
        return clean[..len];
    }

    private static string EscapeXml(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            switch (c)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default:
                    if (!char.IsControl(c) || c == '\t') sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
