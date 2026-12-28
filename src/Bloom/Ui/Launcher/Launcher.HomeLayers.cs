using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class Launcher
{
    private readonly DispatcherTimer overLayer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public void TurnLayer(string key)
    {
        if (Busy || Home.Of(key) is not { In: not null, Shown: false }) return;
        HomeHistory.Step(key, () => HomeLayers.Turn(key));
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

    private HomePage? StackPlace(HomeSheet sheet, string over, string under, out HomeFit shared)
    {
        var start = sheet.Active;
        shared = sheet.Fit;
        if (over == under || start[under] is null ||
            HomeMoves.Without(start.Tree, k => k == over || k == HomeSizing.Free) is not { } tree) return null;
        var tile = start[over] is null ? TileSection(over) : null;
        if (start[over] is null && tile is null) return null;
        shared = sheet.Stacked(over, under, tile);
        return start.Fill(shared.Editing(start), tree);
    }

    private void StackOn(HomeSheet sheet, string over, string under, HomePage? preview = null)
    {
        bool add = sheet.Active[over] is null;
        if ((preview ?? StackPlace(sheet, over, under, out _)) is not { } rest) return;
        HomeHistory.Step(over, () =>
        {
            if (add) Home.Set(over, true);
            HomeLayers.On(over, under);
            sheet.Keep(rest);
        });
        chosen = (over, false);
        Refresh(true);
    }

    private void SplitLayer(HomeSheet sheet, string key)
    {
        var members = HomeLayers.Of(key);
        if (members.FirstOrDefault(w => w.Identity != key) is not { } other) return;
        HomeHistory.Step(key, () =>
        {
            HomeLayers.Out(key);
            var page = sheet.Active;
            var fit = FitForNew(sheet, other.Identity);
            sheet.Keep(HomePlaces.Add(page, other.Identity, fit));
        });
        Refresh(true);
    }

    /// The centre is quiet until the hand has waited there. The key under it must not have changed.
    private static string? Under(Hold h)
    {
        if (h.Part is not null || h.Keys.Count != 1 || h.Group is { Count: > 1 } || h.AimFrame is not { } frame) return null;
        var targets = HomeAim.At(frame, h.At - h.Sheet.Origin, h.Key, ready: true);
        return targets is [{ Side: HomeSide.On, Path: var path }] && frame.At(path).Node is HomeTree.Block at ? at.Key : null;
    }

    private void WaitForLayer(Hold h)
    {
        string? key = Under(h);
        if (key is null || BlockOf(key) is not { Keys.Count: 1, Folded: false } || h.Sheet.Members(key).Count > 1) return;
        h.Above = key;
        overLayer.Start();
    }

    private void MarkLayer()
    {
        overLayer.Stop();
        if (hold is not { Lifted: true, Above: { } key } h || Under(h) != key || h.Thrown is not null || editLayer is null) return;
        if (StackPlace(h.Sheet, h.Key, key, out var shared) is not { } place) return;
        h.LayerAt = place;
        h.Layer = key;
        var word = EdgeWord(Tr("여기에 겹치기", "Stack here"), true);
        h.LayerWord = word;
        var point = homeGrid.TranslatePoint(h.At, list);
        Canvas.SetLeft(word, Math.Clamp(point.X + 24, 0, Math.Max(0, list.ActualWidth - word.DesiredSize.Width)));
        Canvas.SetTop(word, point.Y + 14);
        homeGrid.Preview(place, h.Key, layer: key, shared: shared);
    }

    private void LeaveLayer(Hold h)
    {
        overLayer.Stop();
        if (h.Layer is not null) homeGrid.Preview(h.Now, h.Key);
        if (h.LayerWord is not null) editLayer?.Held.Children.Remove(h.LayerWord);
        (h.Layer, h.Above, h.LayerWord, h.LayerAt) = (null, null, null, null);
    }
}
