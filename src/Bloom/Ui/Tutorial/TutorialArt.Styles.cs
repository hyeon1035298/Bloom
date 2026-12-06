using System;
using System.Windows;
using System.Windows.Media;
using static Bloom.Ui.ArtKit;

namespace Bloom.Ui;

/// The two styles' pictures (화면 모양): the launcher made small over two soft colours, so its glass reads. 기본 is one
/// piece; 이슬 is the search capsule floating over its own panel, the chosen row filled with the accent.
internal sealed partial class TutorialArt
{
    private const double StyleWidth = 150, StyleRow = 20;

    /// The colours behind the glass: the accent at the left, a blue at the right.
    private void StyleGround()
    {
        Blob(new Point(w / 2 - 58, h / 2 - 6), 40, Fade(tone.Accent, .45));
        Blob(new Point(w / 2 + 62, h / 2 + 10), 44, Fade(tone.Blue, .38));
    }

    /// A pane of the glass: its shadow, a fill the colours show through and its hairline.
    private void Pane(Rect r, double radius, bool rim)
    {
        Lift(r, radius, tone.Shade);
        Box(r, radius, Fade(tone.Block, .78), tone.Line);
        if (!rim) return;
        // 이슬: a light along the top edge over a darker rim
        var edge = r;
        edge.Inflate(-.5, -.5);
        dc.DrawGeometry(null, P(Fade(tone.Text, .14), 1), Shape(edge, Math.Max(0, radius - .5)));
        dc.PushClip(Shape(r, radius));
        Bar(r.X + radius, r.Y + .5, r.Width - 2 * radius, 1, Fade(0xFFFAFAFAu, tone.Dark ? .28 : .9));
        dc.Pop();
    }

    /// A result row's icon and its words as bars, in `ink` on a filled row.
    private void RowBars(Rect row, double length, uint ink)
    {
        double cy = row.Top + row.Height / 2;
        Tile(new Rect(row.X + 10, cy - 6, 12, 12), 3.5, ink == 0 ? tone.Wash : Fade(ink, .3));
        Bar(row.X + 28, cy - 2, length, 4, ink == 0 ? tone.Stroke : Fade(ink, .8));
    }

    private void StyleDefault()
    {
        StyleGround();
        var r = new Rect(Math.Round((w - StyleWidth) / 2), Math.Round((h - 3 * StyleRow - 2) / 2), StyleWidth, 3 * StyleRow + 2);
        Pane(r, 9, rim: false);
        dc.PushClip(Shape(r, 9));
        Query(new Rect(r.X, r.Y, r.Width, StyleRow + 2), Tr("검색하거나 묻기", "Search or ask"), hint: true, size: 9.5);
        for (int i = 0; i < 2; i++)
        {
            var row = new Rect(r.X, r.Y + StyleRow + 2 + i * StyleRow, r.Width, StyleRow);
            Row(row, i == 0);
            RowBars(row, i == 0 ? 58 : 40, 0);
        }
        dc.Pop();
    }

    private void StyleDew()
    {
        StyleGround();
        const double gap = 6, panelHeight = 2 * StyleRow + 8;
        double top = Math.Round((h - (StyleRow + gap + panelHeight)) / 2), x = Math.Round((w - StyleWidth) / 2);
        var capsule = new Rect(x, top, StyleWidth, StyleRow);
        Pane(capsule, StyleRow / 2, rim: true);
        Query(new Rect(capsule.X + 2, capsule.Y, capsule.Width - 4, capsule.Height), Tr("검색하거나 묻기", "Search or ask"), hint: true, rule: false, size: 9.5);
        var panel = new Rect(x, capsule.Bottom + gap, StyleWidth, panelHeight);
        Pane(panel, 10, rim: true);
        for (int i = 0; i < 2; i++)
        {
            var row = new Rect(panel.X + 4, panel.Y + 4 + i * StyleRow, panel.Width - 8, StyleRow);
            if (i == 0) Tile(row, 6, tone.Accent);
            RowBars(row, i == 0 ? 58 : 40, i == 0 ? tone.AccentInk : 0);
        }
    }
}
