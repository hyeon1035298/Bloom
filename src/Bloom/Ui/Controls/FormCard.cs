using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.App;

namespace Bloom.Ui;

/// One editor per opening. The fields scroll separately so the example and the two steps stay in sight.
internal sealed class FormCard : Grid
{
    private readonly FormSpec form;
    private readonly List<FrameworkElement> inputs = [];
    private readonly List<Action<string?>> errors = [];
    private readonly string[] original;
    private readonly TextBlock example;
    private readonly SmoothBorder paper;
    private readonly DispatcherTimer delay = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
    private int pending;
    private bool filling, closed;
    private Action? updateKeyword;

    public Action? Changed;
    public bool Dirty
    {
        get
        {
            for (int i = 0; i < original.Length; i++)
                if (form.Fields[i].Touched && form.Fields[i].Value != original[i]) return true;
            return false;
        }
    }
    public bool Listening => inputs[form.Step] is KeyRecorder { IsListening: true };

    public FormCard(FormSpec form, Action cancel, Action save, Action<bool> pause)
    {
        this.form = form;
        original = form.Fields.Select(f => f.Value).ToArray();
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition());
        var fields = new StackPanel { Margin = LauncherSpace.PreviewPad };
        for (int i = 0; i < form.Fields.Count; i++) AddField(fields, i, pause);
        Children.Add(Scroll(fields));

        var right = new DockPanel { Margin = LauncherSpace.PreviewPad };
        var back = ActionButton.Quiet(Tr("취소", "Cancel"), null, cancel);
        var done = ActionButton.Primary(Tr("저장", "Save"), "Ctrl+Enter", save);
        ((InvokeBorder)back).TakeKeyboard();
        ((InvokeBorder)done).TakeKeyboard();
        var actions = ActionButton.Line(back, done);
        actions.Margin = new Thickness(0, 12, 0, 0);
        DockPanel.SetDock(actions, Dock.Bottom);
        right.Children.Add(actions);
        example = new TextBlock
        {
            FontFamily = form.Code ? Theme.Mono : Theme.Sans,
            FontSize = form.Code ? TextSize.Note : 15,
            LineHeight = form.Code ? 20 : 24,
            Foreground = Theme.P.Text,
            TextWrapping = TextWrapping.Wrap,
        };
        paper = new SmoothBorder
        {
            Background = Theme.P.Pane,
            Role = () => Radii.Raised,
            Padding = new Thickness(18, 15, 18, 15),
            Child = example,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var preview = new StackPanel();
        if (form.PreviewTitle is { } title) preview.Children.Add(Theme.Title(title, TextSize.Note, Theme.P.TextFaint));
        preview.Children.Add(paper);
        right.Children.Add(Scroll(preview));
        var pane = new Border { BorderBrush = form.Preview is null ? null : Theme.P.Line, BorderThickness = new Thickness(1, 0, 0, 0), Child = right };
        SetColumn(pane, 1);
        Children.Add(pane);
        delay.Tick += (_, _) => Review(pending, leaving: false);
        ShowExample();
    }

