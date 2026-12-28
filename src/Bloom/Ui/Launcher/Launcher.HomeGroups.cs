using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A group keeps its members: only the shared ground and what the hand moves change.
internal sealed partial class Launcher
{
    private string? plateKey;
    private IReadOnlyList<string>? ChosenPlate => plateKey is { } key && chosen == (key, false) &&
        homeGrid.Sheet?.Members(key) is { Count: > 1 } group ? group : null;

    private void SelectPlate(string key)
    {
        bool clear = plateKey == key;
        ChooseBlock(key);
        plateKey = clear ? null : key;
        PlaceEdit();
        editLayer?.Outline.Say(NameOf(ChosenKeys));
    }

    private string AtEdge(HomeSheet sheet, string key, HomeEdge edge)
    {
        if (ChosenPlate is not { } group) return key;
        // A group is a rectangle. The piece at its corner holds both of the outside seams.
        double Distance(string k)
        {
            var at = sheet.Box(k);
            double x = edge.HasFlag(HomeEdge.Side) ? -at.Right : edge.HasFlag(HomeEdge.Left) ? at.Left : 0;
            double y = edge.HasFlag(HomeEdge.Low) ? -at.Bottom : edge.HasFlag(HomeEdge.Top) ? at.Top : 0;
            return x + y;
        }
        return group.MinBy(Distance)!;
    }

    private Rect BoundsOf(IReadOnlyList<string> keys)
    {
        var bounds = Rect.Empty;
        foreach (string key in keys)
            if (marks.Find(m => m.Block.Key == key) is { } mark) bounds.Union(OutlineOf(mark.Box).At);
        return bounds;
    }

    // The grip moves the shared plate. Pressing within it still lifts just that block.
    private void Grip(BlockMark mark, Panel on)
    {
        string key = mark.Block.Key;
        if (homeGrid.Sheet?.Members(key) is not { Count: > 1 } group) return;
        var grip = new InvokeBorder(() => SelectPlate(key))
        {
            Width = 52,
            Height = 20,
            CornerRadius = Radii.Field,
            Cursor = Cursors.SizeAll,
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            Child = new Border
            {
                Width = 26,
                Height = 4,
                Background = Theme.P.TextDim,
                CornerRadius = new CornerRadius(2),
            },
            ToolTip = Tr("묶음 선택 (Shift+Enter)", "Select group (Shift+Enter)"),
        };
        AutomationProperties.SetName(grip, (string)grip.ToolTip);
        grip.TakeKeyboard();
        grip.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Press(editLayer!, key, mark.Box, e, () => SelectPlate(key));
            if (hold is { } h) h.Group = group;
        };
        Over(on, grip, () =>
        {
            var at = BoundsOf(group);
            if (at.IsEmpty) return at;
            return new Rect(at.X + at.Width / 2 - grip.Width / 2, Math.Max(0, at.Y - grip.Height / 2), 0, 0);
        });
    }

    private HomeSheet? tidySheet;
    private HomePage? tidyPage;

    private HomePage? TidyPage()
    {
        if (homeGrid.Sheet is not { } sheet) return null;
        if (ReferenceEquals(tidySheet, sheet)) return tidyPage;
        tidySheet = sheet;
        var page = sheet.Active;
        var fit = sheet.Fit.Editing(page);
        var tidy = HomeTidy.Of(page, fit);
        return tidyPage = tidy;
    }

    private void Tidy()
    {
        if (homeGrid.Sheet is not { } sheet || TidyPage() is not { } next) return;
        HomeHistory.Step(ChosenBlock?.Key, () => sheet.Keep(next));
        Refresh(true);
    }

    private void GroupChoices(HomeChoices menu, EditedBlock block, HomeSheet sheet)
    {
        var keys = sheet.Members(block.Key);
        if (keys.Count > 1)
        {
            menu.Row(G.Several, Tr("나누기", "Split"), () => GroupWith(null));
            return;
        }

        if (Home.Of(block.Key)?.In is not null) return;
        var near = HomeGroups.Neighbours(sheet.Active, block.Key).Where(k => sheet.Members(k).Count == 1 && Home.Of(k)?.In is null).ToList();
        if (near.Count == 0) return;
        string title = Tr("옆 블록과 묶기", "Group with Neighbor");
        menu.Row(G.Link, title, () =>
        {
            CloseBlockMenu();
            if (near.Count == 1) GroupWith(near[0]);
            else Choose(title, [.. near.Select(k => new ActionItem
            {
                Title = NameOf(KeysOf(k)), Glyph = G.Link, StayOpen = true, Run = () => GroupWith(k),
            })], BoxOf(block));
        }, near.Count == 1 ? Home.Name(near[0]) : null, opens: near.Count > 1);

        void GroupWith(string? neighbor)
        {
            CloseBlockMenu();
            Edit(block.Keys, () =>
            {
                string? id = neighbor is null ? null : Guid.NewGuid().ToString("N");
                foreach (string k in neighbor is null ? keys : keys.Concat(sheet.Members(neighbor)))
                    if (Home.Of(k) is { } w)
                    {
                        (w.Group, w.Apart) = (id, true);
                        if (id is not null) w.Plate = sheet.Surface(block.Key);
                    }
                Settings.Save();
            });
        }
    }

    private void Duplicate(HomeSheet sheet, HomeWidget original)
    {
        HomeHistory.Step(original.Identity, () =>
        {
            var copy = Home.CopyOf(original);
            string key = copy.Identity;
            var fit = sheet.Fit with { At = (k, wide) => sheet.Fit.At(k == key ? original.Identity : k, wide) };
            sheet.Keep(HomePlaces.Add(sheet.Active, key, fit));
            chosen = (key, false);
        });
        Refresh(true);
        BringChosen();
    }

    private void Separate(HomeSheet sheet, EditedBlock block, string part)
    {
        var page = sheet.Active;
        if (block.Key == part)
        {
            var rest = block.Keys.First(k => k != part);
            page = page with { Places = [.. page.Places.Select(p => p.Key == part ? p with { Key = rest } : p)] };
        }
        var next = HomePlaces.Add(page, part, FitForNew(sheet, part));
        HomeHistory.Step(part, () =>
        {
            Home.Of(part)!.Separate = true;
            sheet.Keep(next, separate: part);
        });
        chosen = (part, false);
        Refresh(true);
        BringChosen();
    }

    private void BlockContent(HomeChoices menu, HomeWidget widget)
    {
        if (widget.Key is not ("heading" or "picture" or "button")) return;
        menu.Row(G.Pen, widget.Key switch
        {
            "picture" => Tr("그림 고르기", "Choose a picture"),
            "heading" => Tr("제목", "Heading"),
            _ => Tr("고르기", "Choose"),
        }, () =>
        {
            CloseBlockMenu();
            Engine.ChangeContent(widget);
        }, widget.Key == "heading" ? widget.Heading : null, opens: true);
    }
}
