using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The search line's lead, chip and hints, and the footer, for each view.
internal sealed partial class Launcher
{
    // What the lead, the chips at the search line's right and the footer were last built from. UpdateChrome runs on every
    // selection move and every streamed piece: each of the three is built again only when its key changed, and each is
    // built from its key alone, so what stays on screen is what the key says. null = build it whatever it shows.
    private LeadKind? leadKey;
    private HintKey? hintKey;
    private FootKey? footKey;

    private enum LeadKind { Sparkle, Search, Back }

    /// The chips at the search line's right: the view and the language, then what that view's chips say. Chat: `Busy`
    /// (■ 중지) or the model chip's `Label`, and `Thread` while its session runs (세션 종료). Files: the kind. Clipboard: the
    /// tab. Home: `Thread` while the quick AI waits there, `Busy` while it answers, its title in `Label`.
    private readonly record struct HintKey(Mode View, string Lang, bool Busy = false, string? Label = null, ChatThread? Thread = null);

    /// The footer's hints: the view and the language, then what that view's footer says. Chat: `Busy`. A form: its last
    /// field (`LastField`), past its first (`Stepped`). A list: the selected row's `Primary` action (null: none), and
    /// on the empty home the layout button (`HomeEdit`), which reads 편집 완료 while `Editing`.
    internal readonly record struct FootKey(Mode View, string Lang, bool Busy = false, bool LastField = false, bool Stepped = false, string? Primary = null, bool HomeEdit = false, bool Editing = false);

    /// The chrome built anew whatever it shows: its colours are set as its parts are built (a new theme).
    private void RebuildChrome()
    {
        leadKey = null;
        hintKey = null;
        footKey = null;
        UpdateChrome();
    }

    private void UpdateChrome()
    {
        string ph;
        string? chipLabel = null;
        bool busy = false;
        ResultItem? item = null;
        switch (Mode)
        {
            case Mode.Chat:
                chipLabel = attachedImage is not null ? Tr("화면 · Bloom Lens", "Screen · Bloom Lens") : attachedFiles.Count > 0 ? Tr($"첨부 {attachedFiles.Count}개", $"{attachedFiles.Count} attached") : attachment is { } a ? (a.url.Length > 0 ? Tr($"페이지 · {ClipText(a.title, 16)}", $"Page · {ClipText(a.title, 16)}") : ClipText(a.title, 16)) : null;
                busy = thread?.Busy == true;
                ph = attachedImage is not null ? Tr("이 화면에 대해 물어보세요 (비우고 Enter = 설명해 줘)", "Ask about this screen (press Enter empty to describe)")
                    : attachedFiles.Count > 0 ? Tr("첨부한 파일에 대해 물어보세요", "Ask about the attached files")
                    : thread is { Messages.Count: > 0 } ? Tr("이어서 묻기…", "Ask a follow-up…") : Tr("무엇이든 물어보세요…", "Ask anything…");
                quickUnseen = false;
                footContext.Text = thread is { Messages.Count: > 0 } ? thread.Title : Tr("AI 채팅", "AI Chat"); // trimmed to the footer's room
                work.Working = busy;
                break;
            case Mode.Form:
                chipLabel = form?.Title;
                ph = form?.Current.Hint ?? "";
                footContext.Text = form is { } fs ? $"{fs.Title} · {fs.Current.Label}" : "";
                break;
            default:
                var spec = View(Mode);
                chipLabel = spec.Chip();
                ph = spec.Placeholder();
                item = Selected;
                footContext.Text = spec.Context();
                break;
        }
        var leadNow = Mode switch { Mode.Chat => LeadKind.Sparkle, Mode.Root => LeadKind.Search, _ => LeadKind.Back };
        if (leadNow != leadKey)
        {
            leadKey = leadNow;
            lead.Content = leadNow switch
            {
                LeadKind.Sparkle => Theme.Sparkle(17, Theme.P.Accent),
                LeadKind.Search => Theme.Glyph(G.Search, 17, Theme.P.TextFaint),
                _ => Back(),
            };
        }
        var hintNow = HintNow(busy);
        if (hintNow != hintKey)
        {
            hintKey = hintNow;
            BuildHint(hintNow);
        }
        var footNow = FootOf(Mode, Core.Lang.Code, busy, form, item, box.Text.Length == 0, HomeEditing);
        if (footNow != footKey)
        {
            footKey = footNow;
            BuildFoot(footNow);
        }
        CornerButtons();
        placeholder.Text = ph;
        placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        chip.Visibility = chipLabel is null ? Visibility.Collapsed : Visibility.Visible;
        chipText.Text = chipLabel ?? "";
    }

