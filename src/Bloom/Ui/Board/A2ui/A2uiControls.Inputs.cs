using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.A2ui;

namespace Bloom.Ui.Board;

/// Inputs and buttons: Button, TextField, CheckBox, ChoicePicker (chips, one or several), Slider and DateTimeInput (a
/// box with a format check, no picker over the zoomed board). Each writes its own data path through the view; a box's
/// text goes after a pause or when it loses the focus, the others at once. The core's check messages show under each.
internal sealed partial class A2uiControls
{
    /// A button's height and its words' size.
    private const double ButtonHeight = 28, ButtonTextSize = 12;

    /// Positions a slider without steps has between its ends; one whose ends are whole numbers this close or closer
    /// steps by one.
    private const int SliderPositions = 100, WholeSliderRange = 200, MaxSliderSteps = 1000;

    private FrameworkElement Button(A2uiNode node)
    {
        string id = node.Id;
        string variant = Str(node, "variant") ?? "default";
        bool primary = variant == "primary", bare = variant == "borderless";
        Brush ink = primary ? Theme.P.AccentInk : bare ? Theme.P.TextDim : Theme.P.Text;
        var face = new InvokeBorder(() => view.Press(id))
        {
            MinHeight = ButtonHeight,
            Padding = new Thickness(11, 3, 11, 3),
            Role = () => Radii.Control(7, ButtonHeight),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (primary)
        {
            face.Background = Theme.P.Accent;
        }
        else if (bare)
        {
            face.Background = Brushes.Transparent;
            face.MouseEnter += (_, _) => face.Background = Theme.P.Hover;
            face.MouseLeave += (_, _) => face.Background = Brushes.Transparent;
        }
        else
        {
            ButtonLook.Apply(face);
        }
        if (node.Slots.TryGetValue("child", out var child))
        {
            var inside = Build(child);
            inside.HorizontalAlignment = HorizontalAlignment.Center;
            inside.VerticalAlignment = VerticalAlignment.Center;
            Tint(inside, ink, ButtonTextSize, primary ? Theme.Semi : Theme.Medium);
            face.Child = inside;
            if (child.Type == "Text" && Str(child, "text") is { Length: > 0 } words) AutomationProperties.SetName(face, words.Replace("**", "", StringComparison.Ordinal));
        }
        Pressable(face, () => view.Press(id));
        var button = new ButtonState(face, node.Action?.Kind == A2uiActionKind.SendToAgent) { Valid = node.Validation.IsValid };
        buttons.Add(button);
        SyncEnabled(button);
        OnUpdate(node, n =>
        {
            button.Valid = n.Validation.IsValid;
            SyncEnabled(button);
        });
        return face;
    }

    private FrameworkElement TextField(A2uiNode node)
    {
        string variant = Str(node, "variant") ?? "shortText";
        bool multi = variant == "longText";
        var caption = Caption(Str(node, "label"));
        var problem = Problem();
        var hint = Hint(Str(node, "placeholder"));
        string? checks = Problems(node);
        Control box;
        Func<string> read;
        Action<string> put;
        Action<Action> onChange;
        if (variant == "obscured")
        {
            var secret = new PasswordBox
            {
                FontFamily = Theme.Sans,
                FontSize = BodySize,
                Foreground = Theme.P.Text,
                CaretBrush = Theme.P.Accent,
                SelectionBrush = Theme.P.Selection,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Template = BarePasswordBox(),
                Password = Str(node, "value") ?? "",
                MaxLength = A2uiLimits.MaxStringLength,
            };
            (box, read, put) = (secret, () => secret.Password, t => secret.Password = t);
            onChange = changed => secret.PasswordChanged += (_, _) => changed();
        }
        else
        {
            var text = BoardPanelKit.TextInput(Str(node, "value") ?? "", multi);
            text.FontSize = BodySize;
            text.MaxLength = A2uiLimits.MaxStringLength;
            if (multi) text.MinHeight = 3 * BodySize * 1.35; // a few lines to start with; it grows with the text
            (box, read, put) = (text, () => text.Text, t => text.Text = t);
            onChange = changed => text.TextChanged += (_, _) => changed();
        }
        var entry = new A2uiTextEntry(node.Id, node.ValuePath, box, read, put) { ShowProblem = p => SetProblem(problem, p ?? checks) };
        Wire(entry, hint, multi, onChange);
        SetProblem(problem, checks);
        OnUpdate(node, n =>
        {
            SetCaption(caption, Str(n, "label"));
            hint.Text = Str(n, "placeholder") ?? "";
            checks = Problems(n);
            if (entry.Dirty) return; // what is being typed stays; it is written over the new data
            entry.Set(Str(n, "value") ?? "");
            SetProblem(problem, checks);
        });
        return Stack(caption, Field(box, multi, hint), problem);
    }

    private FrameworkElement DateTimeInput(A2uiNode node)
    {
        bool date = Bool(node, "enableDate"), time = Bool(node, "enableTime");
        string example = A2uiDateText.Example(date, time);
        var caption = Caption(Str(node, "label"));
        var problem = Problem();
        var hint = Hint(example);
        string? checks = Problems(node);
        string? min = Str(node, "min"), max = Str(node, "max");
        var text = BoardPanelKit.TextInput(Str(node, "value") ?? "", multiline: false);
        text.FontSize = BodySize;
        A2uiTextEntry? entry = null;
        entry = new A2uiTextEntry(node.Id, node.ValuePath, text, () => text.Text, t => text.Text = t)
        {
            ShowProblem = p => SetProblem(problem, p ?? checks),
            Normalize = typed =>
            {
                string? value = A2uiDateText.Normalize(typed, date, time);
                string? why = value is null ? Tr($"{example} 형식으로 입력하세요.", $"Use the format {example}.")
                    : A2uiDateText.Compare(value, min) < 0 ? Tr($"{min}부터 입력할 수 있습니다.", $"Enter {min} or later.")
                    : A2uiDateText.Compare(value, max) > 0 ? Tr($"{max}까지 입력할 수 있습니다.", $"Enter {max} or earlier.")
                    : null;
                if (why is null) return value;
                entry!.ShowProblem!(why);
                return null;
            },
        };
        Wire(entry, hint, multi: false, changed => text.TextChanged += (_, _) => changed());
        SetProblem(problem, checks);
        OnUpdate(node, n =>
        {
            SetCaption(caption, Str(n, "label"));
            checks = Problems(n);
            (min, max) = (Str(n, "min"), Str(n, "max"));
            if (entry.Dirty) return;
            entry.Set(Str(n, "value") ?? "");
            SetProblem(problem, checks);
        });
        return Stack(caption, Field(text, multi: false, hint), problem);
    }

    /// A box's typing goes to the view; the focus leaving it or Enter in a one-line box writes it now.
    private void Wire(A2uiTextEntry entry, TextBlock hint, bool multi, Action<Action> onChange)
    {
        texts[entry.NodeId] = entry;
        hint.Visibility = entry.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        onChange(() =>
        {
            hint.Visibility = entry.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            view.Typed(entry);
        });
        entry.Box.LostKeyboardFocus += (_, _) => view.Done(entry);
        if (!multi)
        {
            entry.Box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                view.Done(entry);
                e.Handled = true;
            };
        }
        if (entry.Path is null)
        {
            if (entry.Box is TextBox text) text.IsReadOnly = true;
            else entry.Box.IsEnabled = false;
        }
    }

