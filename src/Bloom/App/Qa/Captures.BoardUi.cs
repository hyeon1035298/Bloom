using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.OpenUi;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-ui`: live cards on a board window off the screen, made from fixed OpenUI Lang programs with
/// BoardUiOps (no AI, no MCP). The checklist of the approved look beside an image card with its work card
/// (board-ui-1-scene); one check box pressed through its automation peer, Ctrl+Z on it, 모두 해제 and the agent button
/// pressed the same way, each with the Progress value and the stored ui.state read back from the board; a change from
/// the agent arriving while the memo is typed in; a pen stroke across the card (board-ui-2-pen); 50%, 200% and 30%
/// where the card is its picture (board-ui-3..5); a gallery card with every component (board-ui-6-gallery) and its
/// local actions through a recorder (no browser, no clipboard); the first scene in 기본 and 이슬, dark and light
/// (board-ui-7-*); the PNG export (board-ui-8-export); then the AI chat's live card and an external agent's card on a
/// second board (Captures.BoardUiChat.cs, board-ui-9..12). A control the renderer does not draw yet is logged as
/// missing and its step skipped. What each step found is in board-ui.txt.
internal static partial class Captures
{
    /// View height the whole gallery card leaves free: the top bar and the tool pills.
    private const double GalleryMargin = 180;

    /// The checklist's state variable and its statements the steps read.
    private const string ChecklistDone = "$done", ChecklistBar = "bar", ChecklistMemo = "memo";

    /// The checklist's items, in order: their CheckBoxItem names.
    private static readonly string[] ChecklistKeys = ["concept", "model", "place", "props", "order"];

    /// Text in a program: quoted as JSON (OpenUI Lang's strings), Korean kept as it is.
    private static readonly JsonSerializerOptions QuoteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task BoardUiScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        var settings = Settings.Current;
        string style = settings.UiStyle;
        try
        {
            await BoardUiDataScreens(dir, log); // tables and charts (Captures.BoardUiData.cs)
            await BoardUiDraftScreens(host, dir, log); // the board AI's draft cards (Captures.BoardUiDraft.cs)
            var manager = host.Boards;
            string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            if (host.OpenBoard(boardId) is not { } window)
            {
                log.AppendLine("board: not opened");
                return;
            }
            for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
            var state = window.StateForQa;
            var surface = window.SurfaceForQa;
            var cards = window.UiCardsForQa;
            var shell = new QaShell();
            cards.Kit.Shell = shell;

            // an image card on the left, the checklist beside it, the gallery further right
            string png = Path.Combine(dir, "ref.png");
            SavePng(Dashboard(), png);
            string imageId = Host.AddImageCard(manager, boardId, png);
            state.RefreshSnapshot();
            var image = state.FindLiveItem(imageId)!;
            state.ApplyOps([Moved(state, imageId, -700, -300, 300, 200, 0, state.NextZ())]);
            string assetName = BoardAssets.AssetName(image.Image!.AssetHash, image.Image.Extension);

            // an external agent's checklist: its agent button queues the event instead of starting a board AI turn
            string checklistId = PlaceLive(manager, boardId, Checklist(BoardUi.AgentExternal), -360, -320, 274);
            string galleryId = PlaceLive(manager, boardId, Gallery(assetName), 40, -320, 300);
            state.RefreshSnapshot();
            await Task.Delay(900);
            var checklist = cards.ViewOf(checklistId)!;
            var gallery = cards.ViewOf(galleryId)!;
            var item = state.FindLiveItem(checklistId)!;
            log.AppendLine($"hosted: {cards.CardIds.Count} live cards, checklist {item.W:0}x{item.H:0} (content {surface.UiLayer.ContentHeight(checklistId):0} + header {BoardPlacement.CardHeader:0}), gallery height {state.FindLiveItem(galleryId)!.H:0}");
            log.AppendLine($"program errors: checklist {ErrorsOf(checklist)}, gallery {ErrorsOf(gallery)}");
            log.AppendLine($"height on the undo stack: {UndoHolds(manager, boardId)}");

            // the first scene: the checklist selected, its work card beside it
            state.SetSelection([checklistId], checklistId);
            var middle = new Point(-200, -160);
            await ViewAt(state, surface, middle, 1.0);
            log.AppendLine($"scene: live {LiveOf(surface.UiLayer, checklistId, galleryId)}, {FloatPlace(window)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-1-scene.png"));

            // one check box pressed through UI automation: the progress and the stored state before and after, then Ctrl+Z
            var boxes = AllIn<LiveCardCheckBox>(checklist).ToList();
            log.AppendLine($"check boxes: {boxes.Count}, on {boxes.Count(b => b.IsOn)}");
            log.AppendLine("before: " + Reading(manager, boardId, checklistId, checklist));
            if (boxes.Count > 3)
            {
                var fourth = boxes[3];
                ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(fourth).GetPattern(PatternInterface.Toggle)!).Toggle();
                await Task.Delay(300);
                log.AppendLine($"pressed \"{fourth.Label}\": " + Reading(manager, boardId, checklistId, checklist));
                state.Undo();
                await Task.Delay(200);
                log.AppendLine("one Ctrl+Z: " + Reading(manager, boardId, checklistId, checklist));
                state.Redo();
                await Task.Delay(200);
                log.AppendLine("Ctrl+Y: " + Reading(manager, boardId, checklistId, checklist));
            }
            else
            {
                log.AppendLine("check box steps: skipped, the check boxes are not drawn");
            }

            // 모두 해제 (@Set on the card)
            if (Invoke(checklist, Tr("모두 해제", "Clear all")))
            {
                await Task.Delay(300);
                log.AppendLine("모두 해제 뒤 " + Reading(manager, boardId, checklistId, checklist));
            }
            else
            {
                log.AppendLine("모두 해제: no such button drawn");
            }

            // the agent button: what reached BoardUiEvents
            int told = 0;
            void Count(string board, string id) => told++;
            manager.UiEvents.StateChanged += Count;
            var sent = new List<string>();
            void Keep(string id, OpenUiEvent e) => sent.Add(e.ToJson().ToJsonString(QuoteOptions));
            cards.Sent += Keep;
            bool asked = Invoke(checklist, Tr("남은 일 AI에게 묻기", "Ask AI what is left"));
            await Task.Delay(300);
            manager.UiEvents.StateChanged -= Count;
            cards.Sent -= Keep;
            string waits = $"state {manager.UiEvents.StateOf(boardId, checklistId)}, view {checklist.AgentState}";
            // the card's agent takes the event as board_ui_events gives it, and the card stops waiting
            var taken = await manager.UiEvents.TakeAsync(boardId, null, TimeSpan.Zero, CancellationToken.None);
            await Task.Delay(200);
            log.AppendLine($"agent button: drawn {asked}, sent {sent.Count}, StateChanged {told}, {waits}; taken {taken.Events.Count}, then state {manager.UiEvents.StateOf(boardId, checklistId)}, view {checklist.AgentState}");
            foreach (string message in sent) log.AppendLine("  " + message);

            // the memo typed in, and the agent's change to the same card arriving meanwhile
            var memo = checklist.TextEntry(ChecklistMemo);
            if (memo is not null) ((TextBox)memo.Box).Text = Tr("오전 빛이 좋은 스튜디오로, 반사판 챙기기", "A studio with good morning light, bring a reflector");
            var agentState = JsonNode.Parse(Raw(manager, boardId, checklistId)) as JsonObject ?? [];
            var done = agentState[ChecklistDone] as JsonObject ?? [];
            done[ChecklistKeys[0]] = true;
            agentState[ChecklistDone] = done.DeepClone();
            string batch = BoardOpFactory.NewBatchId();
            manager.ApplyAiBatch(boardId, batch, s => [BoardUiOps.SetState(s.Ops, checklistId, JsonSerializer.SerializeToElement(agentState), batch)]);
            await Task.Delay(200);
            log.AppendLine(memo is null
                ? "memo: no box drawn"
                : $"typing kept over the agent's change: box \"{memo.Text}\" dirty {memo.Dirty}");
            checklist.Flush();
            await Task.Delay(200);
            log.AppendLine("written: " + Raw(manager, boardId, checklistId));

            // a pen stroke across the checklist: drawn over the live controls
            item = state.FindLiveItem(checklistId)!;
            var stroke = new BoardStroke
            {
                Id = BoardOpFactory.NewId(),
                Tool = StrokeTool.Pen,
                ColorHex = "#FFD166",
                Width = 4,
                Points = [.. Enumerable.Range(0, 26).Select(i => new StrokePoint(item.X + 40 + (i * 11), item.Y + 150 + (Math.Sin(i * 0.5) * 26), 0.5))],
                CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            state.ApplyOps([state.Session.Ops.UpsertStroke(stroke, BoardOpFactory.NewBatchId())]);
            state.ClearSelection();
            await ViewAt(state, surface, middle, 1.0);
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-2-pen.png"));

            // 50%, 200% and 30% (pictures below 35%)
            var centre = new Point(item.X + (item.W / 2), item.Y + (item.H / 2));
            foreach (var (zoom, name) in new[] { (0.5, "3-50"), (2.0, "4-200"), (0.3, "5-30") })
            {
                await ViewAt(state, surface, zoom == 0.5 ? middle : centre, zoom);
                log.AppendLine($"zoom {zoom.ToString(CultureInfo.InvariantCulture)}: live {LiveOf(surface.UiLayer, checklistId, galleryId)}");
                Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, $"board-ui-{name}.png"));
            }

            // the gallery: every component, its local actions through the recorder
            var g = state.FindLiveItem(galleryId)!;
            await ViewAt(state, surface, new Point(g.X + (g.W / 2), g.Y + (g.H / 2)), Math.Min(1.0, (surface.ActualHeight - GalleryMargin) / g.H));
            log.AppendLine($"gallery: {g.W:0}x{g.H:0}, nodes {AllIn<FrameworkElement>(gallery).Count()}, live {LiveOf(surface.UiLayer, checklistId, galleryId)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-6-gallery.png"));
            bool opened = Invoke(gallery, Tr("사이트 열기", "Open site"));
            var swatch = AllIn<InvokeBorder>(gallery).FirstOrDefault(b => AutomationProperties.GetName(b).Contains("#E85D8A", StringComparison.Ordinal));
            if (swatch is not null) ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(swatch).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Task.Delay(300);
            log.AppendLine($"local actions: open drawn {opened}, swatch drawn {swatch is not null}, opened [{string.Join(", ", shell.Opened)}], copied [{string.Join(", ", shell.Copied)}]");

            // the checklist as a draft still being written, then whole: a preview, every button drawn locked
            PreviewShot(cards.Kit, Checklist().Program, Path.Combine(dir, "board-ui-14-preview.png"), log);

            // the first scene in 기본 and 이슬, dark and light
            state.SetSelection([checklistId], checklistId);
            foreach (string look in new[] { UiStyle.DefaultKey, UiStyle.DewKey })
            {
                settings.UiStyle = look;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    await ViewAt(state, surface, middle, 1.0);
                    Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, $"board-ui-7-{look}-{theme}.png"));
                }
            }
            log.AppendLine($"styles: checklist still live {surface.UiLayer.IsLive(checklistId)}, check boxes {AllIn<LiveCardCheckBox>(cards.ViewOf(checklistId)!).Count()}");

            // the export draws live cards as their pictures
            string export = Path.Combine(dir, "board-ui-8-export.png");
            await surface.ExportFrameAsync(new BoardFrameExport(boardId, null, state.Doc, state.BoardDir, export), CancellationToken.None);
            log.AppendLine($"export: {File.Exists(export)}");

            // deleted: the view goes with the card
            state.ApplyOps([state.Session.Ops.DeleteItem(galleryId)]);
            log.AppendLine($"gallery deleted: hosted {surface.UiLayer.Count}, views {cards.CardIds.Count}");
            window.Close();

            // the AI chat's live card and an external agent's waiting card, in the look the run started with
            settings.UiStyle = style;
            Theme.Apply(settings.Theme);
            UiStyle.RaiseChanged();
            await BoardUiChatScreens(host, dir, log);
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            settings.UiStyle = style;
            Theme.Apply(settings.Theme);
            UiStyle.RaiseChanged();
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            await File.WriteAllTextAsync(Path.Combine(dir, "board-ui.txt"), log.ToString());
        }
    }

    /// A draft view fed `program` in two pieces, laid out off the screen at a card's width on the card's fill and saved;
    /// what the preview holds goes to the log.
    private static void PreviewShot(LiveCardKit kit, string program, string file, StringBuilder log)
    {
        const double width = 274;
        using var draft = new LiveCardDraftView(kit) { Width = width, Background = Theme.P.Card };
        draft.Feed(Tr("촬영 준비 체크리스트", "Shoot prep checklist"), program[..(program.Length / 2)]);
        int half = AllIn<LiveCardCheckBox>(draft.View).Count();
        draft.Feed(Tr("촬영 준비 체크리스트", "Shoot prep checklist"), program);
        draft.Measure(new Size(width, double.PositiveInfinity));
        draft.Arrange(new Rect(draft.DesiredSize));
        var buttons = AllIn<InvokeBorder>(draft.View).ToList();
        log.AppendLine($"preview: half way {half} check boxes, whole {AllIn<LiveCardCheckBox>(draft.View).Count()}, preview {draft.View.IsPreview}, buttons {buttons.Count} (pressable {buttons.Count(b => b.IsEnabled)})");
        Shots.Save(draft, file);
    }

    /// A live card from `ui` placed as an agent's batch would place it (its height is measured once it shows).
    private static string PlaceLive(BoardManager manager, string boardId, BoardUi ui, double x, double y, double width)
    {
        var card = BoardUiOps.NewCard(ui, x, y, width, 200);
        string batch = BoardOpFactory.NewBatchId();
        manager.ApplyAiBatch(boardId, batch, s => [BoardUiOps.Create(s.Ops, card, batch)]);
        return card.Id;
    }

    /// Whether Ctrl+Z would take back a height the host measured (it must not: only the card's placing is there).
    private static string UndoHolds(BoardManager manager, string boardId)
    {
        var before = manager.Snapshot(boardId).Items.Where(i => i.Kind == BoardItemKind.Ui).ToDictionary(i => i.Id, i => i.H);
        var undone = manager.Undo(boardId);
        string what = string.Join(",", undone.Select(op => op.Field ?? op.Kind.ToString()).Distinct(StringComparer.Ordinal));
        manager.Redo(boardId);
        var after = manager.Snapshot(boardId).Items.Where(i => i.Kind == BoardItemKind.Ui).ToDictionary(i => i.Id, i => i.H);
        return $"last step undone [{what}], heights kept after redo {before.All(p => after.TryGetValue(p.Key, out double h) && h == p.Value)}";
    }

    /// The checklist's Progress value as the session has it, its items as the board stores them, and the boxes shown on.
    private static string Reading(BoardManager manager, string boardId, string itemId, LiveCardView view)
    {
        var stored = JsonNode.Parse(Raw(manager, boardId, itemId))?[ChecklistDone] as JsonObject;
        string done = stored is null ? "-" : string.Concat(ChecklistKeys.Select(k => stored[k]?.GetValue<bool>() == true ? "1" : "0"));
        return $"progress {ProgressOf(view)}, stored done [{done}], view on {AllIn<LiveCardCheckBox>(view).Count(b => b.IsOn)}";
    }

    /// The checklist's Progress value as the view's session has it ("-" when there is none).
    private static string ProgressOf(LiveCardView view) =>
        FindNode(view.Session?.Root, ChecklistBar)?.Prop("value").AsNumber() is { } value ? value.ToString(CultureInfo.InvariantCulture) : "-";

    private static string Raw(BoardManager manager, string boardId, string itemId) =>
        manager.Snapshot(boardId).Items.Single(i => i.Id == itemId).Ui!.State.GetRawText();

    private static string ErrorsOf(LiveCardView view) =>
        view.Session is { } session ? session.Errors.Count == 0 ? "none" : string.Join("; ", session.Errors.Select(e => e.Code + " " + e.Message)) : "no session";

    /// Presses the button named `name` in `view` through its automation peer; false when no such button is drawn.
    private static bool Invoke(LiveCardView view, string name)
    {
        var button = AllIn<InvokeBorder>(view).FirstOrDefault(b => AutomationProperties.GetName(b) == name);
        if (button is null) return false;
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)!).Invoke();
        return true;
    }

    private static IEnumerable<T> AllIn<T>(DependencyObject root) where T : DependencyObject
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T hit) yield return hit;
            foreach (var deeper in AllIn<T>(child)) yield return deeper;
        }
    }

    private static string LiveOf(BoardUiLayer layer, string checklistId, string galleryId) =>
        "[" + string.Join(",", layer.LiveIds.Select(id => id == checklistId ? "checklist" : id == galleryId ? "gallery" : id).Order(StringComparer.Ordinal)) + "]";

    private static string Q(string text) => JsonSerializer.Serialize(text, QuoteOptions);

    /// A program and its card: the board AI's, with no stored state.
    private static BoardUi LiveUi(string prefix, string title, string program, string agent, Dictionary<string, string>? images = null) => new()
    {
        SurfaceId = prefix + "-" + BoardOpFactory.NewId()[..8],
        Library = BloomBoardLibrary.Id,
        Title = title,
        Program = program,
        Agent = agent,
        Images = images ?? [],
    };

    /// The approved look's checklist: a Progress over five check boxes, a memo, an agent button and a plain button that
    /// clears every item with @Set. `agent`: who answers its agent button (the board AI unless named).
    private static BoardUi Checklist(string agent = BoardUi.AgentBoard)
    {
        string program = $"""
            root = Stack([bar, list, memo, btns])
            $done = {"{"}concept: true, model: true, place: true{"}"}
            bar = Progress(@CountChecked($done), 5, {Q(Tr("완료한 일", "Done"))})
            list = CheckBoxGroup("done", [c1, c2, c3, c4, c5], null, $done)
            c1 = CheckBoxItem({Q(Tr("콘셉트 보드 확정", "Concept board settled"))}, "", "concept")
            c2 = CheckBoxItem({Q(Tr("모델 섭외", "Model booked"))}, "", "model")
            c3 = CheckBoxItem({Q(Tr("장소 예약", "Location booked"))}, "", "place")
            c4 = CheckBoxItem({Q(Tr("소품 목록 정리", "Props list done"))}, "", "props")
            c5 = CheckBoxItem({Q(Tr("촬영 순서표 공유", "Shot order shared"))}, "", "order")
            $memo = {Q(Tr("오전 빛이 좋은 스튜디오로", "A studio with good morning light"))}
            memo = FormControl({Q(Tr("메모", "Memo"))}, Input("memo", null, null, null, $memo))
            btns = Buttons([ask, clear])
            ask = Button({Q(Tr("남은 일 AI에게 묻기", "Ask AI what is left"))}, @ToAssistant({Q(Tr("남은 일을 정리해 주세요", "List what is left"))}), "primary")
            clear = Button({Q(Tr("모두 해제", "Clear all"))}, @Set($done, {"{}"}), "tertiary")
            """;
        return LiveUi("checklist", Tr("촬영 준비 체크리스트", "Shoot prep checklist"), program, agent);
    }

    /// One of every component but the data parts: words, a stored picture and one this PC does not have, a card, tabs,
    /// an accordion, a form with every input, a progress bar, colour swatches and a button with a local action.
    private static BoardUi Gallery(string assetName)
    {
        const string stored = "https://example.com/board/dashboard.png", missing = "https://example.com/board/missing.png";
        string program = $"""
            root = Stack([title, about, sep, picture, absent, box, tabs, more, brief, retouch, swatches, links])
            title = TextContent({Q(Tr("부품 모음", "Parts"))}, "large-heavy")
            about = TextContent({Q(Tr("라이브 카드가 그리는 모든 부품입니다.", "Every part a live card draws."))}, "small")
            sep = Separator()
            picture = Image({Q(Tr("대시보드 화면", "Dashboard screen"))}, "{stored}")
            absent = Image({Q(Tr("이 PC에 없는 그림", "A picture this PC does not have"))}, "{missing}")
            box = Card([TextContent({Q(Tr("카드 안의 글입니다.", "Words inside a card."))})], "sunk")
            tabs = Tabs([TabItem("overview", {Q(Tr("개요", "Overview"))}, [TextContent({Q(Tr("첫 탭의 내용", "The first tab"))})]), TabItem("schedule", {Q(Tr("일정", "Schedule"))}, [TextContent({Q(Tr("둘째 탭의 내용", "The second tab"))})])])
            more = Accordion([AccordionItem("details", {Q(Tr("자세히", "Details"))}, [TextContent({Q(Tr("펼친 내용은 카드 안에 그대로 보입니다.", "Opened content shows inside the card."))})])])
            brief = Form("brief", Buttons([Button({Q(Tr("정리 요청", "Ask for a summary"))}, @ToAssistant({Q(Tr("이 내용으로 정리해 주세요", "Sum this up"))}), "primary")]), [notes, date, tone, extras, light])
            notes = FormControl({Q(Tr("설명", "Notes"))}, TextArea("notes", {Q(Tr("여러 줄로 적을 수 있습니다", "Several lines"))}, 3))
            date = FormControl({Q(Tr("촬영일", "Shoot date"))}, DatePicker("date"))
            tone = FormControl({Q(Tr("톤", "Tone"))}, RadioGroup("tone", [RadioItem({Q(Tr("따뜻함", "Warm"))}, "", "warm"), RadioItem({Q(Tr("차분함", "Calm"))}, "", "calm")], "warm"))
            extras = FormControl({Q(Tr("추가 촬영", "Extra shots"))}, CheckBoxGroup("extras", [CheckBoxItem({Q(Tr("세로 컷", "Portrait"))}, "", "portrait"), CheckBoxItem({Q(Tr("디테일", "Details"))}, "", "detail", true)]))
            light = FormControl({Q(Tr("밝기", "Brightness"))}, Slider("brightness", "continuous", 0, 100, 1, [60]))
            retouch = Progress(40, 100, {Q(Tr("보정", "Retouching"))})
            swatches = Stack([ColorSwatch("#E85D8A", {Q(Tr("로즈", "Rose"))}), ColorSwatch("#3F5B74", {Q(Tr("블루", "Blue"))})], "row")
            links = Buttons([Button({Q(Tr("사이트 열기", "Open site"))}, @OpenUrl("https://example.com/board"), "secondary")])
            """;
        return LiveUi("gallery", Tr("부품 모음", "Parts"), program, BoardUi.AgentExternal,
            new Dictionary<string, string>(StringComparer.Ordinal) { [stored] = assetName });
    }

    /// Records what a live card would open or copy, so QA opens no browser and leaves the clipboard alone.
    private sealed class QaShell : ILiveCardShell
    {
        public List<string> Opened { get; } = [];

        public List<string> Copied { get; } = [];

        public void OpenLink(string url) => Opened.Add(url);

        public bool Copy(string text)
        {
            Copied.Add(text.Replace("\n", "\\n", StringComparison.Ordinal));
            return true;
        }
    }
}
