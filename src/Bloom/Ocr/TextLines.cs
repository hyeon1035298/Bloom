using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ocr;

/// The read boxes put together into visual lines: the detection model splits a line where its words are far apart
/// (Latin text often), and Bloom's callers want one OcrLine per line as Windows' OCR gives them.
internal static class TextLines
{
    /// Boxes further apart than this many times their height are in different columns (a menu beside a banner, the
    /// cells of a table): lines of their own. The gaps the detection model splits a line at are words' and are narrower.
    private const double ColumnGap = 2;

    /// Boxes, top to bottom by their middle, each joining the first row whose middle is within half the box's height of
    /// its own (that row's first box's middle); a row reads left to right and is cut into lines where two boxes are
    /// ColumnGap apart. Coordinates stay those of the boxes.
    public static List<OcrLine> Merge(IEnumerable<(PixelBox box, string text)> read)
    {
        var rows = new List<(double mid, List<(PixelBox box, string text)> items)>();
        foreach (var item in read.OrderBy(r => (r.box.Y0 + r.box.Y1) / 2.0))
        {
            double mid = (item.box.Y0 + item.box.Y1) / 2.0;
            int at = rows.FindIndex(l => Math.Abs(l.mid - mid) < item.box.Height / 2.0);
            if (at >= 0) rows[at].items.Add(item);
            else rows.Add((mid, new List<(PixelBox, string)> { item }));
        }
        var result = new List<OcrLine>(rows.Count);
        foreach (var (_, items) in rows)
        {
            items.Sort((a, b) => a.box.X0.CompareTo(b.box.X0));
            int from = 0;
            for (int i = 1; i <= items.Count; i++)
            {
                if (i < items.Count && items[i].box.X0 - items[i - 1].box.X1 <= ColumnGap * Math.Max(items[i].box.Height, items[i - 1].box.Height)) continue;
                result.Add(Line(items.GetRange(from, i - from)));
                from = i;
            }
        }
        return result;
    }

    private static OcrLine Line(List<(PixelBox box, string text)> items)
    {
        string text = items[0].text;
        for (int i = 1; i < items.Count; i++) text = Join(text, items[i].text);
        int x0 = items.Min(i => i.box.X0), y0 = items.Min(i => i.box.Y0);
        int x1 = items.Max(i => i.box.X1), y1 = items.Max(i => i.box.Y1);
        return new OcrLine(text, x0, y0, x1 - x0, y1 - y0);
    }

    /// Two pieces of one line: a space between them, none where either side is Chinese or Japanese (they use none).
    public static string Join(string left, string right)
    {
        left = left.TrimEnd();
        right = right.TrimStart();
        if (left.Length == 0) return right;
        if (right.Length == 0) return left;
        return Wide(left[^1]) || Wide(right[0]) ? left + right : left + " " + right;
    }

    /// Kana, CJK ideographs, full-width forms and CJK punctuation (as WinOcr's JoinCjk).
    public static bool Wide(char c) => c is >= '぀' and <= 'ヿ' or >= '㐀' and <= '鿿' or >= '＀' and <= '￯' or >= '　' and <= '〿';
}
