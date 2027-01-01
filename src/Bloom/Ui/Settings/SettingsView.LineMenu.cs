using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;

namespace Bloom.Ui;

/// Lines whose click opens a menu of what can be done with them (an account, an API key).
internal sealed partial class SettingsView
{
    /// The menu opened last. It has the keys while it is open (HandleKey).
    private PopupMenu? lineMenu;

    /// Between two words at a line's end, and from the last one to the ›.
    private const double StateGap = 12;

    /// A line ending in the words of what it is now (`states`) and a ›; a click or Enter gives `open` that end to open the
    /// line's menu under. `lead`: its picture.
    private void MenuRow(string title, LineWords sub, FrameworkElement? lead, IReadOnlyList<string> states, Action<FrameworkElement> open, string filter)
    {
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (string state in states)
        {
            var words = Theme.T(state, AboutSize, Theme.P.TextDim, ellipsis: false);
            words.Margin = new Thickness(0, 0, StateGap, 0);
            end.Children.Add(words);
        }
        var chevron = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
        chevron.VerticalAlignment = VerticalAlignment.Center;
        end.Children.Add(chevron);
        if (Place(title, sub, () => Line(title, sub.Shown, end, lead: lead), () => open(end), null, filter) is not { } row) return;
        row.Cursor = Cursors.Hand;
        AutomationProperties.SetName(row, title);
        AutomationProperties.SetHelpText(row, string.Join(", ", states.Prepend(sub.Words).Where(w => w is { Length: > 0 })));
    }

    /// `items` under a line's `end`, `title` over them. The menu goes with its line when the page is built again.
    private void OpenMenu(List<ActionItem> items, FrameworkElement end, string? title = null)
    {
        lineMenu?.Close();
        var menu = lineMenu = new PopupMenu();
        end.Unloaded += Gone;
        menu.Open(items, end, title);

        void Gone(object sender, RoutedEventArgs e)
        {
            end.Unloaded -= Gone;
            menu.Close();
        }
    }
}
