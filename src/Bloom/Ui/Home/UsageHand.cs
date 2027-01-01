using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The home's AI accounts by hand: a drag brings one to another place among those of its block, and two presses change its
/// name where that stands. `refresh` draws the home anew; `letGo`: nothing keeps it from that any more; `left`: a name is no
/// longer typed, and the keys go elsewhere again.
internal sealed class UsageHand(Action refresh, Action letGo, Action left)
{
    /// The least and the most room for a name that is typed, and how long it may get.
    private const double NameLeast = 120, NameMost = 240;
    private const int NameLong = 48;

    private UsageCard? pressed;
    private Point from; // where it was pressed, in its block
    private UsageGap? gap; // it is dragged
    private bool spent; // the press has done what it was for: its release turns no page
    private NameBox? name;
    private List<UsageCard>? drawn; // the cards of the drawing under way

    /// The home is not to be drawn anew: a card is pressed, or a name typed on it.
    public bool Busy => pressed is not null || Naming;

    public bool Naming => name is { IsVisible: true };

    public void Attach(UsageCard card)
    {
        drawn?.Add(card);
        if (!card.Says.Own) return;
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (Launcher.OnButton(e.OriginalSource as DependencyObject, card)) return;
            e.Handled = true;
            if (spent = e.ClickCount == 2) TypeName(card);
            else if (e.StylusDevice is null && card.CaptureMouse()) (pressed, from) = (card, e.GetPosition(BlockOf(card))); // a finger scrolls
        };
        card.MouseMove += (_, e) =>
        {
            if (pressed == card) Drag(card, e.GetPosition(BlockOf(card)) - from);
        };
        card.PreviewMouseLeftButtonUp += (_, e) =>
        {
            e.Handled = spent || gap is not null || pressed == card && !new Rect(card.RenderSize).Contains(e.GetPosition(card));
            spent = false;
            if (pressed == card) End(keep: true);
        };
        card.LostMouseCapture += (_, _) =>
        {
            if (pressed == card) End(keep: false);
        };
    }

    private static Placed BlockOf(UsageCard card) => (Placed)VisualTreeHelper.GetParent(card);

    private void Drag(UsageCard card, Vector by)
    {
        if (gap is null)
        {
            if (Math.Abs(by.X) < RowReorder.Threshold && Math.Abs(by.Y) < RowReorder.Threshold) return;
            UsageCard[] cards = [.. BlockOf(card).Children.OfType<UsageCard>().Where(c => c.Says.Own)];
            if (cards.Length < 2) return;
            gap = new UsageGap(cards, card);
        }
        gap.Follow(by);
    }

    /// The card is out of the hand. `keep`: it has the place it was brought to, else its own again.
    private void End(bool keep)
    {
        var (card, held) = (pressed!, gap);
        (pressed, gap) = (null, null);
        card.ReleaseMouseCapture();
        if (held is not null)
        {
            held.Release();
            var cards = held.Cards;
            if (keep && held.Moved)
            {
                HomeViews.Order(held.Was, held.Now);
                cards = Redrawn();
            }
            held.Land(cards);
        }
        letGo();
    }

    private List<UsageCard> Redrawn()
    {
        var cards = drawn = [];
        refresh();
        drawn = null;
        return cards.FindAll(c => c.IsVisible);
    }

    /// Enter or a press elsewhere keeps what is typed, and with nothing typed the account has its own name again.
    private void TypeName(UsageCard card)
    {
        card.Turn(-1); // the first press turned it
        if (AiAccounts.Find(card.Says.Id) is not { } account) return;
        var (block, at, line, was) = (BlockOf(card), BlockOf(card).RoomOf(card), card.NameLine, card.Says.Name);
        NameBox? field = null;
        name = field = new NameBox(was, NameLong, (keep, typed) =>
        {
            name = null;
            block.Take(field!);
            typed = typed.Trim();
            if (keep && typed != was)
            {
                HomeViews.Rename(account, typed);
                refresh();
            }
            left();
            letGo();
        })
        { Background = Theme.P.Lifted };
        AutomationProperties.SetName(field.Box, Tr("표시 이름", "Display Name"));
        double wide = Math.Clamp(line.To - line.From, NameLeast, NameMost), x = Math.Min(at.X + line.From, block.ActualWidth - wide);
        block.Put(field, Math.Max(0, x), at.Y + line.Middle - field.Height / 2, wide, field.Height);
    }
}
