using System;

namespace Bloom.Ocr;

/// The picture work the RapidOCR models need, done the way RapidOCR does it with OpenCV (none here): bilinear resizing
/// with OpenCV's pixel centres and fixed-point weights, cropping, and the models' input (planes of B, G, R, each
/// value mapped from 0..255 to -1..1). Pictures are BGRA, 4 bytes a pixel, rows without padding.
internal static class OcrPixels
{
    /// OpenCV's bilinear weights are whole numbers out of this (INTER_RESIZE_COEF_SCALE)...
    private const int WeightScale = 2048;

    /// ...so a pixel's sum is out of its square, rounded back by this shift.
    private const int WeightShift = 22;

    /// `src` (w x h) resized to dw x dh as cv2.resize(INTER_LINEAR) does; the same array when the size is the same.
    public static byte[] Resize(byte[] src, int w, int h, int dw, int dh)
    {
        if (dw == w && dh == h) return src;
        var (xs, xw) = Taps(w, dw);
        var (ys, yw) = Taps(h, dh);
        var dst = new byte[dw * dh * 4];
        var row0 = new int[dw * 3];
        var row1 = new int[dw * 3];
        for (int dy = 0; dy < dh; dy++)
        {
            Horizontal(src, w, ys[dy], xs, xw, row0);
            Horizontal(src, w, Math.Min(ys[dy] + 1, h - 1), xs, xw, row1);
            int b0 = yw[dy], b1 = WeightScale - b0;
            int o = dy * dw * 4;
            for (int x = 0; x < dw; x++)
            {
                for (int c = 0; c < 3; c++)
                {
                    long v = (long)b0 * row0[x * 3 + c] + (long)b1 * row1[x * 3 + c];
                    dst[o + x * 4 + c] = (byte)Math.Clamp((v + (1L << (WeightShift - 1))) >> WeightShift, 0, 255);
                }
                dst[o + x * 4 + 3] = 255;
            }
        }
        return dst;
    }

    /// For each destination column (or row): its first source one and that one's weight out of WeightScale (the next
    /// one gets the rest). OpenCV: the source position is (d + 0.5) * scale - 0.5, held to the picture.
    private static (int[] first, int[] weight) Taps(int size, int dsize)
    {
        var first = new int[dsize];
        var weight = new int[dsize];
        double scale = (double)size / dsize;
        for (int d = 0; d < dsize; d++)
        {
            float f = (float)((d + 0.5) * scale - 0.5);
            int s = (int)Math.Floor(f);
            f -= s;
            if (s < 0)
            {
                f = 0;
                s = 0;
            }
            if (s >= size - 1)
            {
                f = 0;
                s = size - 1;
            }
            first[d] = s;
            weight[d] = (int)Math.Round((1 - f) * WeightScale);
        }
        return (first, weight);
    }

    private static void Horizontal(byte[] src, int w, int y, int[] xs, int[] xw, int[] row)
    {
        int o = y * w * 4;
        for (int x = 0; x < xs.Length; x++)
        {
            int a = o + xs[x] * 4, b = o + Math.Min(xs[x] + 1, w - 1) * 4;
            int c0 = xw[x], c1 = WeightScale - c0;
            for (int c = 0; c < 3; c++) row[x * 3 + c] = src[a + c] * c0 + src[b + c] * c1;
        }
    }

    /// The pixels of `box` in `src` (w wide) as a picture of their own.
    public static byte[] Crop(byte[] src, int w, PixelBox box)
    {
        var dst = new byte[box.Width * box.Height * 4];
        for (int y = 0; y < box.Height; y++)
            Buffer.BlockCopy(src, ((box.Y0 + y) * w + box.X0) * 4, dst, y * box.Width * 4, box.Width * 4);
        return dst;
    }

    /// `src` (w x h) turned a quarter to the left, as numpy's rot90: an h x w picture.
    public static byte[] TurnLeft(byte[] src, int w, int h)
    {
        var dst = new byte[src.Length];
        for (int y = 0; y < w; y++)
            for (int x = 0; x < h; x++)
                Buffer.BlockCopy(src, (x * w + (w - 1 - y)) * 4, dst, (y * h + x) * 4, 4);
        return dst;
    }

    /// `src` (w x h) as the models take it, into `tensor` from `offset`: three planes (B, G, R) of `planeWidth` columns
    /// and h rows each, every value (v / 255 - 0.5) / 0.5. Columns past w are left as they are (zero: RapidOCR's padding).
    public static void Planes(byte[] src, int w, int h, float[] tensor, int offset, int planeWidth)
    {
        int plane = planeWidth * h;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int s = (y * w + x) * 4, d = offset + y * planeWidth + x;
                for (int c = 0; c < 3; c++) tensor[d + c * plane] = (src[s + c] * (1f / 255f) - 0.5f) / 0.5f;
            }
    }

    /// `src` (w x h) with `pad` black rows above and below (RapidOCR's letterbox for very wide or very low pictures).
    public static byte[] PadRows(byte[] src, int w, int h, int pad)
    {
        var dst = new byte[w * (h + 2 * pad) * 4];
        for (int i = 3; i < dst.Length; i += 4) dst[i] = 255;
        Buffer.BlockCopy(src, 0, dst, pad * w * 4, w * h * 4);
        return dst;
    }
}
