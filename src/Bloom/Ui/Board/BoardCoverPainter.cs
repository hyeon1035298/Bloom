using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// A whole board as one small picture for the board list, drawn by the board's own painters. It runs on the thread that
/// makes the covers (BoardCovers), never on the UI's.
internal static class BoardCoverPainter
{
    public const int PixelWidth = 240, PixelHeight = 154;

    private const double Room = 14;

    /// A board of a few cards is not blown up past this.
    private const double MostScale = 0.6;

    public static BitmapSource Paint(BoardDoc doc, string boardDir, BoardCanvasColors colors)
    {
        Rect all = BoardUiState.ComputeContentBounds(doc);
        foreach (var point in doc.Strokes.SelectMany(s => s.Points)) all.Union(new Point(point.X, point.Y));
        bool nothing = all.IsEmpty || !double.IsFinite(all.X) || !double.IsFinite(all.Y) || !double.IsFinite(all.Width) || !double.IsFinite(all.Height);

        using var pictures = new BoardLodCache();
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(BoardPaintKit.Fill(colors.Ground), null, new Rect(0, 0, PixelWidth, PixelHeight));
            if (nothing) Dots(dc, colors);
            else
            {
                double scale = Math.Min(MostScale, Math.Min((PixelWidth - (Room * 2)) / all.Width, (PixelHeight - (Room * 2)) / all.Height));
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale,
                    (PixelWidth / 2.0) - ((all.X + (all.Width / 2)) * scale),
                    (PixelHeight / 2.0) - ((all.Y + (all.Height / 2)) * scale)));
                Scene(dc, doc, boardDir, new BoardPicturesNow(pictures), scale, colors, static () => { });
                dc.Pop();
            }
        }
        var bitmap = new RenderTargetBitmap(PixelWidth, PixelHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// A board with nothing on it is its dotted ground.
    private static void Dots(DrawingContext dc, BoardCanvasColors colors)
    {
        const double Step = 30, Radius = 1.7;
        var ink = BoardPaintKit.Fill(colors.DotGrid);
        for (double y = Step / 2; y < PixelHeight; y += Step)
            for (double x = Step / 2; x < PixelWidth; x += Step)
                dc.DrawEllipse(ink, null, new Point(x, y), Radius, Radius);
    }

    /// Everything on the board, in board units, for a caller that has set the transform. `redraw` runs when a picture that
    /// was not decoded yet is ready.
    public static void Scene(DrawingContext dc, BoardDoc doc, string boardDir, IBoardImageProvider pictures, double scale, BoardCanvasColors colors, Action redraw)
    {
        var cards = new BoardCardPainter();
        var markup = new BoardMarkupPainter();
        foreach (var frame in doc.Frames) Safe(() => markup.DrawFrame(dc, frame, doc, false, colors));
        foreach (var item in doc.Items.Where(i => i.DeletedAt is null).OrderBy(i => i.Z))
            Safe(() => cards.DrawCard(dc, item, doc, boardDir, pictures, scale, false, false, false, colors, redraw));
        var live = new HashSet<string>(doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Id), StringComparer.Ordinal);
        foreach (var link in doc.Links)
            if (live.Contains(link.FromId) && live.Contains(link.ToId)) Safe(() => markup.DrawLink(dc, link, doc, colors));
        foreach (var stroke in doc.Strokes) Safe(() => markup.DrawStroke(dc, stroke, doc, colors));
    }

    /// One thing that cannot be drawn is left out of the picture.
    private static void Safe(Action draw)
    {
        try
        {
            draw();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // the board itself logs what it cannot paint when it is opened
        }
    }
}
