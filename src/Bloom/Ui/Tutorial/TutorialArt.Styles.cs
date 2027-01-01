using System;
using System.Windows;
using static Bloom.Ui.ArtKit;

namespace Bloom.Ui;

/// The styles' pictures (테마): the launcher made small over two soft colours, so its glass reads. Each looks the same
/// whichever style shows it: 기본 one sheet with a line under its search line, 글래스 a rounder, clearer frame with its rows
/// on a card.
internal sealed partial class TutorialArt
{
    private const double StyleWidth = 150, StyleRow = 20;

    /// The colours behind the glass: the accent at the left, a blue at the right.
    private void StyleGround()
    {
        Blob(new Point(w / 2 - 58, h / 2 - 6), 40, Fade(tone.Accent, .45));
        Blob(new Point(w / 2 + 62, h / 2 + 10), 44, Fade(tone.Blue, .38));
    }

    /// A pane of the glass: its shadow, a fill the colours show through and its hairline. `clear`: 글래스, where more of them
    /// comes through and a light lies along the top edge over a stronger rim.
    private void Pane(Rect r, double radius, bool clear)
    {
        Lift(r, radius, tone.Shade);
        Box(r, radius, Fade(tone.Block, clear ? .46 : .78), tone.Line);
        if (!clear) return;
        var edge = r;
        edge.Inflate(-.5, -.5);
        dc.DrawGeometry(null, P(Fade(tone.Text, .14), 1), Shape(edge, Math.Max(0, radius - .5)));
        dc.PushClip(Shape(r, radius));
        Bar(r.X + radius, r.Y + .5, r.Width - 2 * radius, 1, Fade(0xFFFAFAFAu, tone.Dark ? .28 : .9));
        dc.Pop();
    }

    /// A result row's icon and its words as a bar.
    private void RowBars(Rect row, double length)
    {
        double cy = row.Top + row.Height / 2;
        Tile(new Rect(row.X + 10, cy - 6, 12, 12), 3.5, tone.Wash);
        Bar(row.X + 28, cy - 2, length, 4, tone.Stroke);
    }

    private void StyleDefault()
    {
        StyleGround();
        var r = new Rect(Math.Round((w - StyleWidth) / 2), Math.Round((h - 3 * StyleRow - 2) / 2), StyleWidth, 3 * StyleRow + 2);
        Pane(r, 9, clear: false);
        dc.PushClip(Shape(r, 9));
        Query(new Rect(r.X, r.Y, r.Width, StyleRow + 2), Tr("검색하거나 묻기", "Search or ask"), hint: true, rule: false, size: 9.5);
        dc.DrawRectangle(B(tone.Line), null, new Rect(r.X, r.Y + StyleRow + 1, r.Width, 1));
        for (int i = 0; i < 2; i++)
        {
            var row = new Rect(r.X, r.Y + StyleRow + 2 + i * StyleRow, r.Width, StyleRow);
            Row(row, i == 0);
            RowBars(row, i == 0 ? 58 : 40);
        }
        dc.Pop();
    }

    private void StyleLiquid()
    {
        StyleGround();
        const double high = 66, radius = 12;
        var r = new Rect(Math.Round((w - StyleWidth) / 2), Math.Round((h - high) / 2), StyleWidth, high);
        Pane(r, radius, clear: true);
        var glass = Shape(r, radius);
        dc.PushClip(glass);
        dc.PushTransform(new System.Windows.Media.TranslateTransform(r.X, r.Y));
        Query(new Rect(5, 1, StyleWidth - 10, 22), Tr("검색하거나 묻기", "Search or ask"), hint: true, rule: false, size: 9.5);
        Bar(11, 29, 38, 4, tone.Soft);
        Bar(11, 39, 73, 4, tone.Stroke);
        Bar(11, 39, 51, 4, tone.Dark ? 0xFF3DE377u : 0xFF158354u);
        for (int i = 0; i < 3; i++) Bar(11 + 26 * i, 50, 19, 5, Fade(tone.Text, .6));
        int[] bars = [9, 18, 14, 25, 21, 26, 12, 20];
        for (int i = 0; i < bars.Length; i++) Tile(new Rect(94 + i * 6, 55 - bars[i], 4, bars[i]), 1.25, Fade(tone.Text, .75));
        dc.Pop();
        dc.Pop();
        dc.DrawGeometry(null, new System.Windows.Media.Pen(LiquidLight.Rim(tone.Dark), 1), glass);
    }

    private void StyleGlass()
    {
        StyleGround();
        const double corner = 14, inset = 5, line = StyleRow + 2;
        double tall = line + 2 * StyleRow + inset;
        var r = new Rect(Math.Round((w - StyleWidth) / 2), Math.Round((h - tall) / 2), StyleWidth, tall);
        Pane(r, corner, clear: true);
        var card = new Rect(r.X + inset, r.Y + line, r.Width - 2 * inset, 2 * StyleRow);
        Query(new Rect(card.X, r.Y, card.Width, line), Tr("검색하거나 묻기", "Search or ask"), hint: true, rule: false, size: 9.5);
        Box(card, corner - inset, tone.Card);
        for (int i = 0; i < 2; i++)
        {
            var row = new Rect(card.X, card.Y + i * StyleRow, card.Width, StyleRow);
            Row(row, i == 0);
            RowBars(row, i == 0 ? 58 : 40);
        }
    }
}
