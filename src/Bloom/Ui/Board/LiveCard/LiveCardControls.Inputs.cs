using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// The inputs, buttons and forms of a live card: Input, TextArea, CheckBoxGroup, RadioGroup (chips), Slider, DatePicker
/// (a box with a format check, no picker over the zoomed board), FormControl, Form, Button and Buttons. An input bound
/// to a $variable writes it through the session (SetBinding); an unbound one stores its value under its field name in
/// its form (SetField). A box's text goes after a pause or when it loses the focus, the others at once. A field's
/// rules are shown under it once it was written or its form's button was pressed.
internal sealed partial class LiveCardControls
{
    /// A button's height and its words' size.
    private const double ButtonHeight = 28, ButtonTextSize = 12;

    /// Space between buttons, between a form's fields, and above a form's buttons.
    private const double ButtonGap = 8, FieldGap = 12, FormButtonsGap = 14;

    /// Space between the rows of a list of check boxes (they carry their own padding).
    private const double CheckListGap = 2;

    /// A TextArea's lines when the program names none.
    private const int TextAreaRows = 3;

    /// Positions a slider without a step has between its ends; one whose ends are whole numbers this close or closer
    /// steps by one.
    private const int SliderPositions = 100, WholeSliderRange = 200, MaxSliderSteps = 1000;

    // ── forms ───────────────────────────────────────────────────────────────────────────────────

    private StackPanel Form(OpenUiNode node)
    {
        var panel = Column(Nodes(node, "fields"), FieldGap, null);
        foreach (var buttons in Nodes(node, "buttons"))
        {
            var part = Part(buttons);
            if (panel.Children.Count > 0) Below(part, FormButtonsGap);
            panel.Children.Add(part);
        }
        return panel;
    }

    /// A field with its label above and its hint under it.
    private StackPanel FormControl(OpenUiNode node)
    {
        var caption = Caption(Words(node, "label"));
        var hint = Theme.T("", CaptionSize, Theme.P.TextFaint, Theme.Regular, false);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 4, 0, 0);
        void Show(OpenUiNode n)
        {
            SetCaption(caption, Words(n, "label"));
            string about = Words(n, "hint");
            hint.Text = Hangul.KeepAll(about);
            hint.Visibility = about.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        Show(node);
        OnUpdate(node, Show);
        var stack = new StackPanel();
        stack.Children.Add(caption);
        foreach (var input in Nodes(node, "input")) stack.Children.Add(Part(input));
        stack.Children.Add(hint);
        return stack;
    }

    // ── text boxes ──────────────────────────────────────────────────────────────────────────────

    private StackPanel Input(OpenUiNode node) => TextBox(node, multi: false, rows: 1);

    private StackPanel TextArea(OpenUiNode node) => TextBox(node, multi: true, rows: Num(node, "rows") is { } r && r >= 1 ? (int)Math.Min(r, 20) : TextAreaRows);

