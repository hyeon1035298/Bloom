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
            Press(new Hold(editLayer!, OfMouse, e.GetPosition(homeGrid)) { Key = key, Block = mark.Box, Grab = e.GetPosition(mark.Box), Click = () => SelectPlate(key), Group = group });
        };
        Over(on, grip, () =>
        {
            var at = BoundsOf(group);
            if (at.IsEmpty) return at;
            var place = new Rect(at.X + (at.Width - grip.Width) / 2, Math.Max(0, at.Y - grip.Height / 2), grip.Width, grip.Height);
            if (panel is not null && OffBounds(mark) is var off && place.IntersectsWith(off))
            {
                const double gap = 6;
                place.X = off.Right + gap + grip.Width <= at.Right ? off.Right + gap : off.Left - gap - grip.Width;
            }
            return place;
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
        return tidyPage = HomeTidy.Of(page, fit);
    }

    private void Tidy()
    {
        if (homeGrid.Sheet is not { } sheet || TidyPage() is not { } next) return;
        EditStep(ChosenBlock?.Key, () => sheet.Keep(HomePlan.Of(next, sheet.Plan.Fit)));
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
        var near = HomeGroups.Neighbours(sheet.Active, block.Key).Where(group => group.All(k => sheet.Members(k).Count == 1 && Home.Of(k)?.In is null)
            && HomePlanGroups.Group(sheet.Plan, group, block.Key) is not null).ToList();
        if (near.Count == 0) return;
        string Names(string[] group) => string.Join(", ", group.Where(k => k != block.Key).Select(k => NameOf(KeysOf(k))));
        string title = Tr("옆 블록과 묶기", "Group with Neighbor");
        menu.Row(G.Link, title, () =>
        {
            CloseBlockMenu();
            if (near.Count == 1) GroupWith(near[0]);
            else Choose(title, [.. near.Select(group => new ActionItem
            {
                Title = Names(group), Glyph = G.Link, StayOpen = true, Run = () => GroupWith(group),
            })], BoxOf(block));
        }, near.Count == 1 ? Names(near[0]) : null, opens: near.Count > 1);

        void GroupWith(string[]? group)
        {
            CloseBlockMenu();
            string? id = group is null ? null : Guid.NewGuid().ToString("N");
            var home = id is not null ? HomePlanGroups.Group(sheet.Plan, group!, id)
                : HomePlanCut.Plates(sheet.Plan.Root!).FirstOrDefault(p => p.Keys.Contains(block.Key)).Id is { } old ? HomePlanGroups.Ungroup(sheet.Plan, old) : null;
            if (home is null) return;
            Edit(block.Keys, () =>
            {
                foreach (string k in group ?? keys)
                    foreach (var w in HomeLayers.Of(k))
                    {
                        w.Apart = true;
                        if (id is not null) w.Plate = sheet.Surface(block.Key);
                    }
                sheet.Keep(home);
            });
        }
    }

    private void Duplicate(HomeSheet sheet, HomeWidget original)
    {
        EditStep(original.Identity, () =>
        {
            var copy = Home.CopyOf(original);
            string key = copy.Identity;
            var fit = sheet.Plan.Fit with { At = (k, wide) => sheet.Fit.At(k == key ? original.Identity : k, wide) };
            if (sheet.Add(key, sheet.Plan, fit) is { } home) sheet.Keep(home);
            chosen = (key, false);
        });
        Refresh(true);
        BringChosen();
    }

    private void Separate(HomeSheet sheet, EditedBlock block, string part)
    {
        var home = sheet.Plan;
        var fit = FitForNew(sheet, part);
        if (block.Key == part)
        {
            var (rest, own) = (block.Keys.First(k => k != part), fit);
            home = home.Renamed(part, rest);
            fit = fit with { At = (k, wide) => k == rest ? sheet.Fit.At(part, wide) : own.At(k, wide) };
        }
        if (sheet.Add(part, home, fit) is not { } next) return;
        EditStep(part, () =>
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
