using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The line floating at the foot of the canvas: the canvas's tools, what is chosen as a chip that goes with the words,
/// the words to the AI, its model and the send key (■ while something runs). In a narrow canvas the words take a line of
/// their own over the rest. The files waiting for the next words stand above it.
internal sealed class StudioAskBar : SmoothBorder
{
    /// The bar's most width and its height with everything on one line; under NarrowWidth the words go on their own line.
    public const double MaxLine = 640, LineHeight = 50;

    private const double NarrowWidth = 600, ChipHeight = 28, ChipMost = 190;
    private const char Arrow = '\uE74A', Ruler = '\uED5E';

    private readonly IStudioOwner owner;
    private readonly DockPanel keys = new() { LastChildFill = true }, words = new() { LastChildFill = true };
    private readonly PartLine toolRule = StudioRule.Upright(20);
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal };
    private readonly StudioButton chip, send;
    private readonly SmoothBorder attach;
    private readonly TextBlock chipText, sendMark, hint;
    private readonly ContentControl model = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox box;
    private readonly DockPanel attachments = new();
    private TextBlock? level;
    private readonly Grid field = new(), page = new();
    private readonly WrapPanel files = new() { Margin = new Thickness(10, 8, 10, 0), Visibility = Visibility.Collapsed };
    private readonly InvokeBorder[] toolKeys;
    private readonly InvokeBorder gridKey;
    private StudioCanvas? canvas;
    private Action? clear;
    private bool narrow;

    public StudioAskBar(IStudioOwner owner)
    {
        this.owner = owner;
        MaxWidth = MaxLine;
        MinHeight = LineHeight;
        VerticalAlignment = VerticalAlignment.Bottom;
        Role = () => Radii.Field;
        FloatCard.Follow(this);

        toolKeys =
        [
            ToolKey(StudioLook.Arrow(), Tr("고르기", "Select"), StudioTool.Select),
            ToolKey(Theme.Glyph(StudioLook.HandGlyph, 14, Theme.P.TextDim), Tr("손 (Space를 누른 채 끌기)", "Hand (hold Space and drag)"), StudioTool.Hand),
            ToolKey(Theme.Glyph(StudioLook.DropGlyph, 14, Theme.P.TextDim), Tr("스포이드", "Eyedropper"), StudioTool.Eyedropper),
        ];
        foreach (var k in toolKeys) tools.Children.Add(k);
        gridKey = StudioLook.Key(Ruler, Tr("10% 격자", "10% grid"), _ =>
        {
            if (canvas is not { } c) return;
            c.Grid = !c.Grid;
            PaintTools();
        });
        Fit(gridKey, () => canvas?.Grid == true);
        tools.Children.Add(gridKey);
        tools.Children.Add(toolRule);

        chipText = Theme.T("", TextSize.Aside, Theme.P.AccentInk, Theme.Semi);
        chipText.MaxWidth = ChipMost;
        var cross = Theme.Glyph(G.Close, 8, Theme.P.AccentInk);
        cross.Margin = new Thickness(8, 1, 0, 0);
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
        chipRow.Children.Add(chipText);
        chipRow.Children.Add(cross);
        chip = new StudioButton { Height = ChipHeight, Role = () => Radii.Control(ChipHeight), Padding = new Thickness(10, 0, 9, 0), Margin = new Thickness(0, 0, 10, 0), Child = chipRow, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        StudioLook.Pressed(chip, () => clear?.Invoke());

        box = StudioField.Bare("", 14);
        box.FontWeight = Theme.Regular;
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.MaxHeight = 108;
        box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        hint = Theme.T("", 14, Theme.P.TextFaint, Theme.Regular);
        hint.IsHitTestVisible = false;
        field.Children.Add(hint);
        field.Children.Add(box);
        field.VerticalAlignment = VerticalAlignment.Center;
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowAvailability();
        };
        // Ctrl+V of files or a picture is the window's, here as anywhere on the lab side
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0) return;
            if (!e.IsRepeat && !owner.Working) Send();
            e.Handled = true;
        };

        attach = StudioLook.Key(G.Attach, Tr("파일과 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), _ => owner.PickFiles());
        attachments.Children.Add(attach);
        attachments.Children.Add(model);
        sendMark = Theme.Glyph(Arrow, 14, Theme.P.MainInk);
        send = new StudioButton { Width = ActionButton.StepHeight, Height = ActionButton.StepHeight, Role = () => Radii.Control(ActionButton.StepHeight), Background = Theme.P.Main, Child = sendMark, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        StudioLook.Pressed(send, () =>
        {
            if (owner.Working) owner.StopWork();
            else Send();
        });

        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(files);
        Grid.SetRow(words, 1);
        page.Children.Add(words);
        Grid.SetRow(keys, 2);
        page.Children.Add(keys);
        Child = page;
        Arrange(false);
        SizeChanged += (_, _) =>
        {
            if (ActualWidth > 0 && ActualWidth < NarrowWidth != narrow) Arrange(!narrow);
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!box.IsKeyboardFocusWithin) box.Focus();
            e.Handled = true;
        };
    }

    /// The parts on one line, or (`two`) the words on a line of their own.
    private void Arrange(bool two)
    {
        narrow = two;
        keys.Children.Clear();
        words.Children.Clear();
        static void Side(DockPanel line, FrameworkElement part, Dock side)
        {
            DockPanel.SetDock(part, side);
            line.Children.Add(part);
        }
        if (level is not null) level.Visibility = two ? Visibility.Collapsed : Visibility.Visible;
        toolRule.Margin = new Thickness(two ? 3 : 8, 0, two ? 3 : 8, 0);
        keys.Margin = two ? new Thickness(6, 2, 6, 6) : new Thickness(6, 0, 6, 0);
        words.Margin = two ? new Thickness(14, 10, 14, 4) : default;
        Side(keys, tools, Dock.Left);
        Side(two ? words : keys, chip, Dock.Left);
        Side(keys, send, Dock.Right);
        // Leave the attachment key its full width before the model's name is shortened.
        Side(keys, attachments, Dock.Right);
        field.Margin = new Thickness(0, two ? 1 : 6, two ? 0 : 8, two ? 1 : 6);
        if (two) keys.Children.Add(new Border());
        (two ? words : keys).Children.Add(field);
    }

    private InvokeBorder ToolKey(FrameworkElement mark, string tip, StudioTool tool)
    {
        var k = StudioLook.Key(mark, tip, _ =>
        {
            if (canvas is not { } c) return;
            c.Tool = tool;
            PaintTools();
        });
        Fit(k, () => canvas?.Tool == tool);
        return k;
    }

    /// A canvas tool keeps its plane while it is in use, also when the pointer leaves.
    private static void Fit(InvokeBorder key, Func<bool> on)
    {
        key.IsOn = on;
        ButtonPress.On(key, over => PaintTool(key, over));
    }

    private void PaintTools()
    {
        foreach (var key in toolKeys) PaintTool(key, key.IsMouseOver);
        PaintTool(gridKey, gridKey.IsMouseOver);
    }

    private static void PaintTool(InvokeBorder key, bool over) =>
        key.Background = key.IsOn?.Invoke() == true ? Theme.P.TileOn : over ? Theme.P.Hover : Brushes.Transparent;

    /// A new job may have no ask line. Release the canvas, selection and model even in that case.
    public void Leave()
    {
        canvas = null;
        clear = null;
        model.Content = null;
        level = null;
        files.Children.Clear();
    }

    /// The line for `v`: its words, what is chosen on it, its AI and whether something runs.
    public void Show(LabView v)
    {
        canvas = v.Stage?.Canvas;
        tools.Visibility = canvas is null ? Visibility.Collapsed : Visibility.Visible;
        PaintTools();
        hint.Text = v.FollowUpHint ?? "";
        AutomationProperties.SetName(box, hint.Text);
        clear = v.Chosen?.Clear;
        chip.Visibility = v.Chosen is null ? Visibility.Collapsed : Visibility.Visible;
        if (v.Chosen is { } chosen)
        {
            chip.Background = StudioInk.Mark;
            chipText.Text = chosen.Label;
            chip.ToolTip = Tr("빼기", "Remove") + " " + chosen.Label;
            chipText.Foreground = StudioInk.OnMark;
            ((TextBlock)((StackPanel)chip.Child).Children[1]).Foreground = StudioInk.OnMark;
        }
        PaintModel(v.Session);
        bool working = owner.Working;
        sendMark.Text = (working ? G.Stop : Arrow).ToString();
        sendMark.FontSize = working ? 12 : 14;
        sendMark.Foreground = working ? Theme.P.Text : Theme.P.MainInk;
        send.Background = working ? Theme.P.Btn : Theme.P.Main;
        send.ToolTip = working ? Tr("정지 (Ctrl+.)", "Stop (Ctrl+.)") : Tr("보내기 (Enter)", "Send (Enter)");
        ShowFiles();
    }

    /// The session's model and level: one key whose list has the models of its side and the levels under them.
    private void PaintModel(LabSession s)
    {
        string id = AiModels.Normalize(s.Ai.Model);
        var row = new DockPanel();
        if (UsageLogo.Of(ChatWindow.ProviderLogo(id), 13) is { } logo)
        {
            logo.VerticalAlignment = VerticalAlignment.Center;
            logo.Margin = new Thickness(0, 0, 6, 0);
            row.Children.Add(logo);
        }
        var down = Theme.Glyph(G.Down, 8, Theme.P.TextFaint);
        DockPanel.SetDock(down, Dock.Right);
        down.Margin = new Thickness(6, 1, 0, 0);
        row.Children.Add(down);
        level = null;
        if (AiModels.HasEffort(id) && AiModels.LevelBeside(LabAiMenu.Level(s.Ai)) is { } said)
        {
            level = Theme.Label(said, 13, Theme.P.TextFaint, inBorder: true);
            level.Margin = new Thickness(7, 0, 0, 0);
            level.Visibility = narrow ? Visibility.Collapsed : Visibility.Visible;
            DockPanel.SetDock(level, Dock.Right);
            row.Children.Add(level);
        }
        row.Children.Add(Theme.Label(AiModels.Name(id), 13, Theme.P.Text, ellipsis: true, inBorder: true));
        var key = StudioLook.Hovered(new StudioButton { Height = ActionButton.SmallHeight, Role = () => Radii.Control(ActionButton.SmallHeight), Padding = new Thickness(5, 0, 5, 0), Background = Brushes.Transparent, Child = row, ToolTip = Tr("이 작업의 모델과 생각 수준", "Model and thinking level for this job") });
        model.Content = StudioLook.Pressed(key, () => owner.Picker.Open(LabAiMenu.ModelsAndLevels(s.Ai, false, ai =>
        {
            s.Ai = ai;
            owner.Saved(s);
        }), key, above: true));
    }

    private bool CanSend => owner.Waiting.Count > 0 || !string.IsNullOrWhiteSpace(box.Text);

    private void ShowAvailability()
    {
        send.IsEnabled = owner.Working || CanSend;
        send.Opacity = send.IsEnabled ? 1 : ButtonLook.Unusable;
    }

    private void Send()
    {
        if (!CanSend) return;
        string text = box.Text.Trim();
        box.Clear();
        owner.Send(text);
    }

    public void FocusBox() => box.Focus();

    /// The files waiting, as chips with ✕ over the line.
    public void ShowFiles()
    {
        ShowAvailability();
        files.Children.Clear();
        files.Visibility = owner.Waiting.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string f in owner.Waiting.ToList())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var name = Theme.Label(Path.GetFileName(f), 12, Theme.P.Text, Theme.Medium, ellipsis: true, inBorder: true);
            name.MaxWidth = 220;
            row.Children.Add(name);
            var cross = Theme.Glyph(G.Close, 8, Theme.P.TextFaint);
            cross.Margin = new Thickness(8, 1, 0, 0);
            row.Children.Add(cross);
            var tag = ButtonLook.Quiet(new StudioButton { Role = () => Radii.Control(26), Height = 26, Padding = new Thickness(10, 0, 9, 0), Margin = new Thickness(0, 0, 6, 0), Child = row, ToolTip = Tr("빼기", "Remove") + "\n" + f });
            files.Children.Add(StudioLook.Pressed(tag, () =>
            {
                owner.Waiting.Remove(f);
                ShowFiles();
            }));
        }
    }
}
