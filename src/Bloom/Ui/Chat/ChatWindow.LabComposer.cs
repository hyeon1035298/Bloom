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

/// The composer under an experiment's result: one line in the chat composer's look with the session's model (and its
/// level) as chips, 📎 and the send key. What is sent goes to the screen (LabView.FollowUp), which asks the session's AI
/// with the result in hand and changes the result in place; its short reply shows over the line. While the screen runs
/// or answers, the send key is ■ (중지). Hidden while the screen has nothing to be asked (LabView.FollowUpHint null).
internal sealed partial class ChatWindow
{
    private readonly StackPanel labFoot = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel labChips = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly WrapPanel labPending = new() { Margin = new Thickness(24, 0, 24, 2), Visibility = Visibility.Collapsed };
    private readonly List<string> labFiles = new();
    private readonly TextBlock labReply = Theme.T("", 12.5, Theme.P.TextDim, Theme.Regular, false);
    private TextBox labInput = null!;
    private TextBlock labHint = null!, labSendIcon = null!;
    private SmoothBorder labFootCard = null!, labSendKey = null!;
    private CancellationTokenSource? labCts;

    /// The line's height with one line of words in it.
    private const double LabLineHeight = 48;

    private FrameworkElement BuildLabComposer()
    {
        labReply.TextWrapping = TextWrapping.Wrap;
        labReply.Margin = new Thickness(26, 6, 26, 4);
        labReply.MaxWidth = layout.Read;
        labReply.Visibility = Visibility.Collapsed;
        labFoot.Children.Add(labReply);
        labPending.MaxWidth = layout.Read;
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
        var field = new Grid { Margin = new Thickness(0, 0, 8, 0) };
        field.Children.Add(labHint);
        field.Children.Add(labInput);

        var row = new Grid { MinHeight = LabLineHeight - 2, Margin = new Thickness(14, 0, 8, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(field);
        Grid.SetColumn(labChips, 1);
        row.Children.Add(labChips);
        var attach = SmallButton(G.Attach, Tr("파일 · 사진 첨부 (Ctrl+O)", "Attach files or images (Ctrl+O)"), _ => LabPickFiles());
        attach.Width = attach.Height = 30;
        attach.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(attach, 2);
        row.Children.Add(attach);
        labSendIcon = Theme.Glyph(SendArrow, 13, Theme.P.Solid);
        labSendIcon.HorizontalAlignment = HorizontalAlignment.Center;
        labSendIcon.VerticalAlignment = VerticalAlignment.Center;
        labSendKey = new SmoothBorder { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = Theme.P.Text, Child = labSendIcon, Cursor = Cursors.Hand, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        labSendKey.MouseLeftButtonUp += (_, e) =>
        {
            LabSend();
            e.Handled = true;
        };
        Grid.SetColumn(labSendKey, 3);
        row.Children.Add(labSendKey);

        labFootCard = new SmoothBorder
        {
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Card(12),
            Margin = new Thickness(24, 4, 24, 14),
            MaxWidth = layout.Read,
            Child = row,
            Cursor = Cursors.IBeam,
        };
        labFootCard.MouseLeftButtonDown += (_, _) => labInput.Focus();
        labFoot.Children.Add(labFootCard);

        labInput.TextChanged += (_, _) => labHint.Visibility = labInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        labInput.PreviewKeyDown += (_, e) =>
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0, ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (e.Key == Key.Enter && !shift && !ctrl)
            {
                if (labCts is null && labView?.Busy != true) LabSend();
                e.Handled = true;
            }
            else if (e.Key == Key.V && ctrl && !shift && ChatAttach.FromClipboard() is { } pasted)
            {
                LabTake(pasted);
                e.Handled = true;
            }
        };
        return labFoot;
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
        labSendKey.ToolTip = busy ? Tr("중지 (Esc)", "Stop (Esc)") : Tr("보내기 (Enter)", "Send (Enter)");
    }

    /// The session's model and, where the model has levels, its level: picking one changes the session's AI.
    private void LabChips(LabSession s)
    {
        labChips.Children.Clear();
        string model = s.Ai.Model;
        labChips.Children.Add(Chip(AiModels.Name(model), ProviderLogo(model), "lab-model", b => OpenLabModels(s, b), Tr("이 실험의 모델", "Model for this experiment")));
        if (!AiModels.HasEffort(model)) return;
        labChips.Children.Add(ChipRule());
        labChips.Children.Add(Chip(AiModels.EffortName(LabEffort(s.Ai)), null, "lab-effort", b => OpenLabEfforts(s, b), Tr("생각 수준", "Thinking effort")));
    }

    private static string LabEffort(LabAiChoice ai) => ai.Effort ?? AiModels.Fit(ai.Model, LabAiChoice.Level);

    /// The models of the session's side (as the chat's chip lists them: the side's own account, an API provider's own).
    private static List<string> LabModels(LabAiChoice ai)
    {
        string key = ai.Provider switch
        {
            "claude" or "chatgpt" => ai.Provider + ":" + AiAccounts.Chat(ai.Provider).Id,
            "api" => "api:" + (AiModels.ApiParts(ai.Model)?.provider ?? ""),
            _ => ai.Provider,
        };
        var ids = ChatSides.Models(key);
        if (!ids.Contains(ai.Model)) ids.Insert(0, ai.Model);
        return ids;
    }

    private void OpenLabModels(LabSession s, FrameworkElement chip)
    {
        var items = LabModels(s.Ai).Select(m => new PickerItem(AiModels.Name(m), Checked: m == s.Ai.Model, Run: () =>
        {
            s.Ai = s.Ai with { Model = m, Effort = AiModels.HasEffort(m) ? AiModels.Fit(m, LabEffort(s.Ai)) : null };
            ((ILabHost)this).Saved(s);
        })).ToList();
        picker.Open(items, chip, above: true);
    }

    private void OpenLabEfforts(LabSession s, FrameworkElement chip)
    {
        string now = LabEffort(s.Ai);
        var items = AiModels.Efforts(s.Ai.Model).Select(e => new PickerItem(AiModels.EffortName(e), Checked: e == now, Run: () =>
        {
            s.Ai = s.Ai with { Effort = e };
            ((ILabHost)this).Saved(s);
        })).ToList();
        picker.Open(items, chip, above: true);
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
        Reply(null);
        using var cts = new CancellationTokenSource();
        labCts = cts;
        PaintLabComposer();
        try
        {
            string? said = await v.FollowUp(text, files, cts.Token);
            if (ReferenceEquals(v, labView)) Reply(said);
        }
        catch (OperationCanceledException)
        {
            // 중지: the screen keeps what it had
        }
        catch (Exception e)
        {
            Log.Error("lab follow-up", e);
            if (ReferenceEquals(v, labView)) Reply(Tr("AI에게 보내지 못했습니다. 다시 시도하세요.", "Could not send to the AI. Please try again."), true);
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

    /// The screen's short reply over the line (null clears it); `failed` in the danger colour.
    private void Reply(string? text, bool failed = false)
    {
        labReply.Text = text ?? "";
        labReply.Foreground = failed ? Theme.P.Danger : Theme.P.TextDim;
        labReply.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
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
