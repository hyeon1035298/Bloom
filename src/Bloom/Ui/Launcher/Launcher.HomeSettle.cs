using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Bloom.Ui;

/// How 홈 편집's changes go over into one another (HomeColumns.Glide.cs): a block let go of comes from where it
/// was held, over the others and on the plate it was lifted on, which fades; the rest move to their new places.
internal sealed partial class Launcher
{
    /// How long the plate takes to fade: most of it at the end, as the block has come off the others (MotionSpring).
    private const int SettleMs = 320, SettleLate = 5;

    /// The block that is on its way from where it was let go, over the others.
    private Grid? settling;

    /// Where what `h` holds is seen, in the columns' coordinates: the block itself, a part's picture (its block starts as
    /// far beside it as the one it is taken out of), a tile's block in the gap it is to fill.
    private Rect SeenHeld(Hold h) => h switch
    {
        { Tile: true } => homeGrid.PreviewBox(h.Key),
        { Part: { } part } when homeGrid.BlockOver(part) is { } from => new(h.At - (Vector)h.Grab - new Vector(part.TranslatePoint(default, from).X, 0), part.RenderSize),
        { Block: { } block } => new(h.At - (Vector)h.Grab + h.GroupOffset, block.RenderSize),
        _ => Rect.Empty,
    };

    /// Block `key` as drawn after it was let go: raised until it is where it belongs.
    private void Settle(string key)
    {
        if (!Motion.Moves || BlockOf(key) is not { } block || BoxOf(block) is not Grid box) return;
        var plate = Plate(default);
        box.Children.Insert(0, plate);
        Panel.SetZIndex(box, 1);
        settling = box;
        var fade = Motion.Paced(new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(SettleMs)) { EasingFunction = new PowerEase { Power = SettleLate, EasingMode = EasingMode.EaseIn } });
        fade.Completed += (_, _) =>
        {
            box.Children.Remove(plate);
            Panel.SetZIndex(box, 0);
            if (settling != box) return;
            settling = null;
            PlaceEdit();
        };
        plate.BeginAnimation(OpacityProperty, fade);
    }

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

    /// While an edge is under the mouse the blocks follow it at once.
    private void FollowEdge(bool on) => homeGrid.Follows = on;
}
