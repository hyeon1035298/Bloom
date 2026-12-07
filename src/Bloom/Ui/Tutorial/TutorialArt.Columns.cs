using System;
using System.Windows;
using static Bloom.Ui.ArtKit;

namespace Bloom.Ui;

/// 홈 나누기's pictures: the launcher with its home's blocks in one, two or three columns. Three columns need a wider
/// launcher (each at least HomeColumns.ColumnMin), so each picture's launcher is wider than the one before; the widest
/// stays clear of the tile's pick mark. The launcher is drawn in the style picked on 화면 모양 (이슬: the search capsule
/// over its own panel).
internal sealed partial class TutorialArt
{
    /// The pictures' size, and each count's launcher width in them.
    public const double ColumnsWidth = 178, ColumnsHeight = 180;
    private static readonly double[] ColumnsLauncher = [72, 96, 120];
    private const double ColumnsQuery = 20, ColumnsGap = 5, ColumnsLauncherHeight = 148;

    /// Each column's blocks as shares of its height: crossed from column to column so the columns read as columns.
    private static readonly double[][] ColumnsBlocks = [[.56, .44], [.4, .6], [.5, .5]];
    private static readonly double[][] ColumnsOneBlock = [[.3, .4, .3]];

    private void Columns(int count)
    {
        double width = ColumnsLauncher[count - 1];
        var r = new Rect(Math.Round((w - width) / 2), Math.Round((h - ColumnsLauncherHeight) / 2), width, ColumnsLauncherHeight);
        Rect body;
        if (UiStyle.Dew)
        {
            var capsule = new Rect(r.X, r.Y, r.Width, ColumnsQuery);
            Pane(capsule, ColumnsQuery / 2, rim: true);
            SearchLine(capsule, rule: false);
            body = new Rect(r.X, capsule.Bottom + 5, r.Width, r.Bottom - capsule.Bottom - 5);
            Pane(body, 9, rim: true);
        }
        else
        {
            Pane(r, 9, rim: false);
            SearchLine(new Rect(r.X, r.Y, r.Width, ColumnsQuery + 2), rule: true);
            body = new Rect(r.X, r.Y + ColumnsQuery + 2, r.Width, r.Height - ColumnsQuery - 2);
        }

        // the home's row of features, the first lit as the row lights its chosen one; as many as the width holds
        double x = body.X + 7, y = body.Y + 7;
        for (int i = 0; x + i * 13 + 8 <= body.Right - 7; i++)
            Tile(new Rect(x + i * 13, y, 8, 8), 2.5, i == 0 ? Fade(tone.Accent, .85) : tone.Wash);

        double top = y + 8 + 8, bottom = body.Bottom - 7, inner = body.Width - 14;
        double column = (inner - (count - 1) * ColumnsGap) / count;
        var shares = count == 1 ? ColumnsOneBlock : ColumnsBlocks;
        for (int c = 0; c < count; c++)
        {
            double cx = body.X + 7 + c * (column + ColumnsGap), by = top;
            var parts = shares[c];
            double room = bottom - top - (parts.Length - 1) * ColumnsGap;
            for (int b = 0; b < parts.Length; b++)
            {
                double height = b == parts.Length - 1 ? bottom - by : Math.Round(room * parts[b]);
                Block(new Rect(cx, by, column, height), c == 0 && b == 0);
                by += height + ColumnsGap;
            }
        }
    }

    /// The search line made small: the magnifier and a short bar where the words would be.
    private void SearchLine(Rect row, bool rule)
    {
        double cy = row.Top + row.Height / 2;
        Glass(row.X + 7, cy, 7);
        Bar(row.X + 18, cy - 1.5, Math.Min(34, row.Width - 30), 3, tone.Wash);
        if (rule) dc.DrawRectangle(B(tone.Line), null, new Rect(row.Left, row.Bottom - 1, row.Width, 1));
    }

    /// A home block: its title as a bar (in the accent for the first one) and, where it is tall enough, two lines.
    private void Block(Rect r, bool lit)
    {
        Tile(r, 4.5, tone.Wash);
        double line = r.Width - 12;
        Bar(r.X + 6, r.Y + 6, Math.Min(line * .6, 26), 3.5, lit ? tone.Accent : tone.Faint);
        if (r.Height < 28) return;
        Bar(r.X + 6, r.Y + 15, line * .9, 3, tone.Stroke);
        Bar(r.X + 6, r.Y + 22, line * .62, 3, tone.Stroke);
    }
}