    private FrameworkElement CheckBox(A2uiNode node)
    {
        var check = new A2uiCheckBox(kit.Icon("check")) { Label = Str(node, "label") ?? "" };
        check.Show(Bool(node, "value"));
        string? path = node.ValuePath;
        check.IsEnabled = path is not null;
        check.Toggled += on =>
        {
            if (path is null || !view.Write(path, JsonValue.Create(on))) check.Show(!on);
        };
        var problem = Problem();
        SetProblem(problem, Problems(node));
        OnUpdate(node, n =>
        {
            check.Label = Str(n, "label") ?? "";
            check.Show(Bool(n, "value"));
            SetProblem(problem, Problems(n));
        });
        return Stack(null, check, problem);
    }

    /// Chips, one or several on (mutuallyExclusive or multipleSelection); a press writes the picked values at once.
    private FrameworkElement ChoicePicker(A2uiNode node)
    {
        var caption = Caption(Str(node, "label"));
        var problem = Problem();
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, -6) };
        string? path = node.ValuePath;
        bool single = Str(node, "variant") != "multipleSelection";
        var picked = new List<string>();
        void Pick(string value)
        {
            if (path is null) return;
            List<string> next;
            if (single) next = [value];
            else if (picked.Contains(value)) next = [.. picked.Where(v => v != value)];
            else next = [.. picked, value];
            view.Write(path, new JsonArray(next.Select(v => (JsonNode)JsonValue.Create(v)).ToArray()));
        }
        void Show(A2uiNode n)
        {
            SetCaption(caption, Str(n, "label"));
            SetProblem(problem, Problems(n));
            picked.Clear();
            picked.AddRange((Array(n, "value") ?? []).Select(A2uiJson.ToText));
            chips.Children.Clear();
            foreach (var option in Array(n, "options") ?? [])
            {
                if (option is not JsonObject o || A2uiJson.AsString(o["value"]) is not { } value) continue;
                var chip = KeepPress(BoardPanelKit.ToggleChip(A2uiJson.ToText(o["label"]), picked.Contains(value), () => Pick(value)));
                chip.Margin = new Thickness(0, 0, 6, 6);
                chip.IsEnabled = path is not null;
                chips.Children.Add(chip);
            }
        }
        Show(node);
        OnUpdate(node, Show);
        return Stack(caption, chips, problem);
    }

    private FrameworkElement Slider(A2uiNode node)
    {
        double min = Num(node, "min") ?? 0, max = Num(node, "max") ?? 100;
        if (max <= min) max = min + 1;
        int steps = Num(node, "steps") is { } s && s >= 1 ? (int)Math.Min(s, MaxSliderSteps)
            : double.IsInteger(min) && double.IsInteger(max) && max - min <= WholeSliderRange ? (int)(max - min)
            : SliderPositions;
        double At(int i) => min + ((max - min) * i / steps);
        int Position(double? v) => (int)Math.Round((Math.Clamp(v ?? min, min, max) - min) / (max - min) * steps);
        var caption = Caption(Str(node, "label"));
        var problem = Problem();
        var slider = new LevelSlider(Position(Num(node, "value")), 0, steps, i => A2uiJson.NumberText(Math.Round(At(i), 4))) { HorizontalAlignment = HorizontalAlignment.Left };
        string? path = node.ValuePath;
        slider.IsEnabled = path is not null;
        int written = slider.Value;
        slider.Picked += i =>
        {
            if (i == written || path is null) return;
            written = i;
            view.Write(path, A2uiJson.Number(At(i)));
        };
        SetProblem(problem, Problems(node));
        OnUpdate(node, n =>
        {
            SetCaption(caption, Str(n, "label"));
            SetProblem(problem, Problems(n));
            if (slider.IsMouseCaptureWithin) return; // being dragged: the hand wins until it lets go
            int at = Position(Num(n, "value"));
            if (at != slider.Value) slider.Step(at - slider.Value);
            written = slider.Value;
        });
        return Stack(caption, slider, problem);
    }

    // ── pieces ──────────────────────────────────────────────────────────────────────────────────

    private static bool Bool(A2uiNode node, string key) => A2uiJson.KindOf(node.Props[key]) == JsonValueKind.True;

    private static StackPanel Stack(UIElement? top, UIElement middle, UIElement bottom)
    {
        var stack = new StackPanel();
        if (top is not null) stack.Children.Add(top);
        stack.Children.Add(middle);
        stack.Children.Add(bottom);
        return stack;
    }

    /// The faint words a box shows while it is empty.
    private static TextBlock Hint(string? text)
    {
        var hint = Theme.T(text ?? "", BodySize, Theme.P.TextFaint, Theme.Regular);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Top;
        return hint;
    }

    /// The sunken field round a box (as the board's panels draw theirs), its rim in the accent while the box has the
    /// focus; a press on the rim puts the caret in the box.
    private static SmoothBorder Field(Control box, bool multi, TextBlock hint)
    {
        var holder = new Grid();
        holder.Children.Add(hint);
        holder.Children.Add(box);
        var field = new SmoothBorder
        {
            Background = Theme.P.Well,
            BorderBrush = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            Role = () => multi ? Radii.Card(8) : Radii.Control(8),
            Padding = new Thickness(9, 5, 9, 6),
            Cursor = Cursors.IBeam,
            Child = holder,
        };
        field.MouseLeftButtonDown += (_, e) =>
        {
            if (!box.IsKeyboardFocusWithin)
            {
                box.Focus();
                Keyboard.Focus(box);
            }
            e.Handled = true;
        };
        box.GotKeyboardFocus += (_, _) => field.BorderBrush = Theme.P.Accent;
        box.LostKeyboardFocus += (_, _) => field.BorderBrush = Brushes.Transparent;
        return field;
    }

    private static ControlTemplate BarePasswordBox()
    {
        var template = new ControlTemplate(typeof(PasswordBox));
        var host = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden);
        host.SetValue(FrameworkElement.FocusVisualStyleProperty, null);
        template.VisualTree = host;
        return template;
    }
}
