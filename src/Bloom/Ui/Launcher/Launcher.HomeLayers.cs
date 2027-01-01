using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    public void TurnLayer(string key)
    {
        if (Busy || Home.Of(key) is not { In: not null, Shown: false }) return;
        EditStep(key, () => HomeLayers.Turn(key));
        if (HomeEditing) chosen = (key, false);
        Refresh(true);
    }

    private void LayerOptions(HomeChoices menu, EditedBlock block, HomeSheet sheet)
    {
        if (block.Keys.Count != 1 || block.Folded || sheet.Members(block.Key).Count > 1) return;
        string key = block.Key;
        var members = HomeLayers.Of(key);
        if (members.Count > 1)
        {
            foreach (var other in members.Where(w => w.Identity != key))
                menu.Row(G.Page, Home.Name(other.Identity), () =>
                {
                    CloseBlockMenu();
                    TurnLayer(other.Identity);
                });
            menu.Row(G.Several, Tr("따로 놓기", "Unstack"), () =>
            {
                CloseBlockMenu();
                SplitLayer(sheet, key);
            });
        }
        if (editedBlocks.Any(b => CanStack(b, key, sheet)))
            menu.Row(G.Page, Tr("여기에 겹치기", "Stack here"), () => PickLayer(block, sheet), opens: true);
    }

    private static bool CanStack(EditedBlock block, string key, HomeSheet sheet) =>
        block.Key != key && block.Keys.Count == 1 && !block.Folded && sheet.Members(block.Key).Count == 1;

    private void PickLayer(EditedBlock block, HomeSheet sheet)
    {
        string key = block.Key;
        var options = editedBlocks.Where(b => CanStack(b, key, sheet))
            .Select(b => new ActionItem
            {
                Title = Home.Name(b.Key),
                Glyph = G.Several,
                StayOpen = true,
                Run = () => StackOn(sheet, b.Key, key),
            }).ToList();
        if (options.Count == 0) return;
        CloseBlockMenu();
        Choose(Tr("여기에 겹치기", "Stack here"), options, BoxOf(block));
    }

    private HomePlan? StackPlace(HomeSheet sheet, string over, string under)
    {
        if (over == under || sheet.Plan.Root is not { } root || root.Find(under) is null) return null;
        bool on = root.Find(over) is not null;
        var tile = on ? null : TileSection(over);
        if (!on && tile is null) return null;
        var held = on ? HomePlanMoves.Lift(sheet.Plan, [over]) : sheet.Fresh(over, sheet.Plan, sheet.With(over, tile!)).Whole;
        return held?.Stack(under, sheet.Stacked(over, under, tile))?.Settle();
    }

    private void StackOn(HomeSheet sheet, string over, string under, HomePlan? home = null)
    {
        bool add = sheet.Plan.Root?.Find(over) is null;
        if ((home ?? StackPlace(sheet, over, under)) is not { } next) return;
        EditStep(over, () =>
        {
            if (add) Home.Set(over, true);
            HomeLayers.On(over, under);
            sheet.Keep(next.Renamed(under, over));
        });
        chosen = (over, false);
        Refresh(true);
    }

    /// The face that shows gets a place of its own under the others. Where none of them has anything to show it keeps the place, and
    /// theirs is under it.
    private void SplitLayer(HomeSheet sheet, string key)
    {
        string[] drawn = [.. sheet.Faces(key).Where(k => k != key)], all = [.. HomeLayers.Of(key).Select(w => w.Identity)];
        string[] others = [.. drawn, .. all.Except(drawn).Where(k => k != key)];
        if (others.Length == 0) return;
        var faces = others.Select(TileSection).OfType<Section>().ToArray();
        var alone = TileSection(key);
        var fit = sheet.Plan.Fit with
        {
            At = (k, wide) => k == key && alone is not null ? HomeBlockView.SpecOf(alone, wide)
                : k != others[0] || faces.Length == 0 ? sheet.Fit.At(k, wide)
                : faces.Select(face => HomeBlockView.SpecOf(face, wide, others.Length > 1)).Aggregate(HomeBlockView.Stack),
        };
        var home = drawn.Length > 0 ? HomePlanMoves.Unstack(sheet.Plan, key, key, others, fit.Usual(key), fit)
            : HomePlanMoves.Unstack(sheet.Plan, key, others[0], [key], fit.Usual(others[0]), fit);
        if (home is null) return;
        EditStep(key, () =>
        {
            HomeLayers.Out(key);
            sheet.Keep(home.Settle());
        });
        Refresh(true);
    }

    /// What the blocks can be with what is held on top of block `key`; null: it cannot go there.
    private HomeFit? OnTop(Hold h, string key)
    {
        if (h.Part is not null || h.Keys.Count != 1 || h.Group is { Count: > 1 } || BlockOf(key) is not { } on || !CanStack(on, h.Key, h.Sheet)) return null;
        if (h.Tile ? h.Section is null : BlockOf(h.Key) is not { Folded: false }) return null;
        return h.Sheet.Stacked(h.Key, key, h.Section);
    }

    /// What is held would go on top of block `key`; null: on none any more.
    private void MarkOver(Hold h, string? key)
    {
        h.Over = key;
        if (h.OverWord is { } word) editLayer?.Held.Children.Remove(word);
        h.OverWord = key is null || editLayer is null ? null : EdgeWord(Tr("여기에 겹치기", "Stack here"), true);
        if (key is not null) editLayer?.Lines.Come(slowly: false);
        PlaceLines();
    }
}
