using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ui.Board;

/// Which hosted card bodies are live controls right now and which are drawn as their picture. Live costs a real control
/// tree per card in layout and input, so only cards the user can work with are live: none below MinZoom (too small to
/// press), none outside the view, none being dragged or resized (their ghost is drawn in the overlay), and at most
/// MaxLive, the ones nearest the middle of the view first.
internal static class BoardUiLivePolicy
{
    /// Below this zoom every hosted card is a picture.
    public const double MinZoom = 0.35;

    /// Most cards live at once.
    public const int MaxLive = 24;

    /// The ids among `hosted` (id, board bounds) that are live for the view `visible` (board units) at `zoom`; ids in
    /// `excluded` (dragged, reshaped) never are.
    public static HashSet<string> Pick(IReadOnlyList<(string Id, Rect Bounds)> hosted, Rect visible, double zoom, IReadOnlySet<string> excluded)
    {
        ArgumentNullException.ThrowIfNull(hosted);
        ArgumentNullException.ThrowIfNull(excluded);
        var live = new HashSet<string>(StringComparer.Ordinal);
        if (zoom < MinZoom || visible.IsEmpty || hosted.Count == 0) return live;
        var middle = new Point(visible.X + (visible.Width * 0.5), visible.Y + (visible.Height * 0.5));
        var seen = new List<(string Id, double Distance)>(hosted.Count);
        foreach (var (id, bounds) in hosted)
        {
            if (excluded.Contains(id) || bounds.IsEmpty || !visible.IntersectsWith(bounds)) continue;
            var centre = new Point(bounds.X + (bounds.Width * 0.5), bounds.Y + (bounds.Height * 0.5));
            seen.Add((id, (centre - middle).LengthSquared));
        }
        seen.Sort(static (a, b) =>
        {
            int c = a.Distance.CompareTo(b.Distance);
            return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
        });
        for (int i = 0; i < seen.Count && i < MaxLive; i++) live.Add(seen[i].Id);
        return live;
    }
}
