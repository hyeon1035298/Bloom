using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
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

    private enum LeadKind { Sparkle, Search, Back, Edit, Cancel }

    /// The chips at the search line's right: the view and the language, then what that view's chips say. Chat: `Busy`
    /// (■ 중지) or its two chips (Launcher.ChatChips.cs): the model in `Label`, whose it is (`Ai`, AiMark.KindOf), its
    /// thinking `Level`, the `Folder`, whether that can still be chosen (`Draft`) and which picker is `Open`; and `Thread`
    /// while its session runs (세션 종료). Files: the kind. Clipboard: the tab. Home: `Thread` while the quick AI waits
    /// there, `Busy` while it answers, its title in `Label`. While the home is edited (`Edits`): the columns `Picked` and
    /// those that show, and whether there is a change to take back (Launcher.HomeEditBar.cs).
    private readonly record struct HintKey(Mode View, string Lang, bool Busy = false, string? Label = null, ChatThread? Thread = null, string? Ai = null,
        string? Level = null, string? Folder = null, bool Draft = false, PickerKind Open = PickerKind.None, bool Edits = false, bool CanUndo = false, bool CanRedo = false, bool CanTidy = false)
    {
        public bool Resume { get; init; } // only an empty search returns to the pending answer on Tab
    }

    /// The footer's hints: the view and the language, then what that view's footer says. Chat: `Busy`. A form: whether
    /// Esc is about to close it. A list: the selected row's `Primary` action (null: none), and
    /// on the empty home the layout button (`HomeEdit`), which reads 편집 완료 while `Editing`. A search beside its preview
    /// (`Beside`) has room for how to move and for Tab, while the line can be asked (`Ask`). `Arrows`: nothing is typed
    /// in a view whose arrow keys do something of their own (ViewSpec.Arrows). `Writes`: the keyboard is in a note's text,
    /// where Enter and the arrows are the text's.
    internal readonly record struct FootKey(Mode View, string Lang, bool Busy = false, bool Closing = false, string? Primary = null, bool HomeEdit = false, bool Editing = false, bool Beside = false, bool Ask = false, bool Arrows = false, bool Empty = false, bool More = false, bool Recall = false, bool Writes = false);

    /// The chrome built anew whatever it shows: its colours are set as its parts are built (a new theme).
    private void RebuildChrome()
    {
        leadKey = null;
        hintKey = null;
        footKey = null;
        tabsOf = null;
        UpdateChrome();
    }

    private void UpdateChrome()
    {
        if (glimpse) return;
        SetQuickLayout();
        FitWorkspace();
        ShowDrawer();
        string ph;
        string? chipLabel = null;
        bool busy = false;
        ResultItem? item = null;
        switch (Mode)
        {
            case Mode.Chat:
                chipLabel = attachedImage is not null ? Tr("화면, Bloom Lens", "Screen, Bloom Lens") : attachedFiles.Count > 0 ? Tr($"첨부 {attachedFiles.Count}개", $"{attachedFiles.Count} attached") : attachment is { } a ? (a.url.Length > 0 ? Tr($"페이지, {ClipText(a.title, 16)}", $"Page, {ClipText(a.title, 16)}") : ClipText(a.title, 16)) : null;
                busy = thread?.Busy == true;
                ph = attachedImage is not null ? Tr("이 화면에 대해 물어보세요 (비우고 Enter = 설명해 줘)", "Ask about this screen (press Enter empty to describe)")
                    : attachedFiles.Count > 0 ? Tr("첨부한 파일에 대해 물어보세요", "Ask about the attached files")
                    : thread is { Messages.Count: > 0 } ? Tr("이어서 묻기", "Ask a follow-up") : Tr("무엇이든 물어보세요", "Ask anything");
                quickUnseen = false;
                footContext.Text = thread is { Messages.Count: > 0 } ? thread.Title : InComposer ? "Bloom" : Tr("AI 채팅", "AI Chat");
                if (InComposer)
                {
                    PaintQuickComposer(busy, chipLabel);
                    chipLabel = null;
                }
                work.Working = busy;
                break;
            case Mode.Form:
                chipLabel = form?.Title;
                ph = "";
                footContext.Text = form?.Closing == true ? Tr("Esc를 한 번 더 누르면 닫힙니다", "Press Esc again to close") : form?.Title ?? "";
                break;
            default:
                var spec = View(Mode);
                chipLabel = spec.Chip();
                ph = EditsInside || EditShelf ? Tr("홈 편집", "Edit Home") : spec.Placeholder();
                item = Selected;
                footContext.Text = spec.Context();
                break;
        }
        var leadNow = Mode switch { Mode.Chat when !InComposer => LeadKind.Sparkle, Mode.Root => EditsInside ? LeadKind.Edit : LeadKind.Search, Mode.Form => LeadKind.Cancel, _ => LeadKind.Back };
        if (leadNow != leadKey)
        {
            leadKey = leadNow;
            lead.Content = leadNow switch
            {
                LeadKind.Sparkle => Theme.Sparkle(18, Theme.P.Accent),
                LeadKind.Search => Theme.Glyph(G.Search, 18, Theme.P.TextDim),
                LeadKind.Edit => Theme.Glyph(G.Pen, 18, Theme.P.TextDim),
                _ => Back(),
            };
        }
        DressEditBar();
        // before the choices after the words, which are as many as these leave room for
        CornerButtons();
        chip.Visibility = chipLabel is null || HasToolHeading ? Visibility.Collapsed : Visibility.Visible;
        chipText.Text = chipLabel ?? "";
        var hintNow = HintNow(busy);
        if (hintNow != hintKey)
        {
            bool held = hint.IsKeyboardFocusWithin || InComposer && quickPicks.IsKeyboardFocusWithin;
            hintKey = hintNow;
            BuildHint(hintNow);
            if (Mode == Mode.Chat) FitField();
            if (held) FocusBox();
        }
        bool beside = ResultsBeside;
        var footNow = FootOf(Mode, Core.Lang.Code, busy, form, item, box.Text.Length == 0, HomeEditing, beside, beside && item?.Id != Engine.AskId && CanAsk) with { Arrows = box.Text.Length == 0 && View(Mode).Arrows is not null };
        namedStrip = StripBelow;
        if (footNow.HomeEdit && !footNow.Editing && recall.Any) footNow = footNow with { Recall = true };
        if (namedStrip && item is not null && footNow.Primary is not null) footNow = footNow with { Primary = NamedPrimary(item, hidden: true) };
        if (emptyWords is { } words) footNow = new(Mode, Core.Lang.Code, Primary: words.Steps is [var first, ..] ? first.Title : null, Empty: true);
        if (hosted is CalcTool { Answers: true }) footNow = footNow with { Primary = Tr("결과 복사", "Copy result") };
        if (WritesNote) footNow = new(Mode, Core.Lang.Code, Writes: true);
        // no file to choose until they come: the keys named stay for that moment, rather than go and come back
        bool coming = item is null && FilesOnTheirWay && footKey?.View == Mode;
        if (footNow != footKey && !coming)
        {
            if (footRight.IsKeyboardFocusWithin) FocusBox();
            footKey = footNow;
            BuildFoot(footNow);
        }
        PageNames();
        ShowPastTab();
        string name = Mode == Mode.Form && footContext.Text.Length > 0 ? footContext.Text : ph;
        if (AutomationProperties.GetName(box) != name) AutomationProperties.SetName(box, name);
        placeholder.Text = ph;
        placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SyncWorkspace();
        FollowHome();
    }

    private HintKey HintNow(bool busy)
    {
        string lang = Core.Lang.Code;
        switch (Mode)
        {
            case Mode.Chat:
                return ChatHint(lang, busy);
            case Mode.Files:
                return new(Mode.Files, lang, Label: Engine.FileKind(fileKind).name);
            case Mode.Clipboard:
                return new(Mode.Clipboard, lang, Label: clipTab, Folder: clipKind);
            case Mode.Root when EditsInside || EditShelf:
                return new(Mode.Root, lang, Edits: true, CanUndo: Core.HomeHistory.Any, CanRedo: Core.HomeHistory.CanRedo, CanTidy: TidyPage() is not null);
            case Mode.Root when QuickPending:
                return new(Mode.Root, lang, thread!.Busy, thread.Title, thread) { Resume = !HomeEditing && string.IsNullOrWhiteSpace(box.Text) };
            default:
                return new(Mode, lang);
        }
    }

    private void BuildHint(HintKey k)
    {
        hint.Children.Clear();
        if (InComposer) quickPicks.Children.Clear();
        switch (k.View)
        {
            case Mode.Chat:
                // few chips, so what is typed keeps the room: [■ 답변 중지] while it answers, else [folder ▾] [model level ▾],
                // then [세션 종료] while its CLI runs; 새 대화 is in the footer, 📎 at the bar's end, pinning in 더보기
                if (k.Busy && !InComposer)
                {
                    var stop = HeadChip.Make(Tr("답변 중지", "Stop generating"), StopChat, Theme.Glyph(G.Stop, 11, Theme.P.AccentText), accent: true);
                    stop.ToolTip = Tr("답변 중지 (Ctrl+.). Esc는 홈으로 이동하며 답변은 계속됩니다.", "Stop generating (Ctrl+.). Esc returns to Home while reply continues.");
                    hint.Children.Add(stop);
                }
                else if (!k.Busy) ChatChips(k);
                if (k.Thread is { } live)
                {
                    var endChip = HeadChip.Make(Tr("세션 종료", "End session"), () =>
                    {
                        host.Chats.EndSession(live);
                        ShowChat(host.Chats.New());
                        ShowToast(Tr("세션을 끝내고 새 대화를 열었습니다. 지난 대화 기록은 남습니다", "Session ended and new chat started. Chat history is kept"));
                    });
                    endChip.Margin = new Thickness(HeadChip.Gap, 0, 0, 0);
                    endChip.ToolTip = Tr("대화 메모리를 해제하고 새 대화를 엽니다. 대화 기록은 유지됩니다.", "Unloads chat memory and opens a new chat. Chat history is kept.");
                    hint.Children.Add(endChip);
                }
                break;
            case Mode.Files:
                hint.Children.Add(FileTabs());
                break;
            case Mode.Emoji:
                hint.Children.Add(gridTabs);
                FitGridTabs();
                break;
            case Mode.Clipboard:
                hint.Children.Add(ClipTabs());
                if (!OnSnippets) hint.Children.Add(ClipFilter());
                break;
            case Mode.Calc when hosted is CalcTool calc:
                hint.Children.Add(calc.Edits);
                break;
            case Mode.Root when k.Edits:
                BuildEditHint(k);
                break;
            case Mode.Root when k.Thread is { } pending:
                var back = HeadChip.Make(k.Busy ? Tr("빠른 AI 답변 작성 중", "Quick AI replying") : Tr("빠른 AI 답변 완료", "Quick AI reply ready"),
                    () => { if (!actions.IsOpen) ShowChat(pending); }, Theme.Sparkle(13, Theme.P.AccentText), accent: true, keys: k.Resume ? "Tab" : null);
                back.SetResourceReference(VisibilityProperty, ActionPanel.ResultHints);
                back.ToolTip = ClipText(k.Label ?? "", 60);
                hint.Children.Add(back);
                break;
        }
    }

    /// The footer's key for a view: `selected` is the list's row (its Enter action leads the footer), `emptyBox` the
    /// search line with nothing typed.
    internal static FootKey FootOf(Mode view, string lang, bool busy, FormSpec? form, ResultItem? selected, bool emptyBox, bool homeEditing, bool beside = false, bool ask = false) => view switch
    {
        Mode.Chat => new(view, lang, Busy: busy),
        Mode.Form => new(view, lang, Closing: form?.Closing == true),
        _ => new(view, lang, Primary: selected is { Run: not null, PrimaryLabel.Length: > 0 } ? beside ? NamedPrimary(selected) : selected.PrimaryLabel : null,
            HomeEdit: view == Mode.Root && emptyBox, Editing: view == Mode.Root && emptyBox && homeEditing, Beside: beside, Ask: ask,
            More: selected is { MoreActions: not null } or { Pinnable: true } or { Run: not null }),
    };

    private void BuildFoot(FootKey k)
    {
        footRight.Children.Clear();
        if (k.Empty)
        {
            if (k.Primary is { } step) Foot(step, "Enter", () => RunEnter(null));
            else Foot(Tr("뒤로", "Back"), "Esc", BackFromList);
            return;
        }
        switch (k.View)
        {
            case Mode.Chat:
                if (InComposer) Foot(Tr("줄 바꿈", "New line"), "Shift+Enter", gives: 3);
                else if (k.Busy) Foot(Tr("답변 중지", "Stop generating"), "Ctrl+.", StopChat);
                else Foot(Tr("보내기", "Send"), "Enter");
                Foot(Tr("홈", "Home"), "Esc", gives: 1);
                Foot(Tr("새 대화", "New chat"), "Ctrl+N", () => ShowChat(host.Chats.New()), gives: 2);
                Foot(Tr("더보기", "More"), "Ctrl+K", OpenActions);
                break;
            case Mode.Form:
                if (!k.Closing)
                {
                    Foot(Tr("다음 칸", "Next field"), "Tab", gives: 1);
                    Foot(Tr("저장", "Save"), "Ctrl+Enter");
                }
                Foot(Tr("취소", "Cancel"), "Esc");
                break;
            case Mode.Notes when k.Writes:
                Foot(Tr("뒤로", "Back"), "Esc", FocusBox);
                Foot(Tr("더보기", "More"), "Ctrl+K", OpenActions);
                break;
            case Mode.Root when k.Editing:
                BuildEditFoot();
                break;
            default:
                if (k.Arrows && View(k.View).Arrows is { } arrows) Foot(arrows.What(), arrows.Keys, gives: 2);
                if (k.Primary is { } primary)
                {
                    // a list alone beside its preview: moving through it is what one does there
                    if (View(k.View).BothWays) Foot(Tr("고르기", "Select"), "Left+Right+Up+Down", gives: 1);
                    else if (View(k.View).Split || k.Beside) Foot(Tr("고르기", "Select"), "Up+Down", gives: 1);
                    Foot(primary, "Enter", () => RunEnter(null), gives: 6);
                }
                if (k.Recall) Foot(Tr("기록", "History"), "Ctrl+Up", () =>
                {
                    if (Recall(Key.Up, ModifierKeys.Control)) FocusBox();
                }, gives: 2);
                if (AtHome && Core.HomeBook.Count > 1 && ActualWidth >= 810)
                    Foot(Tr("다음 쪽", "Next page"), "Ctrl+Tab", () => AnotherPage(1), gives: 3);
                if (k.Ask) Foot(Tr("AI에게 묻기", "Ask AI"), "Tab", () => AskFromLine(false), gives: 4);
                if (k.More) Foot(Tr("더보기", "More"), "Ctrl+K", OpenActions, gives: 5);
                if (k.HomeEdit) footRight.Children.Add(HomeEditButton(false));
                break;
        }
    }

    /// The way back to the home, in the lead's place: its press area is a button's, past the lead's box on every side.
    private FrameworkElement Back()
    {
        var g = BackArrow.Make();
        void BackToList()
        {
            if (Mode == Mode.Form) CancelForm();
            else Go(Mode.Root);
        }
        var b = new InvokeBorder(BackToList) { Child = g, Width = BarButtonSize, Height = BarButtonSize, Margin = new Thickness((LeadWidth - BarButtonSize) / 2), CornerRadius = Radii.Control(BarButtonSize), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        AutomationProperties.SetName(b, Mode == Mode.Form ? Tr("취소", "Cancel") : Tr("홈", "Home"));
        b.TakeKeyboard();
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            BackToList();
            e.Handled = true;
        };
        return b;
    }

    private static string ClipText(string s, int n) => s.Length > n ? s[..n] + "…" : s;

    /// An Auto column would let the hints go on past the window's side: told their room, the least of them give way. While
    /// the home is edited the pages' names keep theirs, but for the words about what is in the hand.
    private void FitFooter()
    {
        double start = HomeEditing && inHand is not { GivenUp: false } && pageStrip is { IsVisible: true } s ? Math.Min(s.ExtentWidth, PagesRoom) + s.Margin.Left + s.Margin.Right : footContext.Margin.Left;
        footRight.MaxWidth = Math.Max(0, foot.ActualWidth - footStart.ActualWidth - start);
    }

    /// A footer hint (KeyHint), a gap after the one before it; with `click` the pair is a button too
    /// (중지), whose lit plane goes past it on both sides. `gives`: its turn to go where the footer has no room for all
    /// (HeadEnd), 1 first; 0 stays.
    private void Foot(string label, string keys, Action? click = null, int gives = 0)
    {
        double gap = footRight.Children.Count == 0 ? 0 : LauncherSpace.HintGap;
        var sp = KeyHint.Make(label, keys);
        if (click is null)
        {
            sp.Margin = new Thickness(gap, 0, 0, 0);
            HeadEnd.SetGives(sp, gives);
            footRight.Children.Add(sp);
            return;
        }
        const double past = 6;
        var b = new InvokeBorder(() =>
        {
            if (!actions.IsOpen && !FilesOnTheirWay) click();
        })
        { Child = sp, CornerRadius = Radii.Control(26), Padding = new Thickness(past, 4, past, 4), Margin = new Thickness(gap - past, 0, -past, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetAcceleratorKey(b, keys);
        b.TakeKeyboard();
        b.TakePointer(plane: true);
        HeadEnd.SetGives(b, gives);
        footRight.Children.Add(b);
    }

    /// The home's layout button (footer, right end): 홈 편집, and 편집 완료 while it is on (Ctrl+E). With the panel out, which
    /// has a 완료 of its own, it looks as it always does.
    private SmoothBorder HomeEditButton(bool on)
    {
        const double height = 28;
        bool ends = on && (panel is null || EditShelf);
        bool neutral = ends && EditShelf && !Theme.P.ContrastTheme;
        var ink = neutral ? Theme.P.Solid : ends ? Theme.P.MainInk : Theme.P.Text;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(ends ? G.Check : G.Pen, 13, ink);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 0, 7, 0);
        sp.Children.Add(g);
        string label = ends ? Tr("편집 완료", "Done") : Tr("홈 편집", "Edit Home");
        sp.Children.Add(Theme.Label(label, 13, ink, neutral ? Theme.Semi : Theme.Regular, inBorder: true));
        var b = new InvokeBorder(ToggleHomeEdit)
        {
            Child = sp,
            Height = height,
            CornerRadius = Radii.Control(height),
            Padding = new Thickness(8, 0, 10, 0),
            // a piece of glass ends where the plates over it do, words where theirs do
            Margin = neutral ? new Thickness(8, 0, 0, 0) : new Thickness(LauncherSpace.HintGap, 0, FramePiece.Are ? HomePlate.Edge - LauncherSpace.Side : 0, 0),
            Cursor = Cursors.Hand,
            ToolTip = on ? Tr("편집 완료 (Esc, Ctrl+E)", "Finish editing (Esc, Ctrl+E)") : Tr("홈 화면 블록 순서와 숨기기 (Ctrl+E)", "Reorder or hide Home blocks (Ctrl+E)"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetAcceleratorKey(b, "Ctrl+E");
        b.TakeKeyboard();
        if (ends) b.Background = neutral ? Theme.P.Text : Theme.P.Main;
        else ButtonLook.Chip(b);
        b.MouseLeftButtonUp += (_, e) =>
        {
            ToggleHomeEdit();
            e.Handled = true;
        };
        return b;
    }
}
