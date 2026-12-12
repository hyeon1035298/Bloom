using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
using Bloom.Board.A2ui;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-ui`: live cards on a board window off the screen, made from fixed A2UI JSON with BoardUiOps (no AI,
/// no MCP). The checklist of the approved look beside an image card with its work card (board-ui-1-scene); one check box
/// pressed through its automation peer, Ctrl+Z on it, 모두 해제 and the agent button pressed the same way, each with the
/// Progress value and the stored ui.data read back from the board; a change from the agent arriving while the memo is
/// typed in; a pen stroke across the card (board-ui-2-pen); 50%, 200% and 30% where the card is its picture
/// (board-ui-3..5); a gallery card with every component (board-ui-6-gallery) and its local actions through a recorder
/// (no browser, no clipboard); the first scene in 기본 and 이슬, dark and light (board-ui-7-*); the PNG export
/// (board-ui-8-export); then the AI chat's live card and an external agent's card on a second board
/// (Captures.BoardUiChat.cs, board-ui-9..12). What each step found is in board-ui.txt.
internal static partial class Captures
{
    private const string BasicCatalog = "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json";
    private const string BoardCatalog = A2uiCatalog.BoardId;

    /// View height the whole gallery card leaves free: the top bar and the tool pills.
    private const double GalleryMargin = 180;

    private static async Task BoardUiScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        var settings = Settings.Current;
        string style = settings.UiStyle;
        try
        {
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

            string checklistId = PlaceLive(manager, boardId, Checklist(), -360, -320, 274);
            string galleryId = PlaceLive(manager, boardId, Gallery(assetName), 40, -320, 300);
            state.RefreshSnapshot();
            await Task.Delay(900);
            var checklist = cards.ViewOf(checklistId)!;
            var gallery = cards.ViewOf(galleryId)!;
            var item = state.FindLiveItem(checklistId)!;
            log.AppendLine($"hosted: {cards.CardIds.Count} live cards, checklist {item.W:0}x{item.H:0} (content {surface.UiLayer.ContentHeight(checklistId):0} + header {BoardPlacement.CardHeader:0}), gallery height {state.FindLiveItem(galleryId)!.H:0}");
            log.AppendLine($"height on the undo stack: {UndoHolds(manager, boardId)}");

            // the first scene: the checklist selected, its work card beside it
            state.SetSelection([checklistId], checklistId);
            var middle = new Point(-200, -160);
            await ViewAt(state, surface, middle, 1.0);
            log.AppendLine($"scene: live {LiveOf(surface.UiLayer, checklistId, galleryId)}, {FloatPlace(window)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-1-scene.png"));

            // one check box pressed through UI automation: the progress and the stored data before and after, then Ctrl+Z
            var boxes = AllIn<A2uiCheckBox>(checklist).ToList();
            log.AppendLine($"check boxes: {boxes.Count}, on {boxes.Count(b => b.IsOn)}");
            log.AppendLine("before: " + Reading(manager, boardId, checklistId, checklist));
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

            // 모두 해제 (setValue on the card)
            Invoke(checklist, Tr("모두 해제", "Clear all"));
            await Task.Delay(300);
            log.AppendLine("모두 해제 뒤 " + Reading(manager, boardId, checklistId, checklist));

            // the agent button: what reached BoardUiEvents
            int told = 0;
            void Count(string board, string id) => told++;
            manager.UiEvents.StateChanged += Count;
            var sent = new List<string>();
            void Keep(string id, JsonObject message) => sent.Add(message.ToJsonString(A2uiJson.Compact));
            cards.Sent += Keep;
            Invoke(checklist, Tr("남은 일 AI에게 묻기", "Ask AI what is left"));
            await Task.Delay(300);
            manager.UiEvents.StateChanged -= Count;
            cards.Sent -= Keep;
            log.AppendLine($"agent button: sent {sent.Count}, StateChanged {told}, state {manager.UiEvents.StateOf(boardId, checklistId)}, view {checklist.AgentState}");
            foreach (string message in sent) log.AppendLine("  " + message);

            // the memo typed in, and the agent's change to the same card arriving meanwhile
            var memo = checklist.TextEntry("memo")!;
            ((TextBox)memo.Box).Text = Tr("오전 빛이 좋은 스튜디오로, 반사판 챙기기", "A studio with good morning light, bring a reflector");
            var agentData = JsonNode.Parse(Raw(manager, boardId, checklistId))!.AsObject();
            agentData["items"]![0]!["done"] = true;
            string batch = BoardOpFactory.NewBatchId();
            manager.ApplyAiBatch(boardId, batch, s => [BoardUiOps.SetData(s.Ops, checklistId, JsonSerializer.SerializeToElement(agentData), batch)]);
            await Task.Delay(200);
            log.AppendLine($"typing kept over the agent's change: box \"{memo.Text}\" dirty {memo.Dirty}, first item done {checklist.Node("item_0")?.Props["value"]}");
            checklist.Flush();
            await Task.Delay(200);
            var stored = JsonNode.Parse(Raw(manager, boardId, checklistId))!;
            log.AppendLine($"written: memo \"{A2uiJson.AsString(stored["memo"])}\", first item done {stored["items"]![0]!["done"]}");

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

            // the gallery: every component, the Modal opened, its local actions through the recorder
            gallery.Toggle("modal");
            await Task.Delay(400); // the opened modal's height is measured and fitted
            var g = state.FindLiveItem(galleryId)!;
            await ViewAt(state, surface, new Point(g.X + (g.W / 2), g.Y + (g.H / 2)), Math.Min(1.0, (surface.ActualHeight - GalleryMargin) / g.H));
            log.AppendLine($"gallery: {g.W:0}x{g.H:0}, nodes {AllIn<FrameworkElement>(gallery).Count()}, live {LiveOf(surface.UiLayer, checklistId, galleryId)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-ui-6-gallery.png"));
            Invoke(gallery, Tr("사이트 열기", "Open site"));
            Invoke(gallery, Tr("문구 복사", "Copy text"));
            var swatch = AllIn<InvokeBorder>(gallery).First(b => AutomationProperties.GetName(b).Contains("#E85D8A", StringComparison.Ordinal));
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(swatch).GetPattern(PatternInterface.Invoke)!).Invoke();
            await Task.Delay(300);
            log.AppendLine($"local actions: opened [{string.Join(", ", shell.Opened)}], copied [{string.Join(", ", shell.Copied)}]");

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
            log.AppendLine($"styles: checklist still live {surface.UiLayer.IsLive(checklistId)}, check boxes {AllIn<A2uiCheckBox>(cards.ViewOf(checklistId)!).Count()}");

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

    /// The checklist's Progress value as shown and the items' done flags and memo as the board stores them.
    private static string Reading(BoardManager manager, string boardId, string itemId, A2uiView view)
    {
        var data = JsonNode.Parse(Raw(manager, boardId, itemId))!;
        string done = string.Join("", (data["items"] as JsonArray ?? []).Select(i => i?["done"]?.GetValue<bool>() == true ? "1" : "0"));
        return $"progress {view.Node("progress")?.Props["value"]}, stored done [{done}], view on {AllIn<A2uiCheckBox>(view).Count(b => b.IsOn)}";
    }

    private static string Raw(BoardManager manager, string boardId, string itemId) =>
        manager.Snapshot(boardId).Items.Single(i => i.Id == itemId).Ui!.Data.GetRawText();

    /// Presses the button named `name` in `view` through its automation peer.
    private static void Invoke(A2uiView view, string name)
    {
        var button = AllIn<InvokeBorder>(view).First(b => AutomationProperties.GetName(b) == name);
        ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)!).Invoke();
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

    private static string Q(string text) => JsonValue.Create(text).ToJsonString(A2uiJson.Compact);

    /// The approved look's checklist: a Progress over five check boxes (aggregate), a memo, an agent button and a plain
    /// button that clears every item with setValue.
    private static BoardUi Checklist()
    {
        string[] labels =
        [
            Tr("콘셉트 보드 확정", "Concept board settled"),
            Tr("모델 섭외", "Model booked"),
            Tr("장소 예약", "Location booked"),
            Tr("소품 목록 정리", "Props list done"),
            Tr("촬영 순서표 공유", "Shot order shared"),
        ];
        // content braces stand apart from the {{holes}} so the raw strings stay readable JSON
        string Items(Func<int, bool> done) => "[" + string.Join(",", labels.Select((l, i) => $$"""{"label":{{Q(l)}},"done":{{(done(i) ? "true" : "false")}} }""")) + "]";
        string components = $$"""
            [
              {"id":"root","component":"Column","children":["progress","items","memo","actions"]},
              {"id":"progress","component":"Progress","@catalogId":"{{BoardCatalog}}","label":{{Q(Tr("완료한 일", "Done"))}},
               "value":{"@call":"aggregate","catalogId":"{{BoardCatalog}}","args":{"items":{"@path":"/items"},"op":"count","field":"done"} },
               "max":{"@call":"aggregate","catalogId":"{{BoardCatalog}}","args":{"items":{"@path":"/items"},"op":"count"} } },
              {"id":"items","component":"List","children":{"componentId":"item","path":"/items"} },
              {"id":"item","component":"CheckBox","label":{"@path":"label"},"value":{"@path":"done"} },
              {"id":"memo","component":"TextField","label":{{Q(Tr("메모", "Memo"))}},"value":{"@path":"/memo"} },
              {"id":"actions","component":"Row","children":["ask","clear"]},
              {"id":"ask","component":"Button","variant":"primary","child":"askText",
               "action":{"event":{"name":"ask_remaining","userMessage":{{Q(Tr("남은 일을 정리해 주세요", "List what is left"))}},"context":{"items":{"@path":"/items"},"memo":{"@path":"/memo"} } } } },
              {"id":"askText","component":"Text","text":{{Q(Tr("남은 일 AI에게 묻기", "Ask AI what is left"))}} },
              {"id":"clear","component":"Button","variant":"borderless","child":"clearText",
               "action":{"functionCall":{"@call":"setValue","catalogId":"{{BoardCatalog}}","args":{"path":"/items","value":{{Items(_ => false)}} } } } },
              {"id":"clearText","component":"Text","text":{{Q(Tr("모두 해제", "Clear all"))}} }
            ]
            """;
        string data = $$"""{"items":{{Items(i => i < 3)}},"memo":{{Q(Tr("오전 빛이 좋은 스튜디오로", "A studio with good morning light"))}} }""";
        return new BoardUi
        {
            SurfaceId = "checklist-" + BoardOpFactory.NewId()[..8],
            CatalogId = BasicCatalog,
            Title = Tr("촬영 준비 체크리스트", "Shoot prep checklist"),
            Components = JsonSerializer.Deserialize<JsonElement>(components),
            Data = JsonSerializer.Deserialize<JsonElement>(data),
            Agent = BoardUi.AgentBoard,
        };
    }

    /// One of every component: words and an icon, a stored picture and one this PC does not have, a video and a sound,
    /// a card, tabs, a modal, every input, a progress bar, colour swatches and buttons with local actions.
    private static BoardUi Gallery(string assetName)
    {
        const string stored = "https://example.com/board/dashboard.png", missing = "https://example.com/board/missing.png";
        string components = $$"""
            [
              {"id":"root","component":"Column","children":["title","about","iconRow","divider","picture","missingPicture","video","audio","card","tabs","modal","notes","date","tone","extras","slider","progress","swatches","agree","buttons"]},
              {"id":"title","component":"Text","text":{{Q(Tr("# 부품 모음", "# Parts"))}} },
              {"id":"about","component":"Text","variant":"caption","text":{{Q(Tr("라이브 카드가 그리는 **모든 부품**입니다.", "**Every part** a live card draws."))}} },
              {"id":"iconRow","component":"Row","children":["icon","iconText"]},
              {"id":"icon","component":"Icon","name":"star"},
              {"id":"iconText","component":"Text","text":{{Q(Tr("아이콘과 글", "An icon and words"))}} },
              {"id":"divider","component":"Divider"},
              {"id":"picture","component":"Image","url":"{{stored}}","variant":"mediumFeature","fit":"cover","description":{{Q(Tr("대시보드 화면", "Dashboard screen"))}} },
              {"id":"missingPicture","component":"Image","url":"{{missing}}","variant":"smallFeature"},
              {"id":"video","component":"Video","url":"https://example.com/media/shoot-day.mp4","description":{{Q(Tr("촬영 현장 영상", "Shoot day video"))}} },
              {"id":"audio","component":"AudioPlayer","url":"https://example.com/media/brief.mp3"},
              {"id":"card","component":"Card","child":"cardText"},
              {"id":"cardText","component":"Text","text":{{Q(Tr("카드 안의 글입니다.", "Words inside a card."))}} },
              {"id":"tabs","component":"Tabs","tabs":[{"title":{{Q(Tr("개요", "Overview"))}},"child":"tabOne"},{"title":{{Q(Tr("일정", "Schedule"))}},"child":"tabTwo"}]},
              {"id":"tabOne","component":"Text","text":{{Q(Tr("첫 탭의 내용", "The first tab"))}} },
              {"id":"tabTwo","component":"Text","text":{{Q(Tr("둘째 탭의 내용", "The second tab"))}} },
              {"id":"modal","component":"Modal","trigger":"modalButton","content":"modalText"},
              {"id":"modalButton","component":"Button","child":"modalButtonText","action":{"functionCall":{"@call":"toggleValue","catalogId":"{{BoardCatalog}}","args":{"path":"/details"} } } },
              {"id":"modalButtonText","component":"Text","text":{{Q(Tr("자세히", "Details"))}} },
              {"id":"modalText","component":"Text","text":{{Q(Tr("펼친 내용은 카드 안에 그대로 보입니다.", "Opened content shows inside the card."))}} },
              {"id":"notes","component":"TextField","variant":"longText","label":{{Q(Tr("설명", "Notes"))}},"placeholder":{{Q(Tr("여러 줄로 적을 수 있습니다", "Several lines"))}},"value":{"@path":"/notes"} },
              {"id":"date","component":"DateTimeInput","enableDate":true,"label":{{Q(Tr("촬영일", "Shoot date"))}},"value":{"@path":"/date"},"min":"2026-01-01"},
              {"id":"tone","component":"ChoicePicker","label":{{Q(Tr("톤", "Tone"))}},"variant":"mutuallyExclusive","options":[{"label":{{Q(Tr("따뜻함", "Warm"))}},"value":"warm"},{"label":{{Q(Tr("차분함", "Calm"))}},"value":"calm"},{"label":{{Q(Tr("선명함", "Vivid"))}},"value":"vivid"}],"value":{"@path":"/tone"} },
              {"id":"extras","component":"ChoicePicker","label":{{Q(Tr("추가 촬영", "Extra shots"))}},"variant":"multipleSelection","options":[{"label":{{Q(Tr("세로 컷", "Portrait"))}},"value":"portrait"},{"label":{{Q(Tr("디테일", "Details"))}},"value":"detail"},{"label":{{Q(Tr("비하인드", "Behind the scenes"))}},"value":"bts"}],"value":{"@path":"/extras"} },
              {"id":"slider","component":"Slider","label":{{Q(Tr("밝기", "Brightness"))}},"min":0,"max":100,"value":{"@path":"/brightness"} },
              {"id":"progress","component":"Progress","@catalogId":"{{BoardCatalog}}","label":{{Q(Tr("보정", "Retouch"))}},"value":{"@path":"/retouch"} },
              {"id":"swatches","component":"Row","children":["rose","blue"]},
              {"id":"rose","component":"ColorSwatch","@catalogId":"{{BoardCatalog}}","hex":"#E85D8A","name":{{Q(Tr("로즈", "Rose"))}} },
              {"id":"blue","component":"ColorSwatch","@catalogId":"{{BoardCatalog}}","hex":"#3F5B74","name":{{Q(Tr("블루", "Blue"))}} },
              {"id":"agree","component":"CheckBox","label":{{Q(Tr("보정본 포함", "Include retouched files"))}},"value":{"@path":"/agree"} },
              {"id":"buttons","component":"Row","children":["openButton","copyButton"]},
              {"id":"openButton","component":"Button","child":"openText","action":{"functionCall":{"@call":"openUrl","args":{"url":"https://example.com/board"} } } },
              {"id":"openText","component":"Text","text":{{Q(Tr("사이트 열기", "Open site"))}} },
              {"id":"copyButton","component":"Button","variant":"primary","child":"copyText","action":{"functionCall":{"@call":"copyText","catalogId":"{{BoardCatalog}}","args":{"text":{"@path":"/notes"} } } } },
              {"id":"copyText","component":"Text","text":{{Q(Tr("문구 복사", "Copy text"))}} }
            ]
            """;
        string data = $$"""{"notes":{{Q(Tr("오전 촬영\n반사판 두 개", "Morning shoot\nTwo reflectors"))}},"date":"2026-12-20","tone":["warm"],"extras":["detail"],"brightness":60,"retouch":40,"agree":true,"details":false}""";
        return new BoardUi
        {
            SurfaceId = "gallery-" + BoardOpFactory.NewId()[..8],
            CatalogId = BasicCatalog,
            Title = Tr("부품 모음", "Parts"),
            Components = JsonSerializer.Deserialize<JsonElement>(components),
            Data = JsonSerializer.Deserialize<JsonElement>(data),
            Agent = BoardUi.AgentExternal,
            Images = new Dictionary<string, string>(StringComparer.Ordinal) { [stored] = assetName },
        };
    }

    /// Records what a live card would open or copy, so QA opens no browser and leaves the clipboard alone.
    private sealed class QaShell : IA2uiShell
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
