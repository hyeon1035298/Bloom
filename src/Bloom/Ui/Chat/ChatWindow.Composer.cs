using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The composer: one box with the words on top and a line of tools under them, 📎 at its start, and at its end the folder
/// and model chips (ChatWindow.Pickers) and the send key (SendKey: 정지 while an answer is made). Under a conversation, or
/// with more room for words under the greeting of a new chat (ChatWindow.New).
internal sealed partial class ChatWindow
{
    private TextBox input = null!;
    private TextBlock inputHint = null!;
    private SendKey sendKey = null!;
    private SmoothBorder attachKey = null!;
    private readonly Grid inputField = new(), composerTools = new();

    /// Shift ↵ 줄 바꿈, at the right of the empty line.
    private readonly StackPanel breakHint = new() { Orientation = Orientation.Horizontal, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    private readonly ChipLine chips = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
    private readonly PickerMenu picker = new(264);

    /// The words' size under a conversation and on the new page, and the room they have before the box grows with them.
    private const double WordsMost = 168;
    private const double NewWordsSize = 15;
    private const double WordsSize = TextSize.Row, WordsLeast = 53;

    /// The 📎's square and icon, and the room between the parts of the tool line.
    private const double AttachIcon = 15;
    private const double AttachSize = 28, ToolGap = 8;

    private SmoothBorder BuildComposer()
    {
        input = new TextBox
        {
            FontFamily = Theme.Sans,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(-SideFind.CaretRoom, 0, 0, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Template = Launcher.BareTextBox(),
        };
        inputHint = Theme.T("", WordsSize, Theme.P.TextFaint);
        inputHint.IsHitTestVisible = false;
        inputHint.VerticalAlignment = VerticalAlignment.Top;
        breakHint.Children.Add(Keys.Caps("Shift+Enter"));
        breakHint.Children.Add(Theme.T(Tr("줄 바꿈", "New line"), 12, Theme.P.TextFaint, Theme.Regular, false));
        ((FrameworkElement)breakHint.Children[1]).Margin = new Thickness(BreakGap, 0, 0, 0);
        inputField.Children.Add(inputHint);
        inputField.Children.Add(input);
        inputField.Children.Add(breakHint);

        foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            composerTools.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        attachKey = SmallButton(G.Attach, Tr("파일과 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), _ => PickFiles());
        attachKey.Role = () => Radii.Control(AttachSize);
        ((TextBlock)attachKey.Child).FontSize = AttachIcon;
        composerTools.Children.Add(attachKey);
        Grid.SetColumn(chips, 1);
        composerTools.Children.Add(chips);
        sendKey = new SendKey(() =>
        {
            if (sendKey.Stops) host.Chats.Stop(thread);
            else SendChat();
        }, SendKey.Small);
        Grid.SetColumn(sendKey, 2);
        composerTools.Children.Add(sendKey);

        var card = new SmoothBorder
        {
            Look = Paint,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Field,
            Child = new StackPanel { Children = { t3Notice, inputField, composerTools } },
            Cursor = Cursors.IBeam,
        };
        input.IsKeyboardFocusedChanged += (_, _) => Paint(card);
        card.MouseLeftButtonDown += (_, _) => input.Focus();
        ShapeComposer();

        input.TextChanged += (_, _) =>
        {
            if (input.Text.Length == 0) typedFor = null;
            else if (typedFor is null)
            {
                typedFor = T3Chats.QuestionId(thread) ?? "";
                T3.HoldProject(thread);
            }
            inputHint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowBreakHint();
            PaintSend();
            if (input.Text.Length > 0) host.Chats.PreStart(thread); // typing: the process starts before Enter
            if (thread.T3 is not null) PaintLine(); // 정지 while empty, the arrow once something is typed
        };
        input.PreviewKeyDown += OnInputKey;
        input.PreviewTextInput += (_, e) =>
        {
            // A digit from the Korean IME can come as text. Only the finished digit, never a
            // candidate-selection keystroke, picks an answer.
            if (e.Text is [>= '1' and <= '9'] && QuestionKey(Key.D0 + (e.Text[0] - '0'))) e.Handled = true;
        };
        return card;

        void Paint(SmoothBorder b)
        {
            b.Background = Theme.P.Pane;
            b.BorderBrush = input.IsKeyboardFocused ? Theme.P.EdgeStrong : Theme.P.CardLine;
        }
    }

    /// From the caps to their words.
    private const double BreakGap = 8;

    /// The composer's sizes for where it stands (`fresh`): larger words on a new chat's page.
    private void ShapeComposer()
    {
        input.FontSize = inputHint.FontSize = fresh ? NewWordsSize : WordsSize;
        input.MinHeight = WordsLeast;
        input.MaxHeight = WordsMost;
        attachKey.Width = attachKey.Height = AttachSize;
        chips.Margin = sendKey.Margin = new Thickness(ToolGap, 0, 0, 0);
        ShowBreakHint();
        inputField.Margin = fresh ? new Thickness(16, 15, 11, 0) : new Thickness(14, 13, 9, 0);
        composerTools.Margin = new Thickness(8, 0, 9, 9);
    }

    private void ShowBreakHint()
    {
        bool takes = thread.T3 is not { ViewOnly: true };
        breakHint.Visibility = takes && input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnInputKey(object sender, KeyEventArgs e)
    {
        if (App.Hotkeys.AltGr(Keyboard.Modifiers)) return;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (QuestionKey(e.Key)) // an IME may be choosing a candidate with a number or Enter
        {
            e.Handled = true;
            return;
        }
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

    /// While the conversation waits on a question and nothing is typed, a number picks the option with that number and
    /// Enter sends what is picked.
    private bool QuestionKey(Key key)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || input.Text.Length > 0 || files.Count > 0 || chat.Question is not { } question) return false;
        return key switch
        {
            Key.Enter => question.Send(),
            >= Key.D1 and <= Key.D9 => question.Pick(key - Key.D0),
            >= Key.NumPad1 and <= Key.NumPad9 => question.Pick(key - Key.NumPad0),
            _ => false,
        };
    }

    /// A model's company logo in front of its name (Claude, ChatGPT, Gemini); none for a model of another company.
    internal static string? ProviderLogo(string model) => AiMark.KindOf(model) is { } kind ? OfficialLogos.For(kind) : null;

    /// A chip in the lab composer's tool line: words and ▾ with no fill until hovered or open; `open` shows its list over it.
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
            Role = () => Radii.Control(28),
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

    /// A press of the send key stops the answer being made. A T3 thread takes words while it works, so there the key stays
    /// the arrow once something is typed (T3Stops).
    private bool Stops => thread.T3 is not null ? T3Stops : thread.Busy;

    /// The send key is in the main colour once there is something to send.
    private void PaintSend() => sendKey.Ready = files.Count > 0 || !string.IsNullOrWhiteSpace(input.Text);

    /// What the composer shows for this chat: the chips, and the line with its keys.
    private void PaintComposer()
    {
        PaintChips();
        PaintLine();
    }

    /// The send key or 답변 중지 (Stops), and the words in the empty line: what typing changes. An Antigravity thread has no
    /// line to type in nor send key: one line says it is view-only (what was typed stays).
    private void PaintLine()
    {
        bool viewOnly = thread.T3 is { ViewOnly: true };
        input.Visibility = sendKey.Visibility = viewOnly ? Visibility.Collapsed : Visibility.Visible;
        inputHint.Visibility = viewOnly || input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowBreakHint();
        inputHint.MinHeight = viewOnly ? WordsLeast : 0; // the box stays as tall with no line in it
        if (viewOnly)
        {
            inputHint.Text = T3Threads.ViewOnlyNote;
            attachKey.Visibility = Visibility.Collapsed;
            return;
        }
        bool t3 = thread.T3 is not null, stop = Stops;
        PaintT3SendKey();
        sendKey.Stops = stop;
        PaintSend();
        sendKey.ToolTip = stop ? Tr("답변 중지 (Ctrl+.)", "Stop generating (Ctrl+.)")
            : Tr("보내기 (Enter)", "Send (Enter)") + (t3 && thread.Busy ? "\n" + Tr("지금 진행 중인 작업에 바로 전달합니다", "Goes into the turn it is on") : "");
        attachKey.Visibility = Visibility.Visible;
        inputHint.Text = NewOpen ? Tr("메시지 입력", "Message")
            : !t3 ? Tr("이어서 묻기", "Ask a follow-up")
            : thread.Messages.LastOrDefault()?.Question is not null ? Tr("질문에 답하거나 이어서 보내기", "Answer the question or send a follow-up")
            : Tr("이어서 보내기", "Send a follow-up");
        AutomationProperties.SetName(input, inputHint.Text);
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
        sp.Children.Add(Theme.T(label, 13, tint ?? Theme.P.Text, Theme.Regular, false));
        var b = new InvokeBorder(click)
        {
            Background = Theme.P.Key,
            Role = () => Radii.Control(30),
            Height = 30,
            Padding = new Thickness(10, 0, 11, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = sp,
        };
        AutomationProperties.SetName(b, label);
        b.TakeKeyboard();
        b.MouseEnter += (_, _) => b.Background = Theme.P.BtnHover;
        b.MouseLeave += (_, _) => b.Background = Theme.P.Key;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