    private HintKey HintNow(bool busy)
    {
        string lang = Core.Lang.Code;
        switch (Mode)
        {
            case Mode.Chat:
                string? model = null;
                if (!busy)
                {
                    string curModel = CurrentModel;
                    string level = Ai.AiModels.HasEffort(curModel) ? " · " + T3ModelMenu.LevelName(thread is null ? Ai.AiModels.DefaultEffort(curModel) : Chats.EffortOf(thread)) : "";
                    model = (Ai.AiModels.IsT3(curModel) ? host.Chats.T3.ModelLabel(curModel) : Engine.ModelName(curModel) + T3ModelMenu.SpeedLabel(thread)) + level;
                }
                return new(Mode.Chat, lang, busy, model, thread is not null && host.Chats.IsLive(thread) ? thread : null);
            case Mode.Files:
                return new(Mode.Files, lang, Label: Engine.FileKind(fileKind).name);
            case Mode.Clipboard:
                return new(Mode.Clipboard, lang, Label: clipTab);
            case Mode.Root when QuickPending:
                return new(Mode.Root, lang, thread!.Busy, thread.Title, thread);
            default:
                return new(Mode, lang);
        }
    }

    private void BuildHint(HintKey k)
    {
        hint.Children.Clear();
        switch (k.View)
        {
            case Mode.Chat:
                // few chips, so what is typed keeps the room: [■ 정지] while it answers, else [model · level ▾] (PickModel),
                // then [세션 종료] while its CLI runs; 새 대화 is in the footer, 📎 at the bar's end
                if (k.Busy)
                {
                    var stop = HeadChip("■  " + Tr("중지", "Stop"), StopChat, true);
                    stop.ToolTip = Tr("답변 중지 (Ctrl+.) · Esc는 홈으로 이동하며 답변은 계속됩니다.", "Stop generating (Ctrl+.) · Esc returns to Home while reply continues.");
                    hint.Children.Add(stop);
                }
                else
                {
                    var modelChip = HeadChip(k.Label + "  ▾", PickModel);
                    modelChip.ToolTip = Tr("모델 · 생각 수준 (Ctrl+M · Ctrl+E · Ctrl+Shift+M AI 전환)", "Model · Thinking Level (Ctrl+M · Ctrl+E · Ctrl+Shift+M Switch AI)");
                    hint.Children.Add(modelChip);
                }
                if (k.Thread is { } live)
                {
                    var endChip = HeadChip(Tr("세션 종료", "End session"), () =>
                    {
                        host.Chats.EndSession(live);
                        ShowChat(host.Chats.New());
                        ShowToast(Tr("세션 종료 · 새 대화 열림 · 지난 대화 기록 유지", "Session ended · New chat started · Chat history saved"));
                    });
                    endChip.Margin = new Thickness(6, 0, 0, 0);
                    endChip.ToolTip = Tr("대화 메모리를 해제하고 새 대화를 엽니다. 대화 기록은 유지됩니다.", "Unloads chat memory and opens a new chat. Chat history is kept.");
                    hint.Children.Add(endChip);
                }
                break;
            case Mode.Files:
                hint.Children.Add(HeadChip(k.Label + "  ▾", PickFileKind));
                break;
            case Mode.Clipboard:
                hint.Children.Add(ClipTabs());
                break;
            case Mode.Root when k.Thread is { } pending:
                var back = HeadChip("✦  " + (k.Busy ? Tr("빠른 AI 답변 작성 중 · Tab", "Quick AI replying · Tab") : Tr("빠른 AI 답변 완료 · Tab", "Quick AI reply ready · Tab")), () => ShowChat(pending), true);
                back.ToolTip = ClipText(k.Label ?? "", 60);
                hint.Children.Add(back);
                break;
        }
    }

    /// The footer's key for a view: `selected` is the list's row (its Enter action leads the footer), `emptyBox` the
    /// search line with nothing typed.
    internal static FootKey FootOf(Mode view, string lang, bool busy, FormSpec? form, ResultItem? selected, bool emptyBox, bool homeEditing) => view switch
    {
        Mode.Chat => new(view, lang, Busy: busy),
        Mode.Form => new(view, lang, LastField: form is { } f && f.Step == f.Fields.Count - 1, Stepped: form is { Step: > 0 }),
        _ => new(view, lang, Primary: selected is { Run: not null, PrimaryLabel.Length: > 0 } ? selected.PrimaryLabel : null,
            HomeEdit: view == Mode.Root && emptyBox, Editing: view == Mode.Root && emptyBox && homeEditing),
    };

