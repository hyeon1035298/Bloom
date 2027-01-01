using System;
using System.Collections.Generic;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

internal sealed partial class WpfBoardSurface
{
    /// Only the picture remains while a removed card goes. It is already out of selection, hit testing and export.
    private sealed class CardFade(BoardItem? gone)
    {
        public readonly BoardItem? Gone = gone;
        public readonly DrawingGroup Picture = new();
        public readonly MotionTrack Track = new();
    }

    private readonly Dictionary<string, CardFade> fades = new(StringComparer.Ordinal);

    /// A batch can also change cards, or arrive when a later snapshot is already shown. Only an actual change
    /// of presence in the visible area counts. The retained drawings fade without repainting the whole board.
    public void RefreshCards(IReadOnlyList<BoardOp> ops)
    {
        var before = liveById;
        state.RefreshSnapshot();
        if (!Motion.Fades || !IsVisible || disposed) return;
        var visible = VisibleWorldBounds;
        foreach (var op in ops)
        {
            if (op.Kind is not (OpKind.UpsertItem or OpKind.DeleteItem)) continue;
            string id = op.TargetId;
            if (before.TryGetValue(id, out var old) == liveById.TryGetValue(id, out var now)) continue;
            if (!visible.IntersectsWith(ItemCullBounds((now ?? old)!))) continue;
            double from = old is null ? 0 : 1;
            if (fades.Remove(id, out var prior))
            {
                prior.Track.Stop();
                from = prior.Picture.Opacity;
            }
            var fade = fades[id] = new CardFade(old);
            fade.Track.Play(this, old is null ? Motion.QuickMs : Motion.ExitMs, t =>
                fade.Picture.Opacity = old is null ? from + (1 - from) * Motion.Out(t) : from * (1 - t), () =>
            {
                fades.Remove(id);
                Invalidate();
            }, fade: true);
        }
    }

    private void DrawFading(DrawingContext dc, CardFade fade, BoardItem item, double zoom)
    {
        using (var picture = fade.Picture.Open())
            DrawCardSafe(picture, item, state.Doc, state.BoardDir, lodCache, zoom, state.SelectedItemIds.Contains(item.Id),
                item.Id == hoveredItemId, item.Id == dropTargetCardId);
        dc.DrawDrawing(fade.Picture);
    }
}
