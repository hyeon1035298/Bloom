using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The composer under the conversation: one raised box with the text on top and a line of tools under it — the model
/// chip (only the models of the chat's account and provider, ChatSides.Models), the thinking level, on a T3 thread its
/// permission mode (shown, not changed: T3 keeps it), then 📎 and the round send key (■ while a T3 thread works).
internal sealed partial class ChatWindow
{
    private TextBox input = null!;
    private TextBlock inputHint = null!;
    private SmoothBorder sendKey = null!, attachKey = null!;
    private TextBlock sendIcon = null!;
    private readonly StackPanel chips = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly PickerMenu picker = new(264);

    /// The send key's arrow (Segoe Fluent's "Up").
    private const char SendArrow = '';

    private FrameworkElement BuildComposer()
    {
        input = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13.5,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 168,
            MinHeight = 40,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 2, 0, 2),
            Template = Launcher.BareTextBox(),
        };
        inputHint = Theme.T("", 13.5, Theme.P.TextFaint);
        inputHint.IsHitTestVisible = false;
        inputHint.VerticalAlignment = VerticalAlignment.Top;
        inputHint.Margin = new Thickness(0, 2, 0, 0);
        var field = new Grid { Margin = new Thickness(14, 12, 14, 4) };
        field.Children.Add(inputHint);
        field.Children.Add(input);

        var toolsRow = new Grid { Margin = new Thickness(8, 2, 8, 8) };
        toolsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolsRow.Children.Add(chips);
        attachKey = SmallButton(G.Attach, Tr("파일 · 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), _ => PickFiles());
        attachKey.Width = attachKey.Height = 30;
        Grid.SetColumn(attachKey, 1);
        toolsRow.Children.Add(attachKey);
        sendIcon = Theme.Glyph(SendArrow, 13, Theme.P.Solid);
        sendIcon.HorizontalAlignment = HorizontalAlignment.Center;
        sendIcon.VerticalAlignment = VerticalAlignment.Center;
        // a T3 thread T3 works on, nothing typed: ■, which stops its turn (PaintComposer)
        sendKey = new SmoothBorder { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Theme.P.Text, Child = sendIcon, Cursor = Cursors.Hand, Margin = new Thickness(6, 0, 0, 0) };
        sendKey.MouseLeftButtonUp += (_, e) =>
        {
            if (T3Stops) host.Chats.Stop(thread);
            else SendChat();
            e.Handled = true;
        };
        Grid.SetColumn(sendKey, 2);
        toolsRow.Children.Add(sendKey);

        var box = new Grid();
        box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        box.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        box.Children.Add(t3Notice);
        Grid.SetRow(field, 1);
        box.Children.Add(field);
        Grid.SetRow(toolsRow, 2);
        box.Children.Add(toolsRow);
        var card = new SmoothBorder
        {
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Card(12),
            Margin = new Thickness(24, 4, 24, 14),
            MaxWidth = layout.Read,
            Child = box,
            Cursor = Cursors.IBeam,
        };
        card.MouseLeftButtonDown += (_, _) => input.Focus();

        input.TextChanged += (_, _) =>
        {
            if (input.Text.Length == 0) typedFor = null;
            else if (typedFor is null)
            {
                typedFor = T3Chats.QuestionId(thread) ?? "";
                T3.HoldProject(thread);
            }
            inputHint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (input.Text.Length > 0) host.Chats.PreStart(thread); // typing: the process starts before Enter
            if (thread.T3 is not null) PaintComposer(); // ■ while empty, the send key once something is typed
        };
        input.PreviewKeyDown += OnInputKey;
        return card;
    }

    private void OnInputKey(object sender, KeyEventArgs e)
    {
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (e.Key == Key.Enter && !shift && !ctrl)
        {
            SendChat();
            e.Handled = true;
        }
        else if (e.Key == Key.V && ctrl && !shift && ChatAttach.FromClipboard() is { } pasted)
        {
            Attach(pasted);
            e.Handled = true;
        }
    }

    /// Ctrl+M: the model list over its chip.
    public void PickModel()
    {
        if (chips.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Tag is "model") is { } chip) OpenModels(chip);
    }

    /// The chips as the chat is: a Bloom chat's model (its provider's only) and level; a T3 thread's model, its level
    /// and permission mode as T3 holds them (ChatWindow.T3: T3Chips).
    private void PaintChips()
    {
        chips.Children.Clear();
        if (IsT3Chat)
        {
            T3Chips();
            return;
        }
        string model = AiModels.Normalize(thread.Model);
        chips.Children.Add(Chip(AiModels.Name(model) + T3ModelMenu.SpeedLabel(thread), ProviderLogo(model), "model", OpenModels, Tr("모델 (Ctrl+M)", "Model (Ctrl+M)")));
        if (AiModels.HasEffort(model))
        {
            chips.Children.Add(ChipRule());
            chips.Children.Add(Chip(T3ModelMenu.LevelName(Chats.EffortOf(thread)), null, "effort", OpenModels, Tr("생각 수준 (Ctrl+E)", "Thinking effort (Ctrl+E)")));
        }
    }

    private void OpenModels(FrameworkElement chip)
    {
        if (IsT3Chat)
        {
            OpenT3Models(chip);
            return;
        }
        if (t3Menu is { IsOpen: true }) { t3Menu.Cancel(); return; }
        if (t3Menu?.Applying == true) return;
        picker.Close();
        var t = thread;
        string side = ChatSides.KeyOf(t);
        t3Menu = new T3ModelMenu(T3, t, quick: false,
            () => IsVisible && ReferenceEquals(thread, t) && !IsT3Chat && side == ChatSides.KeyOf(t), ShowToast, Header, FocusComposer)
        {
            ApplyLocal = (model, level, speed) =>
            {
                Chats.ChooseLocal(t, model, level, speed);
                host.Chats.PreStart(t);
            },
        };
        t3Menu.Ended += menu => { if (ReferenceEquals(t3Menu, menu)) t3Menu = null; };
        _ = t3Menu.Open(chips);
    }

    /// A model's company logo in front of its name (Claude, ChatGPT); none for omp and API models.
    internal static string? ProviderLogo(string model) => AiModels.Provider(model) switch
    {
        "claude" => OfficialLogos.For("claude"),
        "chatgpt" => OfficialLogos.For("chatgpt"),
        "t3" when AiModels.T3Parts(model) is { } p => T3Logo(p.Model),
        _ => null,
    };

    private static string? T3Logo(string model) => model.Contains("claude", StringComparison.OrdinalIgnoreCase) ? OfficialLogos.For("claude")
        : model.Contains("gpt", StringComparison.OrdinalIgnoreCase) ? OfficialLogos.For("chatgpt") : null;

    /// A chip in the composer's tool line: words and ▾ with no fill until hovered or open; `open` shows its list over it.
    private SmoothBorder Chip(string label, string? logo, string tag, Action<FrameworkElement>? open, string? tip)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (UsageLogo.Of(logo, 13) is { } mark)
        {
            mark.VerticalAlignment = VerticalAlignment.Center;
            mark.Margin = new Thickness(0, 0, 7, 0);
            sp.Children.Add(mark);
        }
        var t = Theme.T(label, 12, Theme.P.Text, Theme.Regular, false);
        if (IsT3Chat)
        {
            t.MaxWidth = tag == "model" ? 150 : 86;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        t.VerticalAlignment = VerticalAlignment.Center;
        sp.Children.Add(t);
        if (open is not null)
        {
            var chevron = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevron.Margin = new Thickness(7, 1, 0, 0);
            sp.Children.Add(chevron);
        }
        var b = new SmoothBorder
        {
            Height = 28,
            Role = () => Radii.Control(8, 28),
            Padding = new Thickness(9, 0, 9, 0),
            Background = Brushes.Transparent,
            Child = sp,
            Tag = tag,
            ToolTip = tip,
            Cursor = open is null ? Cursors.Arrow : Cursors.Hand,
        };
        if (open is null) return b;
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = picker.IsOpen && ReferenceEquals(pickerFor, b) ? Theme.P.Hover : Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            pickerFor = b;
            open(b);
            e.Handled = true;
        };
        return b;
    }

    private SmoothBorder? pickerFor;

    private static SmoothBorder ChipRule() => new() { Width = 1, Height = 16, Background = Theme.P.Line, Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };

    /// What the composer shows for this chat: the chips, the send key or ■ (T3Stops), the words in the empty line. An
    /// Antigravity thread has no line to type in nor send key: one line says it is view-only (what was typed stays).
    private void PaintComposer()
    {
        PaintChips();
        bool viewOnly = thread.T3 is { ViewOnly: true };
        input.Visibility = sendKey.Visibility = viewOnly ? Visibility.Collapsed : Visibility.Visible;
        inputHint.Visibility = viewOnly || input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (viewOnly)
        {
            inputHint.Text = T3Threads.ViewOnlyNote;
            attachKey.Visibility = Visibility.Collapsed;
            return;
        }
        bool t3 = thread.T3 is not null, stop = T3Stops;
        PaintT3SendKey();
        sendIcon.Text = (stop ? G.Stop : SendArrow).ToString();
        sendIcon.FontSize = stop ? 11 : 13;
        sendKey.ToolTip = stop ? Tr("정지 (Esc)", "Stop (Esc)") : Tr("보내기 (Enter)", "Send (Enter)");
        attachKey.Visibility = Visibility.Visible;
        inputHint.Text = !t3 ? Tr("메시지 입력 · Shift+Enter 줄 바꿈", "Message · Shift+Enter for a new line")
            : thread.Messages.LastOrDefault()?.Question is not null ? Tr("질문에 답하거나 이어서 보내기", "Answer the question or send a follow-up")
            : thread.T3!.ThreadId is null ? NewHint(thread.T3)
            : thread.Busy ? Tr("이어서 보낼 말 · 지금 턴에 넣습니다", "Steer or add to the current turn")
            : Tr("T3 스레드에 이어서 보내기", "Follow up in T3 thread");
    }

    /// A small labelled button with a fill (정리, the select bar's 모두 · 취소 · 삭제); `tint` colours its words and glyph.
    private static SmoothBorder TextButton(char? glyph, string label, Action click, Brush? tint = null)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        if (glyph is { } c)
        {
            var g = Theme.Glyph(c, 11, tint ?? Theme.P.TextDim);
            g.VerticalAlignment = VerticalAlignment.Center;
            g.Margin = new Thickness(0, 1, 6, 0);
            sp.Children.Add(g);
        }
        sp.Children.Add(Theme.T(label, 12, tint ?? Theme.P.Text, Theme.Medium, false));
        var b = new SmoothBorder
        {
            Background = Theme.P.Key,
            Role = () => Radii.Control(8),
            Padding = new Thickness(10, 5, 11, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = sp,
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Theme.P.Key;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