    private void BuildFoot(FootKey k)
    {
        footRight.Children.Clear();
        switch (k.View)
        {
            case Mode.Chat:
                if (k.Busy) Foot(Tr("중지", "Stop"), "Ctrl+.", StopChat);
                else Foot(Tr("보내기", "Send"), "Enter");
                Divider();
                Foot(Tr("홈", "Home"), "Esc");
                Divider();
                Foot(Tr("새 대화", "New chat"), "Ctrl+N", () => ShowChat(host.Chats.New()));
                Divider();
                Foot(Tr("더보기", "More"), "Ctrl+K", OpenActions);
                break;
            case Mode.Form:
                Foot(k.LastField ? Tr("저장", "Save") : Tr("다음", "Next"), "Enter");
                Divider();
                Foot(k.Stepped ? Tr("이전", "Previous") : Tr("취소", "Cancel"), k.Stepped ? "Backspace" : "Esc");
                break;
            default:
                if (k.Primary is { } primary)
                {
                    Foot(primary, "Enter");
                    Divider();
                }
                Foot(Tr("더보기", "More"), "Ctrl+K");
                if (k.HomeEdit)
                {
                    Divider();
                    footRight.Children.Add(HomeEditButton(k.Editing));
                }
                break;
        }
    }

    /// A small clickable chip at the right of the search line (the chat's model and level); `accent` for one that
    /// stands for something going on (■ 정지, the quick AI still answering).
    private static Border HeadChip(string label, Action click, bool accent = false)
    {
        var chip = new SmoothBorder
        {
            Child = Theme.Label(label, 12, accent ? Theme.P.AccentText : Theme.P.TextDim, Theme.Medium, inBorder: true),
            Background = accent ? Theme.P.AccentSoft : Theme.P.Tile,
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(8, 2, 8, 3),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        chip.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return chip;
    }

    private FrameworkElement Back()
    {
        var g = Theme.Glyph('', 14, Theme.P.TextDim);
        var b = new SmoothBorder { Child = g, Width = 22, Height = 22, CornerRadius = Radii.Control(6, 22), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            Go(Mode.Root);
            e.Handled = true;
        };
        return b;
    }

    private static string ClipText(string s, int n) => s.Length > n ? s[..n] + "…" : s;

    /// A footer hint: its key caps and what they do; with `click` the pair is a button too (■ 정지).
    private void Foot(string label, string keys, Action? click = null)
    {
        var caps = Keys.Caps(keys);
        var t = Theme.T(label, 12, Theme.P.TextDim, Theme.Medium, false);
        t.Margin = new Thickness(6, 0, 0, 0);
        if (click is null)
        {
            footRight.Children.Add(caps);
            footRight.Children.Add(t);
            return;
        }
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(caps);
        sp.Children.Add(t);
        var b = new SmoothBorder { Child = sp, CornerRadius = Radii.Control(6), Padding = new Thickness(2, 2, 6, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        footRight.Children.Add(b);
    }

    /// The home's layout button (footer, right end): 홈 편집 ↔ 편집 끝 (Ctrl+E).
    private FrameworkElement HomeEditButton(bool on)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(on ? G.Check : '\uE70F', 11, on ? Theme.P.AccentInk : Theme.P.TextDim);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 5, 0);
        sp.Children.Add(g);
        sp.Children.Add(Theme.T(on ? Tr("편집 완료", "Done") : Tr("홈 편집", "Edit Home"), 12, on ? Theme.P.AccentInk : Theme.P.TextDim, Theme.Medium, false));
        var b = new SmoothBorder
        {
            Child = sp,
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(8, 3, 9, 4),
            Background = on ? Theme.P.Accent : Theme.P.Key,
            Cursor = Cursors.Hand,
            ToolTip = on ? Tr("편집 완료 (Esc · Ctrl+E)", "Finish Editing (Esc · Ctrl+E)") : Tr("홈 화면 블록 순서 · 숨기기 (Ctrl+E)", "Reorder or hide Home blocks (Ctrl+E)"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (!on)
        {
            b.MouseEnter += (_, _) => b.Background = Theme.P.Selected;
            b.MouseLeave += (_, _) => b.Background = Theme.P.Key;
        }
        b.MouseLeftButtonUp += (_, e) =>
        {
            ToggleHomeEdit();
            e.Handled = true;
        };
        return b;
    }

    private void Divider() => footRight.Children.Add(new System.Windows.Shapes.Ellipse { Width = 3, Height = 3, Fill = Theme.P.TextFaint, Opacity = 0.7, Margin = new Thickness(11, 0, 11, 0), VerticalAlignment = VerticalAlignment.Center });
}
