using System;
using System.Windows.Media;

namespace Bloom.Board.Design;

/// Visual inspection filters applied to reference image cards on the board.
internal enum VisionFilter
{
    Normal,
    ValueL,
    FlipH,
    FlipV,
    Protanopia,
    Deuteranopia,
    Tritanopia,
}

/// Fast BGRA32 / Pbgra32 buffer transformer implementing OKLab L* perceptual value grayscale,
/// horizontal/vertical flips and Machado (2009) linear-RGB colour vision deficiency simulations.
internal static class ColorVision
{
    private const int LinearLutSize = 8192;
    private const float SrgbLinearCutoff = 0.0031308f;

    private static readonly float[] SrgbToLinear = MakeSrgbToLinear();
    private static readonly byte[] LinearToSrgbLut = MakeLinearToSrgb();

    // Machado, Oliveira & Fernandes (2009) severity-1.0 linear sRGB CVD simulation matrices (row sums = 1.0).
    private static readonly Matrix3x3 ProtanMatrix = new(
        0.152286f, 1.052583f, -0.204868f,
        0.114503f, 0.786281f, 0.099216f,
        -0.003882f, -0.048116f, 1.051998f);

    private static readonly Matrix3x3 DeutanMatrix = new(
        0.367322f, 0.860646f, -0.227968f,
        0.280085f, 0.672501f, 0.047413f,
        -0.011820f, 0.042940f, 0.968881f);

    private static readonly Matrix3x3 TritanMatrix = new(
        1.255528f, -0.076749f, -0.178779f,
        -0.078411f, 0.930809f, 0.147602f,
        0.004733f, 0.691367f, 0.303900f);

    /// Applies `filter` to a straight BGRA32 or premultiplied Pbgra32 buffer (supports in-place or copy).
    public static void ApplyFilter(
        ReadOnlySpan<byte> src,
        Span<byte> dst,
        int width,
        int height,
        int stride,
        VisionFilter filter,
        bool premultiplied = false)
    {
        if (premultiplied) TransformPbgra32(src, dst, width, height, stride, filter);
        else TransformBgra32(src, dst, width, height, stride, filter);
    }

    /// Applies `filter` to a straight (non-premultiplied) BGRA32 pixel buffer.
    public static void TransformBgra32(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride, VisionFilter filter) =>
        TransformCore(src, dst, width, height, stride, filter, premultiplied: false);

    /// Applies `filter` to a WPF premultiplied Pbgra32 pixel buffer, unpremultiplying before and repremultiplying after.
    public static void TransformPbgra32(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride, VisionFilter filter) =>
        TransformCore(src, dst, width, height, stride, filter, premultiplied: true);

    /// Applies a colour-only VisionFilter to a single straight sRGB colour (spatial flips return `color` unchanged).
    public static Color ApplyToColor(Color color, VisionFilter filter)
    {
        byte r = color.R, g = color.G, b = color.B;
        switch (filter)
        {
            case VisionFilter.ValueL:
                byte v = ToOkLabValueByte(r, g, b);
                return Color.FromArgb(color.A, v, v, v);
            case VisionFilter.Protanopia:
                TransformMatrix(ProtanMatrix, ref r, ref g, ref b);
                return Color.FromArgb(color.A, r, g, b);
            case VisionFilter.Deuteranopia:
                TransformMatrix(DeutanMatrix, ref r, ref g, ref b);
                return Color.FromArgb(color.A, r, g, b);
            case VisionFilter.Tritanopia:
                TransformMatrix(TritanMatrix, ref r, ref g, ref b);
                return Color.FromArgb(color.A, r, g, b);
            default:
                return color;
        }
    }

