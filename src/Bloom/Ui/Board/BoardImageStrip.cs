using System;
using System.Collections.Generic;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The picture's main colours along the foot of its card: where each lies in board units, for the painter and for a press
/// on one.
internal static class BoardImageStrip
{
    /// The least the colours take of the card's height, and the most: a picture card is as tall as its title strip, its
    /// picture and its colours together, so where the title strip is left out they may have its height too.
    private const double Least = 24, Most = Least + BoardPlacement.CardHeader;

    private const double Above = 5, Below = 6, Side = 8, Gap = 4;

    /// A card with less room than this has none.
    private const double LeastBody = 56;

    private const int MostColours = 8;

    /// Where the colours lie on `card`, under its picture; null when it shows none.
    public static Rect? Of(BoardItem card, BoardDoc doc)
    {
        if (card.Image is not { PaletteHex.Count: > 0 } image) return null;
        Rect body = BoardCardFace.Body(card, doc);
        if (body.Height <= LeastBody) return null;
        double tall = Least;
        if (BoardCardFace.IsBare(card, doc) && image is { OriginalWidth: > 0, OriginalHeight: > 0 })
            tall = Math.Clamp(body.Height - (body.Width * image.OriginalHeight / image.OriginalWidth), Least, Most);
        return new Rect(body.X, body.Bottom - tall, body.Width, tall);
    }

    /// Each colour and its place in `strip`.
    public static IEnumerable<(string Hex, Rect Place)> Swatches(BoardImage image, Rect strip)
    {
        int count = Math.Min(image.PaletteHex.Count, MostColours);
        double width = (Math.Max(8, strip.Width - (Side * 2)) - (Gap * (count - 1))) / count;
        if (width <= 1) yield break;
        for (int i = 0; i < count; i++)
            yield return (image.PaletteHex[i], new Rect(strip.X + Side + (i * (width + Gap)), strip.Y + Above, width, strip.Height - Above - Below));
    }

    /// The colour of `card` under `at` (board units); null off the colours and on a turned card.
    public static string? HexAt(BoardItem card, BoardDoc doc, Point at)
    {
        if (card.Image is not { } image || card.Rotation % 360 != 0 || Of(card, doc) is not { } strip) return null;
        foreach (var (hex, place) in Swatches(image, strip))
            if (place.Contains(at)) return hex;
        return null;
    }
}
