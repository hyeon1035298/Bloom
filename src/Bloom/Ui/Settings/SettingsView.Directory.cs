using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Addons;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class SettingsView
{
    private const double EntryIcon = 30, EntryAction = 28, EntryPitch = 58;
    private string addonScope = "all";
    private string addonQuery = "";
    private TextBox? directoryBox;
    private AddonDirectory? directory;

    /// Keep the action and any result of the check above the grid. The scope is local to this view and never
    /// restricts the set being checked, the pages in the sidebar or a settings search.
    private void DirectoryStart()
    {
        var toolbar = new DockPanel();
        OnDensity(small => toolbar.Margin = new Thickness(Side, small ? 8 : FirstGap, Side, small ? 4 : 0));
        if (groupButton is { } check)
        {
            var button = ActionButton.Primary(check.text, G.Refresh, check.click, Theme.P);
            button.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(button, Dock.Right);
            toolbar.Children.Add(button);
            groupButton = null;
        }
        var scope = new Segmented(
            [("all", Tr("전체", "All")), ("running", AddonStatusText(new(AddonState.Running)).State), ("off", AddonStatusText(new(AddonState.Off)).State)],
            addonScope, form: SegmentedForm.Chips)
        { HorizontalAlignment = HorizontalAlignment.Left };
        scope.TakeKeyboard(arrows: true);
        scope.Picked += ChangeScope;
        DockPanel.SetDock(scope, Dock.Left);
        toolbar.Children.Add(scope);
        var field = DirectoryField(out var input);
        directoryBox = input;
        toolbar.Children.Add(field);
        stack.Children.Add(toolbar);
        GroupHead();
        directory = new AddonDirectory();
        stack.Children.Add(directory);
    }

    private void ChangeScope(string value)
    {
        if (addonScope == value) return;
        addonScope = value;
        shown = false;
        sel = 0;
        Build("");
    }

    private FrameworkElement DirectoryField(out TextBox input)
    {
        string caption = Tr("애드온 검색", "Find add-ons");
        var box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
            Foreground = Theme.P.Text,
            Background = System.Windows.Media.Brushes.Transparent,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Text = addonQuery,
            BorderThickness = default,
            Padding = default,
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        input = box;
        AutomationProperties.SetName(box, caption);
        var hint = Theme.Label(caption, 13, Theme.P.TextFaint, Theme.Medium, ellipsis: true);
        hint.IsHitTestVisible = false;
        void Hint() => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => Hint();
        Hint();
        var glyph = Theme.Glyph(G.Search, 13, Theme.P.TextFaint);
        glyph.Margin = new Thickness(0, 0, 9, 0);
        var field = new SmoothBorder
        {
            Child = new DockPanel { Children = { glyph, new Grid { Children = { hint, box } } } },
            Height = 32,
            MaxWidth = 256,
            Padding = new Thickness(9, 0, 8, 0),
            Margin = new Thickness(12, 0, 0, 0),
            Background = Theme.P.Tile,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Row,
            Cursor = Cursors.IBeam,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // Fill the spare room up to the design width, without taking it from the filter chips.
        var host = new Grid { Children = { field } };
        field.Width = 256;
        host.SizeChanged += (_, e) =>
        {
            field.HorizontalAlignment = e.NewSize.Width > 268 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            field.Width = Math.Clamp(e.NewSize.Width - 12, 0, 256);
        };
        field.MouseLeftButtonDown += (_, e) =>
        {
            if (e.Handled) return;
            box.Focus();
            e.Handled = true;
        };
        box.GotKeyboardFocus += (_, _) => field.BorderBrush = Theme.P.EdgeStrong;
        box.LostKeyboardFocus += (_, _) => field.BorderBrush = Theme.P.CardLine;
        box.Tag = (Func<Key, bool>)(key =>
        {
            if (key == Key.Escape && box.Text.Length > 0) box.Clear();
            else if (key == Key.Escape || key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) FocusFilter?.Invoke();
            else if (key is Key.Enter or Key.Down)
            {
                if (rows.Count > 0)
                {
                    FocusFilter?.Invoke();
                    SelectByKey(0);
                    if (key == Key.Enter) rows[0].toggle?.Invoke();
                }
            }
            else return false;
            return true;
        });
        return host;
    }

    private bool InScope(AddonStatus status) => addonScope switch
    {
        "running" => status.State == AddonState.Running,
        "off" => status.State == AddonState.Off,
        _ => true,
    };

    private void DirectoryEnd(IReadOnlyList<AddonView> views)
    {
        if (directory is not { } grid || directoryBox is not { } search) return;
        directory = null;
        directoryBox = null;
        var entries = grid.Children.Cast<StackPanel>().ToArray();
        var catalog = views.ToDictionary(v => v.Addon.Id, v => string.Join(' ', v.Name, v.About.Shown, v.About.Words, v.Addon.Id));
        var complete = rows.ToArray();
        var none = Theme.T(Tr("일치하는 애드온 없음", "No matching add-ons"), 13, Theme.P.TextOnFrame);
        none.Margin = new Thickness(0, 16, 0, 16);
        stack.Children.Add(none);
        var active = RunningStrip(views);
        if (active is not null) stack.Children.Add(active);
        // Reuse the controls and their real action closures. Rebuilding this page on each
        // edit would detach the live TextBox and interrupt a Korean IME composition.
        void Match(bool edited)
        {
            addonQuery = search.Text;
            string query = addonQuery.Trim();
            if (edited || query.Length > 0)
            {
                grid.Children.Clear();
                foreach (var panel in entries)
                    if (panel.Tag is string id && catalog[id].Contains(query, StringComparison.CurrentCultureIgnoreCase)) grid.Children.Add(panel);
                rows.Clear();
                foreach (var entry in complete)
                {
                    if (edited) entry.row.Selected = false;
                    if (entry.row.Parent is StackPanel panel && panel.Parent == grid) rows.Add(entry);
                }
            }
            if (edited)
            {
                shown = false;
                sel = 0;
                ScrollToTop();
            }
            none.Visibility = grid.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (active is not null) active.Visibility = query.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Match(false);
        SyncQuickAddon(views);
        search.TextChanged += (_, _) => { if (grid.Parent == stack) Match(true); };
    }

    private FrameworkElement? RunningStrip(IReadOnlyList<AddonView> views)
    {
        var running = views.Where(v => v.Status.State == AddonState.Running && !v.Addon.Fetch.Busy).ToList();
        if (running.Count == 0 || addonScope != "all") return null;
        string title = AddonStatusText(new(AddonState.Running)).State + "  " + running.Count;
        var icons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var entry in running.Take(3))
        {
            var mark = AddonIcon(entry.Addon, entry.Glyph, 20);
            mark.Margin = new Thickness(1, 0, 1, 0);
            icons.Children.Add(mark);
        }
        var seat = new SmoothBorder
        {
            Background = Theme.P.Tile,
            OuterLine = Theme.P.CardLine,
            Role = () => Radii.Row,
            Padding = new Thickness(2, 3, 2, 3),
            Child = icons,
            VerticalAlignment = VerticalAlignment.Center
        };
        var name = Theme.Label(title, 13, Theme.P.TextDim, Theme.Medium);
        name.Margin = new Thickness(10, 0, 10, 0);
        void Show() => ChangeScope("running");
        var action = new InvokeBorder(Show)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Height = 34,
            Margin = new Thickness(Side - 4, 8, 0, 0),
            Padding = new Thickness(4, 0, 10, 0),
            Cursor = Cursors.Hand,
            Role = () => Radii.Row,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { seat, name, Theme.Glyph(G.Right, 11, Theme.P.TextDim) } },
        };
        AutomationProperties.SetName(action, title);
        ButtonPress.On(action, over => action.Background = over ? Theme.P.Hover : System.Windows.Media.Brushes.Transparent).Click = Show;
        action.TakeKeyboard();
        return action;
    }

    /// A status notification can remove an entry from this scope or add a repair action to another entry.
    /// Never redirect the selected action to whichever add-on now occupies its index.
    private (string Id, string Title)? DirectorySelection()
    {
        if (Chosen && rows[sel].row.Parent is StackPanel { Parent: AddonDirectory, Tag: string id })
            return (id, rows[sel].title);
        return null;
    }

    private int DirectoryIndex((string Id, string Title) selection)
    {
        int at = rows.FindIndex(line => line.row.Parent is StackPanel { Parent: AddonDirectory, Tag: string id } &&
            id == selection.Id && line.title == selection.Title);
        if (at >= 0) return at;
        shown = false;
        return 0;
    }

    private static FrameworkElement AddonIcon(Addon addon, char glyph, double size) => AddonMark.For(addon.Id, glyph, size);

    /// Use the switch's real action and value, including the first-run consent path. A download, progress
    /// indicator or unavailable switch keeps its own presentation and automation semantics.
    private static FrameworkElement DirectoryAction(string title, (FrameworkElement Control, Action? Press) control)
    {
        if (control is not (Switch sw, { } press)) return control.Control;
        bool on = sw.On;
        var action = on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On");
        var button = new InvokeBorder(press)
        {
            Width = EntryAction,
            Height = EntryAction,
            CornerRadius = new CornerRadius(8),
            IsOn = () => sw.On,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Glyph(on ? G.Check : G.Add, 13, on ? Theme.P.MainInk : Theme.P.TextDim),
            ToolTip = action,
        };
        if (on) ButtonLook.Primary(button, Theme.P);
        else
        {
            ButtonLook.Quiet(button);
            button.BorderBrush = Theme.P.Line;
        }
        AutomationProperties.SetName(button, title);
        AutomationProperties.SetHelpText(button, action);
        button.TakePointer();
        button.TakeKeyboard();
        return button;
    }

    private Row AddonRow(Addon addon, string title, LineWords about, char glyph, AddonStatus status,
        (FrameworkElement Control, Action? Press) control)
    {
        var row = Blank(EntryPitch);
        OnDensity(small => row.MinHeight = small ? 52 : EntryPitch);
        row.Selectable = true;
        row.Cursor = Cursors.Hand;
        row.Padding = new Thickness(0, 4, 7, 4);
        row.Margin = new Thickness(-7, 0, -7, 0);
        row.Cells.ColumnDefinitions[0].Width = new GridLength(7);
        InvokeBorder? icon = null;
        icon = new InvokeBorder(() => OpenQuickAddon(addon, title, about, glyph, icon!))
        {
            Child = AddonIcon(addon, glyph, EntryIcon),
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(8),
        };
        AutomationProperties.SetName(icon, title + ", " + Tr("자세히", "Details"));
        AutomationProperties.SetAutomationId(icon, "addon-details-" + addon.Id);
        icon.TakeKeyboard();
        icon.TakePointer(plane: true);
        icon.Margin = new Thickness(0, 0, 12, 0);
        row.Add(icon, GridLength.Auto);

        var (state, next) = AddonSays(addon, status);
        bool running = status.State == AddonState.Running && !addon.Fetch.Busy;
        bool ordinary = !addon.Fetch.Busy && next is null && status.HostMessage is null &&
            (status.State == AddonState.Off || (running && status.Note == RunningNote.None));
        var name = Theme.Label(title, 14, Theme.P.Text, Theme.Medium, ellipsis: true);
        name.MinHeight = 20;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (running)
        {
            var line = new DockPanel { HorizontalAlignment = HorizontalAlignment.Left };
            var check = Theme.Glyph(G.Done, 11, Theme.P.TextFaint);
            check.Margin = new Thickness(5, 0, 0, 0);
            DockPanel.SetDock(check, Dock.Right);
            line.Children.Add(check);
            line.Children.Add(name);
            words.Children.Add(line);
        }
        else words.Children.Add(name);
        var secondary = ordinary && about.Shown is { Length: > 0 } brief ? brief : state;
        if (secondary.Length > 0)
        {
            var summary = Theme.Label(secondary, 13, Theme.P.TextOnFrame, ellipsis: true);
            summary.MinHeight = 20;
            words.Children.Add(summary);
        }
        if (!ordinary && (next is not null || status.HostMessage is not null))
        {
            var note = Theme.T(Hangul.KeepAll(next ?? status.HostMessage!), 12, Theme.P.TextDim);
            note.TextWrapping = TextWrapping.Wrap;
            note.LineHeight = 18;
            note.MaxHeight = 37;
            words.Children.Add(note);
        }
        row.Add(words, new GridLength(1, GridUnitType.Star));
        var end = DirectoryAction(title, control);
        end.Margin = new Thickness(12, 0, 0, 0);
        row.Add(end, GridLength.Auto);
        Yield(row, words, end, 116);

        string help = string.Join(Environment.NewLine, new[] { about.Words, state, next, status.HostMessage }.Where(s => !string.IsNullOrEmpty(s)));
        AutomationProperties.SetName(row, title);
        AutomationProperties.SetHelpText(row, help);
        row.ToolTip = help;
        if (AddonArt.For(addon.Id) is { } art) icon.ToolTip = new SmoothBorder
        {
            Background = Theme.P.Raised,
            CornerRadius = Radii.Raised,
            Child = art,
        };
        return row;
    }
}