    private static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child,
        Focusable = false,
        Template = Launcher.ThinScroll(),
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private void AddField(StackPanel fields, int at, Action<bool> pause)
    {
        var field = form.Fields[at];
        var label = new Grid { Margin = new Thickness(0, at == 0 ? 0 : 14, 0, 6) };
        label.Children.Add(Theme.T(field.Label, TextSize.Small, Theme.P.TextFaint));
        if (field.Optional || field.KeywordRequired is not null)
        {
            var optional = Theme.T(Tr("선택", "Optional"), TextSize.Small, Theme.P.TextFaint);
            optional.HorizontalAlignment = HorizontalAlignment.Right;
            label.Children.Add(optional);
            if (field.KeywordRequired is { } required)
                updateKeyword = () =>
                {
                    bool needed = required();
                    optional.Visibility = needed ? Visibility.Collapsed : Visibility.Visible;
                    AutomationProperties.SetIsRequiredForForm(inputs[at], needed);
                };
        }
        fields.Children.Add(label);
        if (field.Keys)
        {
            var key = new KeyRecorder(Hotkeys.Normal(field.Value) ?? "off") { Caps = true, Listening = pause, Height = 34 };
            key.GotKeyboardFocus += (_, _) => form.Step = at;
            AutomationProperties.SetName(key, field.Label);
            var error = Theme.T("", TextSize.Small, Theme.P.Danger);
            error.Visibility = Visibility.Collapsed;
            error.TextWrapping = TextWrapping.Wrap;
            error.Margin = new Thickness(0, 5, 0, 0);
            key.Picked += value =>
            {
                field.Edit(value == "off" ? "" : value);
                Review(at, leaving: false);
                Changed?.Invoke();
            };
            inputs.Add(key);
            errors.Add(why =>
            {
                error.Text = why ?? "";
                error.Visibility = why is null ? Visibility.Collapsed : Visibility.Visible;
                AutomationProperties.SetHelpText(key, error.Text);
                if (why is not null) Announcements.Say(error, why, "field");
            });
            fields.Children.Add(key);
            fields.Children.Add(error);
            return;
        }
        var text = new TextField(field.Text, field.Hint, field.KeywordRequired is null ? double.NaN : 160, button: false, name: field.Label, lines: field.Lines);
        var box = text.Input;
        if (box.AcceptsReturn) box.CaretIndex = box.Text.Length; // an insert button must not replace an existing draft
        inputs.Add(box);
        errors.Add(text.Say);
        fields.Children.Add(text);
        box.GotKeyboardFocus += (_, _) => form.Step = at;
        box.LostKeyboardFocus += (_, _) =>
        {
            if (!closed) Review(at, leaving: true);
        };
        box.TextChanged += (_, _) =>
        {
            if (filling || closed) return;
            field.Edit(box.Text);
            pending = at;
            delay.Stop();
            delay.Start();
            Changed?.Invoke();
        };
        if (field.Inserts.Length == 0) return;
        var tokens = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
        foreach (var (token, labelText) in field.Inserts)
        {
            var add = new InvokeBorder(() =>
            {
                int start = box.SelectionStart;
                box.SelectedText = token;
                box.Select(start + token.Length, 0);
                box.Focus();
            })
            {
                Child = Theme.Label(labelText, TextSize.Small, Theme.P.Text, inBorder: true),
                Height = 26,
                Role = () => Radii.Control(26),
                Padding = new Thickness(9, 0, 9, 0),
                ToolTip = token,
                Margin = new Thickness(0, 6, 6, 0),
            };
            AutomationProperties.SetName(add, labelText);
            ButtonLook.Apply(add);
            add.TakePointer();
            add.TakeKeyboard();
            tokens.Children.Add(add);
        }
        fields.Children.Add(tokens);
    }

    private void ShowExample()
    {
        updateKeyword?.Invoke();
        var first = form.Fields[0];
        string text = form.Preview?.Invoke(first.Value) ?? (first.Keys ? first.Hint : "");
        example.Text = text;
        paper.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Review(int at, bool leaving)
    {
        delay.Stop();
        form.Fields[at].Validate();
        errors[at](form.Fields[at].Error);
        if (at == 0 && leaving)
        {
            form.Suggest();
            Suggestions();
        }
        // Correcting the prompt, URL or input can clear a later keyword or schedule error.
        for (int i = at + 1; i < inputs.Count; i++)
            if (form.Fields[i].Error is not null)
            {
                form.Fields[i].Validate();
                errors[i](form.Fields[i].Error);
            }
        if (at == 0) ShowExample();
    }

    private void Suggestions()
    {
        filling = true;
        for (int i = 1; i < inputs.Count; i++)
            if (!form.Fields[i].Touched && inputs[i] is TextBox { Text.Length: 0 } box && form.Fields[i].Value.Length > 0)
                box.Text = form.Fields[i].Text;
        filling = false;
    }

    public bool Ready()
    {
        delay.Stop();
        int first = form.Review();
        Suggestions();
        for (int i = 0; i < inputs.Count; i++) errors[i](form.Fields[i].Error);
        if (first < 0) return true;
        ShowExample();
        FocusField(first);
        return false;
    }

    public void FocusField(int at)
    {
        form.Step = at;
        var target = inputs[at];
        if (target is KeyRecorder recorder) recorder.Start();
        else if (target is TextBox box && !box.IsKeyboardFocused)
        {
            box.Focus();
            if (!box.AcceptsReturn) box.SelectAll();
        }
        // A failed save can add several lines above this one. Scroll after layout, including the explanation.
        if (form.Fields[at].Error is not null && Launcher.Up(target).OfType<TextField>().FirstOrDefault() is { } text)
            Dispatcher.InvokeAsync(() => { if (!closed && form.Step == at) text.BringIntoView(); }, DispatcherPriority.Loaded);
        else target.BringIntoView();
    }

    public void Next(bool back = false)
    {
        int at = form.Step;
        if (!IsKeyboardFocusWithin) Review(at, leaving: true);
        FocusField((at + (back ? -1 : 1) + inputs.Count) % inputs.Count);
    }

    public void SetTextForQa(string text)
    {
        if (inputs[form.Step] is not TextBox box) return;
        box.Text = text;
        box.CaretIndex = text.Length;
    }

    public void Close()
    {
        if (closed) return;
        closed = true;
        delay.Stop();
        if (inputs[form.Step] is KeyRecorder key) key.Stop();
    }
}
