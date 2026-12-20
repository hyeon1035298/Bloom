using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Search;
using Entry = Bloom.Ai.T3Catalog.Entry;

namespace Bloom.Ui;

internal sealed partial class T3ModelMenu
{
    private void PaintOptions()
    {
        foot.Children.Clear();
        options.Children.Clear();
        extra.Children.Clear();
        if (!Local && quick && T3Chats.IsDraft(thread))
        {
            string? key = project ?? chats.ProjectKey(thread);
            string name = chats.Projects.Find(p => p.Id == key)?.Title ?? Tr("폴더 없이", "No folder");
            var line = new DockPanel();
            var icon = Theme.Glyph(G.Folder, 13, Theme.P.TextDim);
            icon.Margin = new Thickness(4, 0, 8, 0);
            DockTo(line, icon, Dock.Left);
            DockTo(line, Theme.Glyph(folders ? G.Up : G.Down, 10, Theme.P.TextDim), Dock.Right);
            line.Children.Add(Label(name, 12));
            foot.Children.Add(Rule(Button(line, Tr("T3 프로젝트 선택", "Choose a T3 project") + " · " + name, () =>
            {
                folders = !folders;
                search.Clear();
                Paint();
                results.ScrollToTop();
                Keyboard.Focus(search);
            }, 37, folders)));
        }
        modelName.Text = "";
        caption.Text = folders ? Tr("T3 프로젝트 선택", "Choose a T3 project") : Tr("모델", "Model");
        if (folders)
        {
            if (rows.Count > 0 && chats.Projects.Find(p => p.Id == (string)rows[index].DataContext) is { } folder)
            {
                var name = Label(folder.Title);
                name.Margin = new Thickness(8, 5, 8, 5);
                options.Children.Add(name);
                var path = Label(folder.Root ?? "", 12, dim: true);
                path.Margin = new Thickness(8, 0, 8, 5);
                path.TextWrapping = TextWrapping.Wrap;
                options.Children.Add(path);
            }
            return;
        }
        if (shown.Count == 0) return;
        var entry = shown[index];
        modelName.Text = entry.Name.Replace("GPT-", "", StringComparison.Ordinal).Replace("Claude ", "", StringComparison.Ordinal).Replace('-', ' ');
        modelName.ToolTip = entry.Provider.Name + " · " + entry.Name;
        if (Local)
        {
            if (PaintLocalOptions(entry)) return;
        }
        else
        {
            var held = chats.OptionsFor(thread, entry.Id, project);
            string? Current(T3Option option) =>
                (chosen == entry.Id ? T3Wire.OptionValue(changes, option.Id) : null) ?? T3Wire.OptionValue(held, option.Id) ?? option.Default;
            var effort = T3Catalog.EffortOf(entry.Model);
            caption.Text = effort is not null ? Tr("생각 수준", "Thinking level") : Tr("모델", "Model");
            PaintT3Options(entry, effort, Current);
        }
        if (entry.Model.Options.Count == 0)
        {
            var label = Label(entry.Provider.Name, 12, dim: true);
            label.Margin = new Thickness(7, 5, 7, 5);
            options.Children.Add(label);
        }
    }

    private void PaintT3Options(Entry entry, T3Option? effort, Func<T3Option, string?> currentValue)
    {
        if (effort is not null) Choices(entry, effort, currentValue(effort));
        foreach (var option in entry.Model.Options)
        {
            if (option == effort || option.Values.Count == 0) continue;
            string? value = currentValue(option);
            if (option.Id == "serviceTier" && option.Values.Contains("priority") && option.Values.Contains("default"))
            {
                Toggle(foot, "Fast mode", value == "priority", () => Change(entry, option, value == "priority" ? "default" : "priority"));
                if (option.Values.Contains("ultrafast"))
                    Toggle(foot, "Ultrafast", value == "ultrafast", () => Change(entry, option, value == "ultrafast" ? "default" : "ultrafast"));
                continue;
            }
            if (option.Boolean && option.Values.Count == 2)
            {
                Toggle(option.Id == "ultracode" ? foot : extra, OptionName(option.Id), value == "true",
                    () => Change(entry, option, value == "true" ? "false" : "true"));
                continue;
            }
            if (option.Values.Count == 1)
            {
                var info = new StackPanel { Margin = new Thickness(12, 6, 9, 7) };
                info.Children.Add(Label(OptionName(option.Id), 11, dim: true));
                info.Children.Add(Label(OptionName(option.Values[0]), 13));
                extra.Children.Add(Rule(info));
                continue;
            }
            var title = Label(OptionName(option.Id), 11, dim: true);
            title.Margin = new Thickness(7, 8, 7, 4);
            options.Children.Add(title);
            Choices(entry, option, value);
        }
    }

    private void Choices(Entry entry, T3Option option, string? selected)
    {
        foreach (string value in option.Values)
            AddChoice(OptionName(value), selected == value, option.Default == value, () => Change(entry, option, value));
    }

    private void AddChoice(string name, bool selected, bool recommended, Action run)
    {
        var line = new DockPanel();
        if (selected) DockTo(line, Theme.Glyph(G.Check, 11, Theme.P.Text), Dock.Right);
        if (recommended)
        {
            var hint = Label(Tr("기본", "Default"), 11, dim: true);
            hint.Margin = new Thickness(4, 0, 4, 0);
            DockTo(line, hint, Dock.Right);
        }
        line.Children.Add(Label(name));
        options.Children.Add(Button(line, name, run));
    }

    private static void Toggle(StackPanel panel, string text, bool on, Action toggle)
    {
        var line = new DockPanel { Margin = new Thickness(5, 0, 5, 0) };
        var track = new Border
        {
            Width = 27,
            Height = 15,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(2),
            Background = on ? Theme.P.Accent : Theme.P.Track,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Border
            {
                CornerRadius = new CornerRadius(6),
                Width = 11,
                Height = 11,
                Background = on ? Theme.P.AccentInk : Theme.P.Text,
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            },
        };
        DockTo(line, track, Dock.Right);
        line.Children.Add(Label(text));
        var button = Button(line, text, toggle, 42);
        string state = on ? Tr("켜짐", "On") : Tr("꺼짐", "Off");
        string help = text == "Fast mode" ? Tr("빠름", "Fast") + " · " + state : state;
        System.Windows.Automation.AutomationProperties.SetHelpText(button, help);
        button.ToolTip = text + " · " + state;
        panel.Children.Add(Rule(button));
    }

    internal static string OptionName(string value) => value switch
    {
        "xhigh" => "Extra High",
        "fastMode" => "Fast mode",
        "cyberAccessProgram" => "Cyber Access",
        "serviceTier" => "Service Tier",
        _ => string.Join(" ", value.Split(['_', '-'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..])),
    };
}
