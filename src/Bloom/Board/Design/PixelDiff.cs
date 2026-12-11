using System;
using System.Windows.Media;

namespace Bloom.Board.Design;

/// Summary metrics of a pixel-by-pixel A/B image comparison.
internal readonly record struct PixelDiffResult(int Width, int Height, int ChangedPixels, double ChangedPercent);

/// High-speed unsafe BGRA32 pixel difference generator for A/B compare cards.
/// Unchanged pixels (within `threshold` across all 4 channels) render dimmed; differing pixels render crisply in `highlightColor`.
internal static class PixelDiff
{
    /// Computes per-pixel differences between same-sized `bgraA` and `bgraB` into `diffOut`.
    public static PixelDiffResult ComputeDiff(
        ReadOnlySpan<byte> bgraA,
        ReadOnlySpan<byte> bgraB,
        Span<byte> diffOut,
        int width,
        int height,
        int stride,
        Color highlightColor,
        byte threshold = 4) =>
        ComputeDiff(bgraA, width, height, stride, bgraB, width, height, stride, diffOut, stride, highlightColor, threshold, premultiplied: false);

    /// Computes per-pixel differences across same or mismatched image sizes; out-of-bounds areas covered by one image
    /// are highlighted as changed, and `premultiplied` keeps output RGB <= alpha for WPF Pbgra32 surfaces.
    public static unsafe PixelDiffResult ComputeDiff(
        ReadOnlySpan<byte> bgraA,
        int widthA,
        int heightA,
        int strideA,
        ReadOnlySpan<byte> bgraB,
        int widthB,
        int heightB,
        int strideB,
        Span<byte> diffOut,
        int outStride,
        Color highlightColor,
        int threshold = 4,
        bool premultiplied = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(widthA);
        ArgumentOutOfRangeException.ThrowIfNegative(heightA);
        ArgumentOutOfRangeException.ThrowIfNegative(widthB);
        ArgumentOutOfRangeException.ThrowIfNegative(heightB);
        ArgumentOutOfRangeException.ThrowIfNegative(threshold);

        int width = Math.Max(widthA, widthB);
        int height = Math.Max(heightA, heightB);
        if (width == 0 || height == 0) return new PixelDiffResult(width, height, 0, 0.0);

        ValidateSource(bgraA, widthA, heightA, strideA, nameof(bgraA), nameof(strideA));
        ValidateSource(bgraB, widthB, heightB, strideB, nameof(bgraB), nameof(strideB));
        int outRowBytes = checked(width * 4);
        if (outStride < outRowBytes) throw new ArgumentOutOfRangeException(nameof(outStride), outStride, $"Stride must be at least {outRowBytes}.");
        long outRequired = (long)(height - 1) * outStride + outRowBytes;
        if (diffOut.Length < outRequired) throw new ArgumentException($"Output buffer length {diffOut.Length} is smaller than required {outRequired} bytes.", nameof(diffOut));

        byte hlA = highlightColor.A == 0 ? (byte)255 : highlightColor.A;
        byte hlB = premultiplied && hlA < 255 ? (byte)(highlightColor.B * hlA / 255) : highlightColor.B;
        byte hlG = premultiplied && hlA < 255 ? (byte)(highlightColor.G * hlA / 255) : highlightColor.G;
        byte hlR = premultiplied && hlA < 255 ? (byte)(highlightColor.R * hlA / 255) : highlightColor.R;
        int limit = threshold;
        int changed = 0;

        fixed (byte* baseA = bgraA)
        fixed (byte* baseB = bgraB)
        fixed (byte* baseOut = diffOut)
        {
            for (int y = 0; y < height; y++)
            {
                bool rowA = y < heightA;
                bool rowB = y < heightB;
                byte* pa = rowA && widthA > 0 ? baseA + (long)y * strideA : null;
                byte* pb = rowB && widthB > 0 ? baseB + (long)y * strideB : null;
                byte* pd = baseOut + (long)y * outStride;

                for (int x = 0; x < width; x++, pd += 4)
                {
                    bool inA = rowA && x < widthA;
                    bool inB = rowB && x < widthB;
                    if (!inA && !inB)
                    {
                        pd[0] = 0;
                        pd[1] = 0;
                        pd[2] = 0;
                        pd[3] = 0;
                        continue;
                    }
                    if (!inA || !inB)
                    {
                        changed++;
                        pd[0] = hlB;
                        pd[1] = hlG;
                        pd[2] = hlR;
                        pd[3] = hlA;
                        continue;
                    }

                    byte* pxA = pa + (long)x * 4;
                    byte* pxB = pb + (long)x * 4;
                    int db = Math.Abs(pxA[0] - pxB[0]);
                    int dg = Math.Abs(pxA[1] - pxB[1]);
                    int dr = Math.Abs(pxA[2] - pxB[2]);
                    int da = Math.Abs(pxA[3] - pxB[3]);

                    if (db > limit || dg > limit || dr > limit || da > limit)
                    {
                        changed++;
                        pd[0] = hlB;
                        pd[1] = hlG;
                        pd[2] = hlR;
                        pd[3] = hlA;
                    }
                    else
                    {
                        byte alpha = pxA[3];
                        byte r = pxA[2], g = pxA[1], b = pxA[0];
                        if (premultiplied && alpha > 0 && alpha < 255)
                        {
                            r = (byte)Math.Min(255, r * 255 / alpha);
                            g = (byte)Math.Min(255, g * 255 / alpha);
                            b = (byte)Math.Min(255, b * 255 / alpha);
                        }
                        byte luma = (byte)((r * 54 + g * 183 + b * 19) >> 8);
                        byte dimmed = (byte)(luma >> 2);
                        if (premultiplied && alpha < 255) dimmed = (byte)(dimmed * alpha / 255);
                        pd[0] = dimmed;
                        pd[1] = dimmed;
                        pd[2] = dimmed;
                        pd[3] = alpha;
                    }
                }
            }
        }

        long total = (long)width * height;
        double percent = changed * 100.0 / total;
        return new PixelDiffResult(width, height, changed, percent);
    }

    private static void ValidateSource(ReadOnlySpan<byte> buf, int width, int height, int stride, string bufName, string strideName)
    {
        if (width == 0 || height == 0) return;
        int rowBytes = checked(width * 4);
        if (stride < rowBytes) throw new ArgumentOutOfRangeException(strideName, stride, $"Stride must be at least {rowBytes}.");
        long required = (long)(height - 1) * stride + rowBytes;
        if (buf.Length < required) throw new ArgumentException($"Source buffer length {buf.Length} is smaller than required {required} bytes.", bufName);
    }
}
