using System;
using System.Collections.Generic;

namespace Bloom.Ocr;

/// Where the text is, from the detection model's map (DB, "differentiable binarization"): RapidOCR 3.10's DBPostProcess
/// with its defaults, but each region's box is the upright rectangle around it where RapidOCR takes OpenCV's turned
/// minimum-area one. Screen text is upright, so the two boxes are the same but for a pixel on slanted shapes, and no
/// OpenCV is needed: regions are found as 8-connected components (what findContours' outer borders enclose).
internal static class TextBoxes
{
    /// A map value above this is text (thresh).
    public const float Threshold = 0.3f;

    /// A region whose mean map value is under this is dropped (box_thresh).
    public const float BoxThreshold = 0.5f;

    /// How far a region is grown back out (unclip_ratio): the model marks text shrunk by about this much.
    public const double UnclipRatio = 1.6;

    /// A region whose shorter side is under this (map pixels) is noise (min_size); once grown, under this + 2.
    public const int MinSize = 3;

    /// A box of the picture this many pixels wide or high, or less, is dropped (filter_det_res).
    public const int MinSide = 3;

    /// At most this many regions are looked at (max_candidates).
    public const int MaxCandidates = 1000;

    /// The text boxes in a picture of `width` x `height` whose map (one probability per pixel, rows of `mapWidth`) the
    /// model drew at `mapWidth` x `mapHeight`.
    public static List<PixelBox> Find(ReadOnlySpan<float> map, int mapWidth, int mapHeight, int width, int height)
    {
        var boxes = new List<PixelBox>();
        int n = mapWidth * mapHeight;
        // the text pixels, dilated by a 2x2 square (use_dilation): a pixel is set when it, its left, upper or upper-left
        // neighbour is over the threshold (OpenCV's anchor for an even kernel)
        var mask = new bool[n];
        for (int y = 0; y < mapHeight; y++)
            for (int x = 0; x < mapWidth; x++)
            {
                int i = y * mapWidth + x;
                mask[i] = map[i] > Threshold || x > 0 && map[i - 1] > Threshold
                    || y > 0 && (map[i - mapWidth] > Threshold || x > 0 && map[i - mapWidth - 1] > Threshold);
            }

        var seen = new bool[n];
        var stack = new Stack<int>();
        int found = 0;
        for (int start = 0; start < n && found < MaxCandidates; start++)
        {
            if (!mask[start] || seen[start]) continue;
            found++;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % mapWidth, y = i / mapWidth;
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                y0 = Math.Min(y0, y);
                y1 = Math.Max(y1, y);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= mapWidth || ny >= mapHeight) continue;
                        int j = ny * mapWidth + nx;
                        if (!mask[j] || seen[j]) continue;
                        seen[j] = true;
                        stack.Push(j);
                    }
            }
            if (Box(map, mapWidth, mapHeight, width, height, x0, y0, x1, y1) is { } box) boxes.Add(box);
        }
        return boxes;
    }

    /// One region (its pixel centres span x0..x1, y0..y1 of the map) as a box of the picture, or null when it is dropped.
    private static PixelBox? Box(ReadOnlySpan<float> map, int mapWidth, int mapHeight, int width, int height, int x0, int y0, int x1, int y1)
    {
        int w = x1 - x0, h = y1 - y0;
        if (Math.Min(w, h) < MinSize) return null;
        // box_score_fast: the mean of the map over the box, its edges included
        double sum = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                sum += map[y * mapWidth + x];
        if (sum / ((w + 1) * (h + 1)) < BoxThreshold) return null;
        // unclip: grown by area * ratio / perimeter on every side (pyclipper's round offset, whose outline is this box
        // with rounded corners; its points are whole numbers)
        double d = (double)w * h * UnclipRatio / (2.0 * (w + h));
        double gx0 = Math.Round(x0 - d, MidpointRounding.AwayFromZero), gx1 = Math.Round(x1 + d, MidpointRounding.AwayFromZero);
        double gy0 = Math.Round(y0 - d, MidpointRounding.AwayFromZero), gy1 = Math.Round(y1 + d, MidpointRounding.AwayFromZero);
        if (Math.Min(gx1 - gx0, gy1 - gy0) < MinSize + 2) return null;
        // to the picture's pixels (numpy rounds halves to even, as Math.Round does), then inside it (clip_det_res)
        int px0 = Scale(gx0, mapWidth, width), px1 = Scale(gx1, mapWidth, width);
        int py0 = Scale(gy0, mapHeight, height), py1 = Scale(gy1, mapHeight, height);
        if (px1 - px0 <= MinSide || py1 - py0 <= MinSide) return null;
        return new PixelBox(px0, py0, px1, py1);
    }

    private static int Scale(double v, int from, int to) => (int)Math.Clamp(Math.Round(v / from * to), 0, to - 1);
}
