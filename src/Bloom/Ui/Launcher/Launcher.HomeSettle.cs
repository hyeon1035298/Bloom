using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// How 홈 편집's changes go over into one another (HomeColumns.Glide.cs): a block let go of comes from where it
/// was held, over the others; the rest move to their new places.
internal sealed partial class Launcher
{
    /// Where what `h` holds is seen, in the columns' coordinates: its picture, or
    /// a tile's block in the place it is to fill.
    private Rect SeenHeld(Hold h) => h switch
    {
        { Tile: true } => homeGrid.SlotOf([h.Key]),
        { Look: not null } => new(h.At - (Vector)h.Grab * SizeOf(h), new Size(h.LookSize.Width * SizeOf(h), h.LookSize.Height * SizeOf(h))),
        _ => Rect.Empty,
    };

    /// How much of its size what is held is drawn in now.
    private static double SizeOf(Hold h) => h.Small + h.Shrinks.After(h.Time - h.Since).Offset.X;

    /// The home is drawn anew, before that with the blocks `was`: those now drawn as one under another key (one left them, or
    /// came before them) are seen where they stood.
    private void KeepPlaces(List<EditedBlock> was)
    {
        foreach (var block in editedBlocks)
        {
            if (homeGrid.SeenAt(block.Key) is not null) continue;
            var from = was.Where(b => homeGrid.SeenAt(b.Key) is not null).MaxBy(b => b.Keys.Count(block.Keys.Contains));
            if (from is not null && from.Keys.Any(block.Keys.Contains)) homeGrid.ComeFrom(block.Key, homeGrid.SeenAt(from.Key)!.Value, first: true);
        }
    }

    /// How far the chosen block, or a part of it, has still to go from where it is seen.
    private Vector Ahead(FrameworkElement at) => homeGrid.Ahead(at);

    /// The view was scrolled on by `dy` at once: the blocks come after it, on their way with the rest.
    private void ComeAfter(double dy) => homeGrid.Scrolled(dy);
}
