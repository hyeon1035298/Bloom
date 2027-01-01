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
    private void OpenQuickAddon(Addon addon, string name, LineWords about, char glyph, InvokeBorder source)
    {
        if (!source.IsVisible) return;
        if (Window.GetWindow(this) is not SettingsWindow owner)
        {
            Go(AddonPageKey(addon.Id));
            return;
        }
        var sheet = new AddonSheet(addon.Id, name, source, owner.CloseQuickAddon);
        var status = addonStatuses.Of(addon, AddonHub.Offered);
        PopulateQuickAddon(owner, sheet, new(addon, name, about, glyph, status, (on, sw) => SetAddon(addon, on, sw), null));
        owner.PresentQuickAddon(sheet);
    }

    private void SyncQuickAddon(IReadOnlyList<AddonView> entries)
    {
        if (Window.GetWindow(this) is not SettingsWindow { QuickAddon: { } sheet } owner) return;
        var entry = entries.FirstOrDefault(v => v.Addon.Id == sheet.Id);
        if (entry is null) owner.CloseQuickAddon();
        else PopulateQuickAddon(owner, sheet, entry);
    }

    private void PopulateQuickAddon(SettingsWindow owner, AddonSheet sheet, AddonView entry)
    {
        var addon = entry.Addon;
        var fetch = addon.Fetch;
        var revision = (entry.Name, entry.Status, addon.Manifest, addon.On, fetch.Busy, fetch.Done, fetch.Failed);
        if (Equals(sheet.Revision, revision)) return;
        sheet.Revision = revision;
        var focus = sheet.IsKeyboardFocusWithin ? Keyboard.FocusedElement as FrameworkElement : null;
        var p = Theme.P;
        var head = new DockPanel { MinHeight = 82, Margin = new Thickness(18, 0, 0, 0) };
        var mark = AddonIcon(addon, entry.Glyph, 32);
        mark.Margin = new Thickness(0, 0, 14, 0);
        head.Children.Add(mark);
        var settings = AddonSheet.Icon(G.Settings, Tr("설정", "Settings"), () =>
        {
            owner.CloseQuickAddon();
            Go(AddonPageKey(addon.Id));
        });
        DockPanel.SetDock(settings, Dock.Right);
        head.Children.Add(settings);

        // Always use the same consent, download, recovery and toggle actions as the full page.
        var (control, press) = AddonControl(Settings.Current, addon, entry.Name, entry.Status, entry.Set);
        control.Margin = new Thickness(12, 0, 10, 0);
        if (control is Switch sw && press is not null)
        {
            TutorialParts.TabStop(sw, Radii.Row);
            TutorialParts.Keys(sw, press, enter: true);
        }
        DockPanel.SetDock(control, Dock.Right);
        head.Children.Add(control);
        var title = Theme.Label(entry.Name, 14, p.Text, Theme.Semi, ellipsis: true);
        var words = AddonWords(title, addon, entry.Status);
        words.Margin = new Thickness(0, 16, 0, 16);
        head.Children.Add(words);
        sheet.Header.Children.Clear();
        sheet.Header.Children.Add(head);

        var body = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
        if (entry.About.Words is { Length: > 0 } said)
        {
            var about = Theme.T(Hangul.KeepAll(said), 13, p.TextDim, ellipsis: false);
            about.TextWrapping = TextWrapping.Wrap;
            about.LineHeight = 20;
            body.Children.Add(about);
        }
        var options = new StackPanel();
        bool enabled = addon.On && !ToGet(addon) && !addon.Broken;
        if (enabled && !addon.User && addon.Schema is { } schema && addon.Values is { } values)
            QuickOptions(options, addon.Id, schema, values, History);
        if (options.Children.Count == 0 && AddonArt.For(addon.Id) is { } art) options.Children.Add(art);
        if (options.Children.Count != 0)
            body.Children.Add(new SmoothBorder
            {
                Child = options,
                CornerRadius = Radii.Row,
                Background = p.Tile,
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(14, 3, 14, 3),
            });
        var details = new Border { Child = body, BorderBrush = p.Rule, BorderThickness = new Thickness(0, 1, 0, 0) };
        sheet.SetBody(details, enabled && body.Children.Count > 0);
        if (focus is not null && !focus.IsKeyboardFocused && owner.IsActive)
        {
            var action = MatchingPart(sheet, focus.GetType(), AutomationProperties.GetName(focus));
            if (action?.Focus() != true) sheet.CloseButton.Focus();
        }
    }

    // Only independent presentation choices from installed schemas. Changing taskbar modes,
    // editing shortcuts, configuring automated actions and approvals stay on the full pages.
    internal static void QuickOptions(Panel panel, string id, AddonSchema schema, AddonValues values, SettingsHistory? history = null)
    {
        string[] keys = id switch
        {
            AddonProtocol.Id => ["pill.align", "taskbar.thisMonitor"],
            "alt-tab-per-monitor" => ["switcher.iconSize", "switcher.titles"],
            "memory-clean" => ["widget.icon", "widget.show"],
            "brightness" => ["taskbar.number"],
            "keep-awake" => ["awake.display"],
            "run-card" => ["card.arrange", "card.subtasks"],
            _ => [],
        };
        foreach (string key in keys)
        {
            if (schema[key] is not { } item) continue;
            if (key == "taskbar.thisMonitor" && (!TaskbarMode.Supported(schema) || values.TaskbarRoute != TaskbarMode.Route.Own)) continue;
            var easy = AddonEasy.Of(schema, key);
            if (easy?.When is { } when && !when(values)) continue;
            string name = easy?.Title ?? item.Split().Item1;
            // taken back on the add-on's page, where the line is too
            var at = new SettingsHistory.Place(id == AddonProtocol.Id ? "taskbar" : AddonPageKey(id), "", name);
            void Change(Action change)
            {
                if (history is null) change();
                else history.Change(at, change, alone: true);
            }
            FrameworkElement control;
            if (item.Type == "choice" && item.Options.Count is >= 2 and <= 4)
            {
                var options = item.Options.Select(o => (o.Value, Label: easy?.Option?.Invoke(o.Value)
                    ?? TaskbarMap.OptionLabel(key, o.Value) ?? OptionName(o.Name.Shown).name)).ToArray();
                var seg = new Segmented(options, values.Text(key));
                AutomationProperties.SetName(seg, name);
                seg.TakeKeyboard(arrows: true);
                seg.Picked += value =>
                {
                    Change(() => values.Set(key, value));
                    Settings.Save();
                };
                control = seg;
            }
            else if (item.Type == "bool")
            {
                var sw = Toggle(values.Bool(key), on => Change(() => values.Set(key, on)), out var flip);
                sw.Bind(name, flip);
                sw.Cursor = Cursors.Hand;
                ButtonPress.On(sw).Click = flip;
                TutorialParts.TabStop(sw, Radii.Row);
                TutorialParts.Keys(sw, flip, enter: true);
                control = sw;
            }
            else continue;
            var label = Theme.Label(name, 13, Theme.P.Text, Theme.Medium, ellipsis: false);
            label.VerticalAlignment = control.VerticalAlignment = VerticalAlignment.Center;
            control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            const double inner = 392;
            if (control.DesiredSize.Width > inner) continue;
            var line = new DockPanel { MinHeight = 48 };
            if (control.DesiredSize.Width + label.DesiredSize.Width + 16 <= inner)
            {
                DockPanel.SetDock(control, Dock.Right);
                line.Children.Add(control);
                line.Children.Add(label);
            }
            else
            {
                DockPanel.SetDock(label, Dock.Top);
                label.Margin = new Thickness(0, 9, 0, 6);
                label.TextWrapping = TextWrapping.Wrap;
                control.HorizontalAlignment = HorizontalAlignment.Left;
                control.Margin = new Thickness(0, 0, 0, 9);
                line.Children.Add(label);
                line.Children.Add(control);
            }
            if (panel.Children.Count > 0) panel.Children.Add(new Border { Height = 1, Background = Theme.P.Line });
            panel.Children.Add(line);
        }
    }
}
