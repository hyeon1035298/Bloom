using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The composer of a started experiment, at the foot of its 실험 채팅 (under the screen when the chat is folded away in a
/// narrow window): the chat composer's look with the session's model (and its level) as chips, 📎 and the send key. What
/// is sent goes into the chat and to the screen (LabView.FollowUp), which asks the session's AI with the result in hand
/// and changes the result in place; its short reply follows in the chat. While the screen runs or answers, the send key
/// is ■ (중지). Hidden while the screen has nothing to be asked (LabView.FollowUpHint null).
internal sealed partial class ChatWindow
{
    private readonly StackPanel labFoot = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel labChips = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly WrapPanel labPending = new() { Visibility = Visibility.Collapsed };
    private readonly List<string> labFiles = new();
    private readonly Grid labRow = new();
    private TextBox labInput = null!;
    private TextBlock labHint = null!, labSendIcon = null!;
    private SmoothBorder labFootCard = null!, labSendKey = null!;
    private FrameworkElement labField = null!, labAttach = null!;
    private CancellationTokenSource? labCts;
    private bool labFootInChat;

    /// The line's height with one line of words in it.
    private const double LabLineHeight = 48;

    /// Around the composer in the chat's column.
    private const double LabChatFootInset = 10;

    private FrameworkElement BuildLabComposer()
    {
        labFoot.Children.Add(labPending);

        labInput = new TextBox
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
            MaxHeight = 120,
            VerticalAlignment = VerticalAlignment.Center,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0, 2, 0, 2),
            Template = Launcher.BareTextBox(),
        };
        labHint = Theme.T("", 13.5, Theme.P.TextFaint);
        labHint.IsHitTestVisible = false;
        labHint.VerticalAlignment = VerticalAlignment.Center;
        labHint.Margin = new Thickness(0, 0, 0, 1);
        var field = new Grid();
        field.Children.Add(labHint);
        field.Children.Add(labInput);
        labField = field;

        labRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        labRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        labRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        labRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        labRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        labRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        labRow.Children.Add(field);
        labRow.Children.Add(labChips);
        var attach = SmallButton(G.Attach, Tr("파일 · 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), _ => LabPickFiles());
        attach.Width = attach.Height = 30;
        attach.VerticalAlignment = VerticalAlignment.Center;
        labAttach = attach;
        labRow.Children.Add(attach);
        labSendIcon = Theme.Glyph(SendArrow, 13, Theme.P.Solid);
        labSendIcon.HorizontalAlignment = HorizontalAlignment.Center;
        labSendIcon.VerticalAlignment = VerticalAlignment.Center;
        labSendKey = new SmoothBorder { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Theme.P.Text, Child = labSendIcon, Cursor = Cursors.Hand, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        labSendKey.MouseLeftButtonUp += (_, e) =>
        {
            LabSend();
            e.Handled = true;
        };
        labRow.Children.Add(labSendKey);

        labFootCard = new SmoothBorder
        {
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Card(12),
            Child = labRow,
            Cursor = Cursors.IBeam,
        };
        labFootCard.MouseLeftButtonDown += (_, _) => labInput.Focus();
        labFoot.Children.Add(labFootCard);
        ArrangeLabComposer(false);

        labInput.TextChanged += (_, _) => labHint.Visibility = labInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        // Ctrl+V of files or a picture is the window's (LabKey), here as anywhere on the lab side
        labInput.PreviewKeyDown += (_, e) =>
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key != Key.Enter || shift || ctrl) return;
            if (labCts is null && labView?.Busy != true) LabSend();
            e.Handled = true;
        };
        return labFoot;
    }

    /// The composer's parts for where it stands: in the chat's narrow column the words have the first line and the chips,
    /// 📎 and the send key go under them; under the screen all are on one line as wide as the reading line.
    private void ArrangeLabComposer(bool inChat)
    {
        labFootInChat = inChat;
        static void Place(UIElement e, int row, int column, int span = 1)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            Grid.SetColumnSpan(e, span);
        }
        if (inChat)
        {
            Place(labField, 0, 0, 4);
            labField.Margin = new Thickness(0, 0, 0, 8);
            Place(labChips, 1, 0);
            labChips.HorizontalAlignment = HorizontalAlignment.Left;
            Place(labAttach, 1, 2);
            Place(labSendKey, 1, 3);
            labRow.MinHeight = 0;
            labRow.Margin = new Thickness(12, 10, 8, 8);
            labFootCard.Margin = new Thickness(LabChatFootInset, 4, LabChatFootInset, LabChatFootInset);
            labPending.Margin = new Thickness(LabChatFootInset, 0, LabChatFootInset, 2);
            labFootCard.MaxWidth = labPending.MaxWidth = double.PositiveInfinity;
            return;
        }
        Place(labField, 0, 0);
        labField.Margin = new Thickness(0, 0, 8, 0);
        Place(labChips, 0, 1);
        Place(labAttach, 0, 2);
        Place(labSendKey, 0, 3);
        labRow.MinHeight = LabLineHeight - 2;
        labRow.Margin = new Thickness(14, 0, 8, 0);
        labFootCard.Margin = new Thickness(24, 4, 24, 14);
        labPending.Margin = new Thickness(24, 0, 24, 2);
        labFootCard.MaxWidth = labPending.MaxWidth = layout.Read;
    }

    /// The composer as the screen is: shown while it can be asked, its words, the session's model chips, ■ while busy.
    private void PaintLabComposer()
    {
        if (labFootCard is null) return; // a screen reported before the composer was made
        var v = labView;
        string? hint = labSide ? v?.FollowUpHint : null;
        labFoot.Visibility = hint is null ? Visibility.Collapsed : Visibility.Visible;
        if (v is null || hint is null) return;
        labHint.Text = hint;
        labHint.Visibility = labInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        LabChips(v.Session);
        bool busy = labCts is not null || v.Busy;
        labSendIcon.Text = (busy ? G.Stop : SendArrow).ToString();
        labSendIcon.FontSize = busy ? 11 : 13;
        labSendKey.ToolTip = busy ? Tr("정지 (Esc)", "Stop (Esc)") : Tr("보내기 (Enter)", "Send (Enter)");
    }

    /// The session's model and, where the model has levels, its level (the lists of LabAiMenu, the session's side only):
    /// a pick changes the session's AI, which the screen asks with from then on, and saves it.
    private void LabChips(LabSession s)
    {
        labChips.Children.Clear();
        string model = AiModels.Normalize(s.Ai.Model);
        void Pick(LabAiChoice ai)
        {
            s.Ai = ai;
            ((ILabHost)this).Saved(s);
        }
        labChips.Children.Add(Chip(AiModels.Name(model), ProviderLogo(model), "lab-model", b => picker.Open(LabAiMenu.Models(s.Ai, false, Pick), b, above: true), Tr("이 실험의 모델", "Model for this experiment")));
        if (!AiModels.HasEffort(model)) return;
        labChips.Children.Add(ChipRule());
        labChips.Children.Add(Chip(AiModels.EffortName(LabAiMenu.Level(s.Ai)), null, "lab-effort", b => picker.Open(LabAiMenu.Levels(s.Ai, Pick), b, above: true), Tr("생각 수준", "Thinking level")));
    }

    /// The words (and the files waiting) to the screen; while it runs or answers, the key stops it instead.
    private async void LabSend()
    {
        if (labView is not { } v) return;
        if (labCts is not null || v.Busy)
        {
            LabStop();
            return;
        }
        string text = labInput.Text.Trim();
        if (text.Length == 0 && labFiles.Count == 0) return;
        var files = labFiles.ToList();
        labFiles.Clear();
        ShowLabFiles();
        labInput.Clear();
        var chat = LabChat.Of(v.Session);
        chat.User(text, files);
        using var cts = new CancellationTokenSource();
        labCts = cts;
        PaintLabComposer();
        try
        {
            chat.Reply(await v.FollowUp(text, files, cts.Token));
        }
        catch (OperationCanceledException)
        {
            // 중지: the screen keeps what it had, the chat shows the step stopped
        }
        catch (Exception e)
        {
            Log.Error("lab follow-up", e);
            chat.Reply(Tr("AI에게 보내지 못했습니다. 다시 시도하세요.", "Could not send to the AI. Please try again."), failed: true);
        }
        finally
        {
            if (ReferenceEquals(labCts, cts)) labCts = null;
            PaintLabComposer();
        }
    }

    /// 중지: the question asked from the composer and the screen's own run.
    private void LabStop()
    {
        labCts?.Cancel();
        labView?.Stop();
        PaintLabComposer();
    }

    /// The files waiting for the next words, as small chips with ✕.
    private void ShowLabFiles()
    {
        labPending.Children.Clear();
        labPending.Visibility = labFiles.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string f in labFiles)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var name = Theme.T(Path.GetFileName(f), 12, Theme.P.Text, Theme.Medium);
            name.MaxWidth = 220;
            name.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(name);
            var x = Theme.Glyph(G.Close, 9, Theme.P.TextFaint);
            x.Margin = new Thickness(8, 1, 0, 0);
            x.VerticalAlignment = VerticalAlignment.Center;
            x.Cursor = Cursors.Hand;
            x.ToolTip = Tr("빼기", "Remove");
            string file = f;
            x.MouseLeftButtonUp += (_, e) =>
            {
                labFiles.Remove(file);
                ShowLabFiles();
                e.Handled = true;
            };
            sp.Children.Add(x);
            labPending.Children.Add(new SmoothBorder { Background = Theme.P.Card, Role = () => Radii.Control(14, 28), Height = 28, Padding = new Thickness(11, 0, 9, 0), Margin = new Thickness(0, 6, 6, 0), Child = sp, ToolTip = f });
        }
    }
}