    private StackPanel TextBox(OpenUiNode node, bool multi, int rows)
    {
        var current = node;
        var problem = Problem();
        var hint = Hint(Words(node, "placeholder"));
        Control box;
        Func<string> read;
        Action<string> put;
        Action<Action> onChange;
        if (!multi && Str(node, "type") == "password")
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
                Password = TextOf(FieldValue(node)),
                MaxLength = OpenUiLimits.MaxStringLength,
            };
            (box, read, put) = (secret, () => secret.Password, t => secret.Password = t);
            onChange = changed => secret.PasswordChanged += (_, _) => changed();
        }
        else
        {
            var text = BoardPanelKit.TextInput(TextOf(FieldValue(node)), multi);
            text.FontSize = BodySize;
            text.MaxLength = OpenUiLimits.MaxStringLength;
            if (multi) text.MinHeight = rows * BodySize * 1.35; // the lines asked for to start with; it grows with the text
            (box, read, put) = (text, () => text.Text, t => text.Text = t);
            onChange = changed => text.TextChanged += (_, _) => changed();
        }
        var entry = new LiveCardTextEntry(FieldKey(node), NamesOf(node), box, read, put)
        {
            ShowProblem = p => SetProblem(problem, p ?? ProblemOf(current)),
            Write = HasPlace(node) ? t => Store(current, OpenUiValue.Str(t)) : null,
        };
        Wire(entry, hint, multi, onChange);
        SetProblem(problem, ProblemOf(node));
        OnUpdate(node, n =>
        {
            current = n;
            hint.Text = Words(n, "placeholder");
            if (entry.Dirty) return; // what is being typed stays; it is written over the new state
            entry.Set(TextOf(FieldValue(n)));
            SetProblem(problem, ProblemOf(n));
        });
        return Stack(null, Field(box, multi, hint), problem);
    }

    private StackPanel DatePicker(OpenUiNode node)
    {
        var current = node;
        string example = LiveCardDateText.Example(date: true, time: false);
        var problem = Problem();
        var hint = Hint(example);
        var text = BoardPanelKit.TextInput(TextOf(FieldValue(node)), multiline: false);
        text.FontSize = BodySize;
        LiveCardTextEntry? entry = null;
        entry = new LiveCardTextEntry(FieldKey(node), NamesOf(node), text, () => text.Text, t => text.Text = t)
        {
            ShowProblem = p => SetProblem(problem, p ?? ProblemOf(current)),
            Write = HasPlace(node) ? t => Store(current, OpenUiValue.Str(t)) : null,
            Normalize = typed =>
            {
                if (LiveCardDateText.Normalize(typed, date: true, time: false) is { } value) return value;
                entry!.ShowProblem!(Tr($"{example} 형식으로 입력하세요.", $"Use the format {example}."));
                return null;
            },
        };
        Wire(entry, hint, multi: false, changed => text.TextChanged += (_, _) => changed());
        SetProblem(problem, ProblemOf(node));
        OnUpdate(node, n =>
        {
            current = n;
            if (entry.Dirty) return;
            entry.Set(TextOf(FieldValue(n)));
            SetProblem(problem, ProblemOf(n));
        });
        return Stack(null, Field(text, multi: false, hint), problem);
    }

    /// A box's typing goes to the view; the focus leaving it or Enter in a one-line box writes it now.
    private void Wire(LiveCardTextEntry entry, TextBlock hint, bool multi, Action<Action> onChange)
    {
        texts.Add(entry);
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
        if (entry.Write is null)
        {
            if (entry.Box is TextBox text) text.IsReadOnly = true;
            else entry.Box.IsEnabled = false;
        }
    }

    // ── choices ─────────────────────────────────────────────────────────────────────────────────

    /// One check box per item; a press writes the group's whole map of item to on or off at once.
    private StackPanel CheckBoxGroup(OpenUiNode node)
    {
        var current = node;
        var problem = Problem();
        var list = new StackPanel();
        var boxes = new List<LiveCardCheckBox>();
        var items = Items(node, "CheckBoxItem");
        for (int i = 0; i < items.Count; i++)
        {
            var check = new LiveCardCheckBox { IsEnabled = HasPlace(node) };
            if (i > 0) check.Margin = new Thickness(check.Margin.Left, CheckListGap, check.Margin.Right, 0);
            int at = i;
            check.Toggled += on =>
            {
                if (Items(current, "CheckBoxItem").ElementAtOrDefault(at) is not { } item || Words(item, "name") is not { Length: > 0 } name) return;
                var map = new OrderedDictionary<string, OpenUiValue>(Checked(current), StringComparer.Ordinal) { [name] = OpenUiValue.Bool(on) };
                if (!Store(current, OpenUiValue.Object(map))) check.Show(!on);
            };
            boxes.Add(check);
            list.Children.Add(check);
        }
        void Show(OpenUiNode n)
        {
            current = n;
            var on = Checked(n);
            var shown = Items(n, "CheckBoxItem");
            for (int i = 0; i < boxes.Count && i < shown.Count; i++)
            {
                boxes[i].Label = Words(shown[i], "label");
                boxes[i].Description = Words(shown[i], "description");
                boxes[i].Show(on.TryGetValue(Words(shown[i], "name"), out var v) && v.Kind == OpenUiValueKind.Boolean && v.Boolean);
            }
            SetProblem(problem, ProblemOf(n));
        }
        Show(node);
        OnUpdate(node, Show);
        return Stack(null, list, problem);
    }

    /// A group's map of item name to on or off: what is stored (or bound), else each item's defaultChecked.
    private OrderedDictionary<string, OpenUiValue> Checked(OpenUiNode node)
    {
        var map = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        var value = FieldValue(node);
        if (value.Kind == OpenUiValueKind.Object)
        {
            foreach (var (key, on) in value.Fields) map[key] = on;
            return map;
        }
        foreach (var item in Items(node, "CheckBoxItem"))
            if (Words(item, "name") is { Length: > 0 } name) map[name] = OpenUiValue.Bool(Bool(item, "defaultChecked"));
        return map;
    }

    /// Chips, one on at a time; a press writes the picked value at once.
    private StackPanel RadioGroup(OpenUiNode node)
    {
        var current = node;
        var problem = Problem();
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, -6) };
        void Show(OpenUiNode n)
        {
            current = n;
            SetProblem(problem, ProblemOf(n));
            string picked = TextOf(FieldValue(n));
            chips.Children.Clear();
            foreach (var item in Items(n, "RadioItem"))
            {
                string value = Words(item, "value"), label = Words(item, "label");
                var chip = KeepPress(BoardPanelKit.ToggleChip(Hangul.KeepAll(label), value == picked, () => Store(current, OpenUiValue.Str(value))));
                chip.Margin = new Thickness(0, 0, 6, 6);
                chip.IsEnabled = HasPlace(n);
                AutomationProperties.SetName(chip, label);
                if (Words(item, "description") is { Length: > 0 } about) chip.ToolTip = about;
                chips.Children.Add(chip);
            }
        }
        Show(node);
        OnUpdate(node, Show);
        return Stack(null, chips, problem);
    }

    /// A slider over min to max in the program's steps; its value is a list whose first number is the position.
    private StackPanel Slider(OpenUiNode node)
    {
        var current = node;
        double min = Num(node, "min") ?? 0, max = Num(node, "max") ?? 100;
        if (max <= min) max = min + 1;
        double? step = Num(node, "step") is { } s && s > 0 ? s : Str(node, "variant") == "discrete" ? 1 : null;
        int steps = step is { } every ? (int)Math.Clamp(Math.Round((max - min) / every), 1, MaxSliderSteps)
            : double.IsInteger(min) && double.IsInteger(max) && max - min <= WholeSliderRange ? (int)(max - min)
            : SliderPositions;
        double At(int i) => min + ((max - min) * i / steps);
        int Position(double? v) => (int)Math.Round((Math.Clamp(v ?? min, min, max) - min) / (max - min) * steps);
        var caption = Caption(Words(node, "label"));
        var problem = Problem();
        var slider = new LevelSlider(Position(First(FieldValue(node))), 0, steps, i => OpenUiCoercion.NumberToString(Math.Round(At(i), 4))) { HorizontalAlignment = HorizontalAlignment.Left };
        slider.IsEnabled = HasPlace(node);
        int written = slider.Value;
        slider.Picked += i =>
        {
            if (i == written) return;
            written = i;
            Store(current, OpenUiValue.Array([OpenUiValue.Num(Math.Round(At(i), 4))]));
        };
        SetProblem(problem, ProblemOf(node));
        OnUpdate(node, n =>
        {
            current = n;
            SetCaption(caption, Words(n, "label"));
            SetProblem(problem, ProblemOf(n));
            if (slider.IsMouseCaptureWithin) return; // being dragged: the hand wins until it lets go
            int at = Position(First(FieldValue(n)));
            if (at != slider.Value) slider.Step(at - slider.Value);
            written = slider.Value;
        });
        return Stack(caption, slider, problem);
    }

    private static double? First(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.Array => value.Items.Count > 0 ? value.Items[0].AsNumber() : null,
        OpenUiValueKind.Number => value.Number,
        _ => null,
    };

    // ── buttons ─────────────────────────────────────────────────────────────────────────────────

    /// A button: primary in the accent, secondary in the plain button look, tertiary bare; destructive in the danger
    /// colour. One that sends to the AI (its plan holds @ToAssistant, or it has no action) is locked while the board AI
    /// answers; every button is locked in a preview.
    private InvokeBorder Button(OpenUiNode node)
    {
        var current = node;
        string variant = Str(node, "variant") ?? "primary";
        bool primary = variant == "primary", bare = variant == "tertiary", danger = Str(node, "type") == "destructive";
        Brush ink = primary ? Theme.P.AccentInk : danger ? Theme.P.Danger : bare ? Theme.P.TextDim : Theme.P.Text;
        var words = Theme.T("", ButtonTextSize, ink, primary ? Theme.Semi : Theme.Medium, false);
        words.TextWrapping = TextWrapping.Wrap;
        words.TextAlignment = TextAlignment.Center;
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.VerticalAlignment = VerticalAlignment.Center;
        var face = new InvokeBorder(() => view.Press(() => current))
        {
            MinHeight = ButtonHeight,
            Padding = new Thickness(11, 3, 11, 3),
            Role = () => Radii.Control(7, ButtonHeight),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = words,
        };
        if (primary)
        {
            face.Background = danger ? Theme.P.Danger : Theme.P.Accent;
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
        Pressable(face, () => view.Press(() => current));
        var button = new ButtonState(face);
        buttons.Add(button);
        void Show(OpenUiNode n)
        {
            current = n;
            string label = Words(n, "label");
            words.Text = Hangul.KeepAll(label);
            AutomationProperties.SetName(face, label);
            var action = n.Prop("action");
            button.CallsAgent = action.IsNull || (action.Kind == OpenUiValueKind.Action && CallsAgent(action));
            SyncEnabled(button);
        }
        Show(node);
        OnUpdate(node, Show);
        return face;
    }

    private FrameworkElement Buttons(OpenUiNode node)
    {
        var parts = Nodes(node, "buttons");
        if (Str(node, "direction") == "column")
        {
            var column = new StackPanel();
            for (int i = 0; i < parts.Count; i++)
            {
                var part = Part(parts[i]);
                if (i > 0) Below(part, ButtonGap - 2);
                column.Children.Add(part);
            }
            return column;
        }
        var row = new WrapPanel { Margin = new Thickness(0, 0, -ButtonGap, -ButtonGap) };
        foreach (var child in parts)
        {
            var part = Part(child);
            part.Margin = new Thickness(0, 0, ButtonGap, ButtonGap);
            row.Children.Add(part);
        }
        return row;
    }

    // ── values ──────────────────────────────────────────────────────────────────────────────────

    /// An input's value as shown: its binding's, else what is stored under its field name, else what the program wrote
    /// for it, else its default.
    private OpenUiValue FieldValue(OpenUiNode node)
    {
        var given = node.Prop("value");
        if (given.Kind == OpenUiValueKind.Binding) return given.Current ?? OpenUiValue.Null;
        if (Str(node, "name") is { Length: > 0 } name && view.Session?.GetField(node.FormName, name) is { IsNull: false } stored) return stored;
        if (!given.IsNull) return given;
        return node.Prop("defaultValue");
    }

    /// Where an input's value is stored: its $variable, or its form and field name.
    private static string FieldKey(OpenUiNode node) =>
        node.Prop("value") is { Kind: OpenUiValueKind.Binding } bound ? bound.Target! : (node.FormName ?? "") + "/" + (Str(node, "name") ?? "");

    /// True when an input has somewhere to write: a binding or a field name.
    private static bool HasPlace(OpenUiNode node) => node.Prop("value").Kind == OpenUiValueKind.Binding || Str(node, "name") is { Length: > 0 };

    /// Every name a text box is found by.
    private static IEnumerable<string> NamesOf(OpenUiNode node)
    {
        if (Str(node, "name") is { Length: > 0 } name) yield return name;
        if (node.StatementId is { } statement) yield return statement;
        if (node.ComponentId is { } component) yield return component;
    }

    /// Writes an input's value through the session: its binding, or its field in its form.
    private bool Store(OpenUiNode node, OpenUiValue value) => view.Write(
        session => node.Prop("value") is { Kind: OpenUiValueKind.Binding } bound
            ? session.SetBinding(bound, value)
            : Str(node, "name") is { Length: > 0 } name && session.SetField(node.FormName, node.Type, name, value),
        FieldKey(node));

    /// What an input's rules find, in Bloom's words, once the view shows its problems; null when they pass.
    private string? ProblemOf(OpenUiNode node)
    {
        var rules = node.Prop("rules");
        if (rules.Kind != OpenUiValueKind.Object || !view.ShowsProblems(FieldKey(node), node.FormName)) return null;
        var value = FieldValue(node);
        foreach (var (rule, arg) in rules.Fields)
        {
            var one = OpenUiValue.Object(new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal) { [rule] = arg });
            if (OpenUiRules.Validate(value, one) is null) continue;
            string n = arg.AsNumber() is { } number ? OpenUiCoercion.NumberToString(number) : "";
            return rule switch
            {
                "required" => Tr("필수 항목입니다", "This field is required"),
                "email" => Tr("이메일 주소 형식이 아닙니다", "Enter a valid email address"),
                "url" => Tr("주소 형식이 아닙니다", "Enter a valid URL"),
                "numeric" => Tr("숫자를 입력해 주세요", "Enter a number"),
                "min" => Tr($"{n} 이상이어야 합니다", $"Must be {n} or more"),
                "max" => Tr($"{n} 이하여야 합니다", $"Must be {n} or less"),
                "minLength" => Tr($"{n}자 이상 입력해 주세요", $"Enter at least {n} characters"),
                "maxLength" => Tr($"{n}자까지 입력할 수 있습니다", $"Enter up to {n} characters"),
                _ => Tr("형식이 맞지 않습니다", "This does not match the expected format"),
            };
        }
        return null;
    }

    /// A value as a box shows it: a string as it is, a number as JavaScript writes it, anything else empty.
    private static string TextOf(OpenUiValue value) => value.Kind switch
    {
        OpenUiValueKind.String => value.Text!,
        OpenUiValueKind.Number => OpenUiCoercion.NumberToString(value.Number),
        _ => "",
    };

    /// The items of a group of the given type.
    private static List<OpenUiNode> Items(OpenUiNode node, string type) => [.. Nodes(node, "items").Where(i => i.Type == type)];

    // ── pieces ──────────────────────────────────────────────────────────────────────────────────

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
