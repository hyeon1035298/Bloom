using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The accounts under the words of the quick AI's new conversation, side by side in cells of one width: the AI's mark and
/// the account's name, what is left as a number, what the number is of, and when it is renewed. A cell has no plane but
/// under the pointer and while the conversation is on its account.
internal static class AccountCells
{
    /// The room between two cells, and a cell's narrowest and widest: a longer name is cut.
    private const double Gap = 6, Least = 118, Widest = 172;

    private const double MarkSize = 16, NameText = 13, NameLine = 18, MarkGap = 7, Number = 26, Percent = 13, NumberAbove = 6, Words = 12, WordsLine = 17;

    private static readonly Thickness Pad = new(12, 10, 12, 9);

    public static FrameworkElement Of(IReadOnlyList<AccountLeft> accounts, Action<AccountLeft> pick)
    {
        var row = new UniformGrid { Rows = 1, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var account in accounts) row.Children.Add(Cell(account, () => pick(account)));
        return row;
    }

    /// Not a Tab stop: the keyboard stays with the field, whose Ctrl+Shift+M goes through the AIs.
    private static SmoothBorder Cell(AccountLeft account, Action pick)
    {
        var cell = account.Picks ? new InvokeBorder(pick) : new SmoothBorder();
        cell.Role = () => Radii.Block;
        cell.Padding = Pad;
        cell.Margin = new Thickness(Gap / 2, 0, Gap / 2, 0);
        cell.MinWidth = Least;
        cell.MaxWidth = Widest;
        cell.ToolTip = account.Says.Tip;
        cell.Child = Said(account);
        cell.Look = _ => Paint();
        AutomationProperties.SetName(cell, $"{account.Name} {account.Page.Main.Percent}% {account.Page.Counted}");
        if (account.Chosen)
        {
            AutomationProperties.SetItemStatus(cell, Tr("선택됨", "Selected"));
            SelectedTone.Set(cell.Child, true);
        }
        if (!account.Picks) return cell;
        cell.Cursor = Cursors.Hand;
        cell.MouseEnter += (_, _) => Paint();
        cell.MouseLeave += (_, _) => Paint();
        cell.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            pick();
        };
        return cell;

        void Paint() => cell.Background = account.Chosen ? Theme.P.SegOn
            : account.Picks && cell.IsMouseOver ? Theme.P.Hover : Brushes.Transparent;
    }

    private static StackPanel Said(AccountLeft account)
    {
        var limit = account.Page.Main;
        var head = new DockPanel();
        var mark = UsageParts.Mark(account.Says, MarkSize);
        mark.Margin = new Thickness(0, 0, MarkGap, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(mark);
        head.Children.Add(UsageParts.Words(account.Name, NameText, Theme.P.Text, NameLine));
        var ink = limit.NearlyGone ? Theme.P.Danger : account.Says.Stale ? Theme.P.TextDim : Theme.P.Text;
        var number = Figure.Of(limit.Percent, Number, ink, "%", Percent, unitInk: limit.NearlyGone ? ink : null);
        number.Margin = new Thickness(0, NumberAbove, 0, 2);
        var said = new StackPanel { Children = { head, number, UsageParts.Words(account.Page.Counted, Words, Theme.P.TextDim, WordsLine) } };
        if (account.Resets is { } resets) said.Children.Add(UsageParts.Words(resets, Words, Theme.P.TextFaint, WordsLine));
        return said;
    }
}
