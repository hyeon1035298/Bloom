using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// Quick AI's optional editor below the conversation. Only the active box owns text, the caret and the
/// launcher's input callbacks. The search line keeps its own window drag handle, never the editor.
internal sealed partial class Launcher
{
    private const double QuickWords = TextSize.Row, QuickTool = 30, QuickSend = 28, QuickRadius = 16;
    private const double QuickLevelRoom = 380;
    private const char QuickArrow = '\uE74A';

    private SmoothBorder? quickCard;
    private DockPanel quickHeading = null!;
    private TextBlock quickTitle = null!, quickHint = null!, quickArrow = null!;
    private TextBox quickInput = null!;
    private ChipLine quickPicks = null!;
    private InvokeBorder quickHistory = null!, quickSend = null!;
    private (bool Busy, bool Enabled, string Language)? quickSendState;

    private bool InComposer => box != lineBox;

    /// Called on the UI thread after a preference change, including while the launcher is hidden.
    internal void RefreshQuickAiComposer()
    {
        if (Mode != Mode.Chat || InComposer == Settings.Current.QuickAiComposer) return;
        ClosePickers();
        ClosePast(now: true);
        UpdateChrome();
    }

    private void SetQuickLayout()
    {
        bool large = Mode == Mode.Chat && Settings.Current.QuickAiComposer;
        if (large == InComposer) return;
        quickCard ??= BuildQuickComposer();

        // Go supplies the destination's own draft after SetMode. Only a live presentation switch
        // carries text across; a search or another conversation must never inherit a stale question.
        bool carry = Mode == Mode.Chat && nextLine is null;
        var old = box;
        bool focus = old.IsKeyboardFocusWithin || quickCard.IsKeyboardFocusWithin || quickHeading.IsKeyboardFocusWithin
            || hint.IsKeyboardFocusWithin || attachButton.IsKeyboardFocusWithin;
        if (barEdits) DressEditBar();
        (box, placeholder) = large ? (quickInput, quickHint) : (lineBox, lineHint);
        ((Grid)lineBox.Parent).Visibility = large ? Visibility.Collapsed : Visibility.Visible;
        box.Visibility = Mode == Mode.Form || View(Mode).NoLine ? Visibility.Collapsed : Visibility.Visible;
        quickCard.Visibility = quickHeading.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
        past.SetHeaderButton(large ? quickHistory : null);
        if (large) SizeQuickInput();
        else quickPicks.Children.Clear();
        hintKey = null;
        footKey = null;

        bool suppressed = suppressText;
        suppressText = true;
        try
        {
            if (carry) MoveQuickDraft(old, box);
            old.Text = "";
        }
        finally { suppressText = suppressed; }
        if (!carry) return;
        if (!IsActive) boxOnReturn = true;
        else if (focus) FocusBox();
    }

    private static void MoveQuickDraft(TextBox from, TextBox into)
    {
        string text = from.Text;
        int start = from.SelectionStart, end = start + from.SelectionLength;
        if (into.AcceptsReturn) into.Text = FoldedLines.Unfold(text);
        else
        {
            // CRLF occupies two UTF-16 positions but only one in the search line.
            into.Text = FoldedLines.Fold(text);
            start -= text.AsSpan(0, start).Count("\r\n");
            end -= text.AsSpan(0, end).Count("\r\n");
        }
        into.Select(start, end - start);
    }

    private void BoxChanged(object sender, TextChangedEventArgs e)
    {
        if (sender != box) return;
        if (suppressText && Mode == Mode.Chat && !InComposer && box.Text.IndexOfAny(['\r', '\n']) >= 0)
            box.Text = FoldedLines.Fold(box.Text);
        OnText();
    }