    private static void TransformCore(
        ReadOnlySpan<byte> src,
        Span<byte> dst,
        int width,
        int height,
        int stride,
        VisionFilter filter,
        bool premultiplied)
    {
        ValidateBuffers(src, dst, width, height, stride);
        if (width == 0 || height == 0) return;

        if (src.Overlaps(dst, out int overlapOffset) && overlapOffset != 0)
        {
            int copyLen = checked((height - 1) * stride + width * 4);
            byte[] copy = src[..copyLen].ToArray();
            src = copy;
        }

        switch (filter)
        {
            case VisionFilter.Normal:
                CopyRows(src, dst, width, height, stride);
                return;
            case VisionFilter.FlipH:
                FlipHorizontal(src, dst, width, height, stride);
                return;
            case VisionFilter.FlipV:
                FlipVertical(src, dst, width, height, stride);
                return;
            case VisionFilter.ValueL:
                ApplyValueL(src, dst, width, height, stride, premultiplied);
                return;
            case VisionFilter.Protanopia:
                ApplyMatrix(src, dst, width, height, stride, ProtanMatrix, premultiplied);
                return;
            case VisionFilter.Deuteranopia:
                ApplyMatrix(src, dst, width, height, stride, DeutanMatrix, premultiplied);
                return;
            case VisionFilter.Tritanopia:
                ApplyMatrix(src, dst, width, height, stride, TritanMatrix, premultiplied);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(filter), filter, "Unknown vision filter.");
        }
    }

    private static void ValidateBuffers(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        if (width == 0 || height == 0) return;
        int rowBytes = checked(width * 4);
        if (stride < rowBytes) throw new ArgumentOutOfRangeException(nameof(stride), stride, $"Stride must be at least {rowBytes}.");
        long required = (long)(height - 1) * stride + rowBytes;
        if (src.Length < required) throw new ArgumentException($"Source buffer length {src.Length} is smaller than required {required} bytes.", nameof(src));
        if (dst.Length < required) throw new ArgumentException($"Destination buffer length {dst.Length} is smaller than required {required} bytes.", nameof(dst));
    }

    private static void CopyRows(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride)
    {
        if (src.Overlaps(dst, out int offset) && offset == 0) return;
        int rowBytes = width * 4;
        for (int y = 0; y < height; y++)
        {
            int at = y * stride;
            src.Slice(at, rowBytes).CopyTo(dst.Slice(at, rowBytes));
        }
    }

    private static unsafe void FlipHorizontal(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride)
    {
        bool sameStart = src.Overlaps(dst, out int offset) && offset == 0;

        fixed (byte* srcBase = src)
        fixed (byte* dstBase = dst)
        {
            if (sameStart)
            {
                int half = width / 2;
                for (int y = 0; y < height; y++)
                {
                    uint* row = (uint*)(dstBase + (long)y * stride);
                    for (int x = 0; x < half; x++)
                    {
                        int mirror = width - 1 - x;
                        (row[x], row[mirror]) = (row[mirror], row[x]);
                    }
                }
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    uint* sRow = (uint*)(srcBase + (long)y * stride);
                    uint* dRow = (uint*)(dstBase + (long)y * stride);
                    for (int x = 0; x < width; x++) dRow[x] = sRow[width - 1 - x];
                }
            }
        }
    }

    private static unsafe void FlipVertical(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride)
    {
        bool sameStart = src.Overlaps(dst, out int offset) && offset == 0;

        int rowBytes = width * 4;
        if (sameStart)
        {
            fixed (byte* dstBase = dst)
            {
                int half = height / 2;
                for (int y = 0; y < half; y++)
                {
                    uint* top = (uint*)(dstBase + (long)y * stride);
                    uint* bot = (uint*)(dstBase + (long)(height - 1 - y) * stride);
                    for (int x = 0; x < width; x++) (top[x], bot[x]) = (bot[x], top[x]);
                }
            }
        }
        else
        {
            for (int y = 0; y < height; y++)
            {
                src.Slice(y * stride, rowBytes).CopyTo(dst.Slice((height - 1 - y) * stride, rowBytes));
            }
        }
    }

    private static unsafe void ApplyValueL(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride, bool premultiplied)
    {
        fixed (byte* srcBase = src)
        fixed (byte* dstBase = dst)
        {
            for (int y = 0; y < height; y++)
            {
                byte* sp = srcBase + (long)y * stride;
                byte* dp = dstBase + (long)y * stride;
                for (int x = 0; x < width; x++, sp += 4, dp += 4)
                {
                    byte b = sp[0], g = sp[1], r = sp[2], a = sp[3];
                    if (premultiplied)
                    {
                        if (a == 0)
                        {
                            dp[0] = 0;
                            dp[1] = 0;
                            dp[2] = 0;
                            dp[3] = 0;
                            continue;
                        }
                        if (a < 255) Unpremultiply(ref r, ref g, ref b, a);
                        byte v = ToOkLabValueByte(r, g, b);
                        if (a < 255) v = PremultiplyChannel(v, a);
                        dp[0] = v;
                        dp[1] = v;
                        dp[2] = v;
                        dp[3] = a;
                    }
                    else
                    {
                        byte v = ToOkLabValueByte(r, g, b);
                        dp[0] = v;
                        dp[1] = v;
                        dp[2] = v;
                        dp[3] = a;
                    }
                }
            }
        }
    }

    private static unsafe void ApplyMatrix(ReadOnlySpan<byte> src, Span<byte> dst, int width, int height, int stride, Matrix3x3 m, bool premultiplied)
    {
        fixed (byte* srcBase = src)
        fixed (byte* dstBase = dst)
        {
            for (int y = 0; y < height; y++)
            {
                byte* sp = srcBase + (long)y * stride;
                byte* dp = dstBase + (long)y * stride;
                for (int x = 0; x < width; x++, sp += 4, dp += 4)
                {
                    byte b = sp[0], g = sp[1], r = sp[2], a = sp[3];
                    if (premultiplied)
                    {
                        if (a == 0)
                        {
                            dp[0] = 0;
                            dp[1] = 0;
                            dp[2] = 0;
                            dp[3] = 0;
                            continue;
                        }
                        if (a < 255) Unpremultiply(ref r, ref g, ref b, a);
                        TransformMatrix(m, ref r, ref g, ref b);
                        if (a < 255)
                        {
                            r = PremultiplyChannel(r, a);
                            g = PremultiplyChannel(g, a);
                            b = PremultiplyChannel(b, a);
                        }
                        dp[0] = b;
                        dp[1] = g;
                        dp[2] = r;
                        dp[3] = a;
                    }
                    else
                    {
                        TransformMatrix(m, ref r, ref g, ref b);
                        dp[0] = b;
                        dp[1] = g;
                        dp[2] = r;
                        dp[3] = a;
                    }
                }
            }
        }
    }

    private static byte ToOkLabValueByte(byte r, byte g, byte b)
    {
        float lr = SrgbToLinear[r];
        float lg = SrgbToLinear[g];
        float lb = SrgbToLinear[b];
        float l = MathF.Cbrt(0.4122214708f * lr + 0.5363325363f * lg + 0.0514459929f * lb);
        float m = MathF.Cbrt(0.2119034982f * lr + 0.6806995451f * lg + 0.1073969566f * lb);
        float s = MathF.Cbrt(0.0883024619f * lr + 0.2817188376f * lg + 0.6299787005f * lb);
        float okL = Math.Clamp(0.2104542553f * l + 0.7936177850f * m - 0.0040720468f * s, 0f, 1f);
        return LinearToSrgbByte(okL * okL * okL);
    }

    private static void TransformMatrix(Matrix3x3 m, ref byte r, ref byte g, ref byte b)
    {
        float lr = SrgbToLinear[r];
        float lg = SrgbToLinear[g];
        float lb = SrgbToLinear[b];
        float outR = m.M00 * lr + m.M01 * lg + m.M02 * lb;
        float outG = m.M10 * lr + m.M11 * lg + m.M12 * lb;
        float outB = m.M20 * lr + m.M21 * lg + m.M22 * lb;
        r = LinearToSrgbByte(outR);
        g = LinearToSrgbByte(outG);
        b = LinearToSrgbByte(outB);
    }

    private static void Unpremultiply(ref byte r, ref byte g, ref byte b, byte a)
    {
        int half = a >> 1;
        r = (byte)Math.Min(255, (r * 255 + half) / a);
        g = (byte)Math.Min(255, (g * 255 + half) / a);
        b = (byte)Math.Min(255, (b * 255 + half) / a);
    }

    private static byte PremultiplyChannel(byte value, byte alpha) => (byte)((value * alpha + 127) / 255);

    private static byte LinearToSrgbByte(float linear)
    {
        if (linear <= 0f) return 0;
        if (linear >= 1f) return 255;
        if (linear <= SrgbLinearCutoff) return (byte)(linear * (12.92f * 255f) + 0.5f);
        int idx = (int)(linear * LinearLutSize + 0.5f);
        return LinearToSrgbLut[idx];
    }

    private static float[] MakeSrgbToLinear()
    {
        var table = new float[256];
        for (int i = 0; i < 256; i++)
        {
            double x = i / 255.0;
            table[i] = (float)(x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4));
        }
        return table;
    }

    private static byte[] MakeLinearToSrgb()
    {
        var table = new byte[LinearLutSize + 1];
        for (int i = 0; i <= LinearLutSize; i++)
        {
            double x = (double)i / LinearLutSize;
            double s = x <= SrgbLinearCutoff ? 12.92 * x : 1.055 * Math.Pow(x, 1.0 / 2.4) - 0.055;
            table[i] = (byte)Math.Clamp((int)Math.Round(s * 255.0), 0, 255);
        }
        return table;
    }

    private readonly record struct Matrix3x3(
        float M00, float M01, float M02,
        float M10, float M11, float M12,
        float M20, float M21, float M22);
}
