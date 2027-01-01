using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The tools stand over the end of the chosen plate, never over the first words of every block. With 홈 편집's panel out
/// (Launcher.HomePanel.cs) the plate keeps all it shows, and only what takes it off is on its corner.
internal sealed partial class Launcher
{
    private void MarkChosen(BlockMark mark, Panel on)
    {
        string key = mark.Block.Key;
        Grip(mark, on);
        if (panel is not null)
        {
            chosenPeriod = mark.Head is { Children: [_, var end, ..] } ? In<HeadChoice>(end) : null;
            OffCorner(mark, on);
            return;
        }
        if (key == UsageKey && !mark.Block.Folded) AccountTools(mark, on);
        bool small = mark.Box.ActualWidth < 170;
        chosenPeriod = mark.Head is { Children: [_, var element, ..] } ? In<HeadChoice>(element) : null;
        if (chosenPeriod is null && mark.Head is { Children.Count: > 1 } head)
        {
            var last = head.Children[1];
            headEnds.Add(last);
            last.Visibility = Visibility.Hidden;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        void Tool(char glyph, string label, Action click)
        {
            var icon = Theme.Glyph(glyph, 14, Theme.P.TextDim);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            var button = new InvokeBorder(click)
            {
                Width = 28,
                Height = 26,
                CornerRadius = Radii.Row,
                Child = icon,
                ToolTip = label,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            button.TakePointer(plane: true);
            button.TakeKeyboard();
            row.Children.Add(button);
        }
        if (!small) Tool(G.Palette, Tr("모양", "Style"), () => ShowBlockMenu(key));
        if (!small && mark.Block.Keys.Count == 1 && !mark.Block.Folded && homeGrid.Sheet is { } sheet
            && sheet.Members(key).Count == 1 && editedBlocks.Any(b => CanStack(b, key, sheet)))
            Tool(G.Page, Tr("여기에 겹치기", "Stack here"), () => PickLayer(mark.Block, sheet));
        Tool(G.Several, Tr("더보기", "More"), () => ShowBlockMenu(key));
        if (!small)
        {
            row.Children.Add(new Border { Width = 1, Height = 16, Background = Theme.P.Line, Margin = new Thickness(4, 0, 4, 0) });
            Tool(G.Minus, Tr("홈에서 빼기", "Remove from Home"), () => TakeOff(ChosenKeys));
        }
        var plate = new SmoothBorder
        {
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Control(34),
            Padding = new Thickness(3),
            Child = row,
        };
        plate.Lift(10, 3, 0.14);
        plate.MouseLeftButtonDown += (_, e) => e.Handled = true;
        var icons = mark.Head is null ? In<FavStrip>(mark.Box) : null;
        Over(on, plate, () =>
        {
            var at = BoxIn(mark.Box);
            if (at.IsEmpty) return at;
            double x = at.Right - plate.DesiredSize.Width - 9, y = at.Top + 8;
            if (icons is not null && BoxIn(icons) is { IsEmpty: false } area && icons.LastGap() is { IsEmpty: false } gap
                && x >= area.Left + gap.Left && x + plate.DesiredSize.Width <= area.Left + gap.Right && gap.Height >= plate.DesiredSize.Height)
                y = area.Top + gap.Top + (gap.Height - plate.DesiredSize.Height) / 2;
            if (chosenPeriod is { } period && BoxIn(period) is { IsEmpty: false } span && span.Right > x)
            {
                double before = span.Left - plate.DesiredSize.Width - 8;
                if (before > at.Left + 60) x = before;
                else y = span.Bottom + 4;
            }
            return new Rect(x, y, 0, 0);
        });
    }

    private const double OffSize = 24;

    private Rect OffBounds(BlockMark mark)
    {
        const double outside = 9;
        var at = ChosenOutline(mark).At;
        if (at.IsEmpty) return at;
        double right = EditRightLimit(at.Right + outside);
        return new Rect(right - OffSize, Math.Max(0, at.Top - outside), OffSize, OffSize);
    }

    /// The − that takes the chosen one off the home, round, on the outline's upper corner.
    private void OffCorner(BlockMark mark, Panel on)
    {
        var off = new InvokeBorder(() => TakeOff(ChosenKeys))
        {
            Width = OffSize,
            Height = OffSize,
            CornerRadius = new CornerRadius(OffSize / 2),
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            Child = Theme.Glyph(G.Minus, 11, Theme.P.Text),
            ToolTip = Tr("홈에서 빼기 (Delete)", "Remove from Home (Delete)"),
        };
        System.Windows.Automation.AutomationProperties.SetName(off, Tr("홈에서 빼기", "Remove from Home"));
        off.TakePointer();
        off.TakeKeyboard();
        off.Lift(10, 3, 0.3);
        Over(on, off, () => OffBounds(mark));
    }

    private SmoothBorder CountTool()
    {
        var count = HomeViews.Stepper(Home.Count(Home.Of(Home.MostUsedKey)!), Home.CountMin, Home.CountMax, n => Edit([Home.MostUsedKey], () => Home.SetCount(Home.MostUsedKey, n)),
            (Tr("보이는 앱 수", "Apps shown"), Tr("앱 줄이기", "Fewer apps"), Tr("앱 늘리기", "More apps")));
        count.MouseLeftButtonDown += (_, e) => e.Handled = true; // no block is held by it
        return count;
    }

    private static void WireTool(UIElement b, Action click)
    {
        bool pressed = false;
        b.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            pressed = true;
        };
        b.MouseLeave += (_, _) => pressed = false;
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (!pressed) return;
            pressed = false;
            click();
        };
    }

    private void AccountTools(BlockMark m, Panel on)
    {
        var accounts = AiUsage.Accounts;
        foreach (var account in accounts)
        {
            if (In<UsageCard>(m.Box, c => c.Tag is string id && id == account.Id) is not { } card) continue;
            if (HomeViews.ToolsOf(account, accounts, (() => Refresh(true), Engine.RenameAccount),
                (card.ToolRoom, items => Choose(account.Name, items, card))) is not { } bar) continue;
            bar.Background = Theme.P.Lifted;
            bar.MouseLeftButtonDown += (_, e) => e.Handled = true;
            Over(on, bar, () => BoxIn(card) is { IsEmpty: false } at ? card.ToolsAt(at, bar.DesiredSize) : Rect.Empty);
        }
    }
}