    private SmoothBorder BuildQuickComposer()
    {
        quickHeading = new DockPanel();
        quickHistory = QuickButton(G.History, PastChats.Tip, "Ctrl+L", OpenPast);
        DockPanel.SetDock(quickHistory, Dock.Right);
        quickHeading.Children.Add(quickHistory);
        quickTitle = Theme.T("", 14, Theme.P.Text, Theme.Semi);
        quickTitle.Margin = new Thickness(0, 0, 8, 1);
        quickHeading.Children.Add(quickTitle);
        Grid.SetColumn(quickHeading, TypedColumn);
        bar.Children.Add(quickHeading);

        quickInput = new TextBox
        {
            FontFamily = Theme.Sans,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Margin = new Thickness(-2, 0, 0, 0),
            Padding = new Thickness(0, 0, ThinTrack.Reach, 0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Template = ScrollTextBox(),
        };
        quickInput.Resources[Theme.ScrollRoom] = new Thickness();
        InputMethod.SetPreferredImeState(quickInput, InputMethodState.DoNotCare);
        quickInput.TextChanged += BoxChanged;
        quickInput.PreviewKeyDown += OnBoxKey;
        quickHint = Theme.T("", QuickWords, Theme.P.TextFaint);
        quickHint.VerticalAlignment = VerticalAlignment.Top;
        quickHint.IsHitTestVisible = false;
        quickHint.TextWrapping = TextWrapping.Wrap;
        var field = new Grid { Margin = new Thickness(14, 13, 8, 0), Children = { quickHint, quickInput } };

        var tools = new Grid { Margin = new Thickness(6, 0, 9, 8) };
        void Tool(UIElement part, GridLength width)
        {
            Grid.SetColumn(part, tools.ColumnDefinitions.Count);
            tools.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            tools.Children.Add(part);
        }
        Tool(QuickButton(G.Add, Tr("더보기", "More"), "Ctrl+K", OpenActions), GridLength.Auto);
        Tool(QuickButton(G.Attach, Tr("파일과 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), "Ctrl+O", PickFiles), GridLength.Auto);
        quickPicks = new ChipLine { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        Tool(quickPicks, new GridLength(1, GridUnitType.Star));
        quickArrow = Theme.Glyph(QuickArrow, 14, Theme.P.MainInk);
        quickSend = new InvokeBorder(PressQuickSend)
        {
            Width = QuickSend,
            Height = QuickSend,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            CornerRadius = new CornerRadius(8),
            Child = quickArrow,
        };
        quickSend.TakeKeyboard();
        quickSend.TakePointer();
        Tool(quickSend, GridLength.Auto);

        var card = new SmoothBorder
        {
            Background = Theme.P.Pane,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(QuickRadius),
            Margin = new Thickness(14, 6, 14, 14),
            Child = new StackPanel { Children = { field, tools } },
        };
        card.MouseLeftButtonDown += (_, e) =>
        {
            if (!OnButton(e.OriginalSource as DependencyObject, card)) FocusBox();
        };
        quickInput.IsKeyboardFocusedChanged += (_, _) =>
            card.BorderBrush = quickInput.IsKeyboardFocused ? Theme.P.EdgeStrong : Theme.P.CardLine;
        // The editor can otherwise take a shell drop as text before the window's bubbling handler.
        card.PreviewDragOver += (_, e) =>
        {
            if (!IncomingDrop.HasFiles(e.Data)) return;
            e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            e.Handled = true;
        };
        card.PreviewDrop += (_, e) =>
        {
            if (!IncomingDrop.HasFiles(e.Data)) return;
            e.Effects = IncomingDrop.Files(e) is { } paths && TakeDrop(null, paths)
                ? IncomingDrop.Effect(e.AllowedEffects) : DragDropEffects.None;
            e.Handled = true;
        };
        content.RowDefinitions.Add(new RowDefinition());
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(card, 1);
        Grid.SetColumnSpan(card, 2);
        content.Children.Add(card);
        content.SizeChanged += (_, e) =>
        {
            if (!InComposer) return;
            if (e.HeightChanged) SizeQuickInput();
            if ((e.PreviousSize.Width < QuickLevelRoom) != (e.NewSize.Width < QuickLevelRoom))
                foreach (UIElement part in quickPicks.Children)
                    PickChip.Shorten(part, double.PositiveInfinity, level: e.NewSize.Width >= QuickLevelRoom);
        };
        return card;
    }

    private void SizeQuickInput()
    {
        double height = content.ActualHeight;
        quickInput.FontSize = quickHint.FontSize = QuickWords;
        quickInput.MinHeight = height >= 480 ? 53 : 38;
        quickHint.MaxHeight = quickInput.MaxHeight = Math.Clamp(height / 3, quickInput.MinHeight, 148);
    }

    private static InvokeBorder QuickButton(char icon, string tip, string keys, Action run)
    {
        var b = new InvokeBorder(run)
        {
            Width = QuickTool,
            Height = QuickTool,
            VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(8),
            Child = Theme.Glyph(icon, 14, Theme.P.TextDim),
            ToolTip = tip,
        };
        AutomationProperties.SetAcceleratorKey(b, keys);
        b.TakeKeyboard();
        b.TakePointer(plane: true);
        return b;
    }

    private void PaintQuickComposer(bool busy, string? attached)
    {
        quickTitle.Text = attached ?? Tr("AI 채팅", "AI Chat");
        quickTitle.ToolTip = attached;
        bool enabled = busy || attachedImage is not null || attachedFiles.Count != 0 || !string.IsNullOrWhiteSpace(box.Text);
        var state = (busy, enabled, Lang.Code);
        if (quickSendState == state) return;
        if (quickSendState?.Busy != busy) quickSend.PressLook?.Release();
        quickSendState = state;
        if (!enabled && quickSend.IsKeyboardFocused) FocusBox();
        quickSend.IsEnabled = enabled;
        quickSend.Cursor = enabled ? Cursors.Hand : Cursors.Arrow;
        quickSend.Background = enabled ? Theme.P.Main : Theme.P.Tile;
        quickArrow.Foreground = enabled ? Theme.P.MainInk : Theme.P.TextFaint;
        quickArrow.Text = (busy ? G.Stop : QuickArrow).ToString();
        quickArrow.FontSize = busy ? 11 : 14;
        quickSend.ToolTip = busy
            ? Tr("답변 중지 (Ctrl+.). Esc는 홈으로 이동하며 답변은 계속됩니다.", "Stop generating (Ctrl+.). Esc returns to Home while reply continues.")
            : Tr("보내기 (Enter)", "Send (Enter)");
        AutomationProperties.SetName(quickSend, busy ? Tr("답변 중지", "Stop generating") : Tr("보내기", "Send"));
        AutomationProperties.SetAcceleratorKey(quickSend, busy ? "Ctrl+." : "Enter");
    }

    private void PressQuickSend()
    {
        if (!InComposer || Mode != Mode.Chat) return;
        // A reply can end before the next repaint. A press on Stop must never submit the next draft.
        if (quickSendState?.Busy != thread?.Busy) UpdateChrome();
        else if (thread?.Busy == true) StopChat();
        else SendChat();
        FocusBox();
    }
}
