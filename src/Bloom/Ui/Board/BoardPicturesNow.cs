using System;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The pictures for a drawing that cannot wait for a redraw (an exported frame, a board's cover): decoded now, on the
/// thread that draws.
internal sealed class BoardPicturesNow(BoardLodCache cache) : IBoardImageProvider
{
    public ImageSource? GetImage(string boardDir, string assetHash, string extension, int desiredPixelWidth, Action onDecoded) =>
        cache.GetImageNow(boardDir, assetHash, extension, desiredPixelWidth);
}
