using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// The cards of the board (bw-14-*), part of `--qa-set board-window`: a board with every kind of card, all six notes, a
/// pinned and a linked one, pictures in a frame, every stamp and a comment, in both themes and in 글래스. Each row of it at
/// 100%, all of it at 50% and at 25%, a note, a turned note and a text while they are written, beside the same place
/// before that, and the work card of each kind and the share popover. Where the painted card, the writing box and the
/// panels lie is in board-window.txt.
internal static partial class Captures
{
    private const double CardsWide = 1640, CardsTall = 960;

    private static readonly Point CardsTop = new(480, 320), CardsNotes = new(660, 820), CardsKinds = new(660, 1190), CardsAll = new(660, 720);

    private static async Task BoardCardScreens(BoardWindow window, string dir, StringBuilder log, Settings settings, BoardManager manager, string photo, string chart)
    {
        string boardId = manager.Create(Tr("카드 모음", "Every card")).Id;
        window.ShowBoard(boardId);
        (window.Width, window.Height) = (CardsWide, CardsTall);
        await Task.Delay(500);
        var state = window.StateForQa;
        FillScene(state, photo, chart);
        var (pinnedId, plainId, turnedId) = FillNotes(state);
        string textId = FillKinds(state, photo, chart);
        FillStamps(state);
        state.ClearSelection();
        await Task.Delay(600);

        foreach ((string look, string theme) in DrawnLooks)
        {
            settings.UiStyle = look;
            UiStyle.RaiseChanged();
            Theme.Apply(theme);
            string name = $"bw-14-{look}-{theme}";
            foreach ((string part, Point middle, double zoom) in new[] { ("top", CardsTop, 1), ("notes", CardsNotes, 1), ("kinds", CardsKinds, 1), ("50", CardsAll, 0.5), ("25", CardsAll, 0.25) })
            {
                await ViewAt(state, window.SurfaceForQa, middle, zoom);
                Shoot(window, dir, $"{name}-{part}");
            }
            await Panels(window, dir, log, name);
            if (look != UiStyle.DefaultKey) continue; // a card is painted and written on alike in both styles
            foreach ((string id, string what, double zoom) in new[] { (pinnedId, "pinned", 1), (plainId, "plain", 1), (plainId, "plain", 2), (turnedId, "turned", 1), (pinnedId, "pinned", 0.5), (textId, "text", 1) })
                await Written(window, dir, log, id, $"{name}-{what}-{zoom * 100:0}", zoom);
        }
        settings.UiStyle = UiStyle.DefaultKey;
        UiStyle.RaiseChanged();
        Theme.Apply("dark");
    }

    /// One card in the middle of the view, as painted and as written on.
    private static async Task Written(BoardWindow window, string dir, StringBuilder log, string id, string name, double zoom)
    {
        var state = window.StateForQa;
        var card = state.FindLiveItem(id)!;
        await ViewAt(state, window.SurfaceForQa, new Point(card.X + (card.W / 2), card.Y + (card.H / 2)), zoom);
        Shoot(window, dir, name + "-painted");
        state.RequestEditItem(id);
        await Task.Delay(300);
        Shoot(window, dir, name + "-written");
        var editor = AllIn<BoardInlineEditor>((FrameworkElement)window.Content).First();
        var words = AllIn<System.Windows.Controls.TextBox>(editor).First();
        var at = editor.TranslatePoint(default, window.SurfaceForQa);
        var body = state.Viewport.WorldToScreen(BoardCardFace.Body(card, state.Doc));
        log.AppendLine(FormattableString.Invariant($"{name}: the card at {body.X:0.##},{body.Y:0.##} {body.Width:0.##}x{body.Height:0.##}, the box at {at.X:0.##},{at.Y:0.##} {editor.ActualWidth:0.##}x{editor.ActualHeight:0.##}, letters {words.FontSize:0.##}"));
        editor.Cancel();
        await Task.Delay(200);
    }

    /// The work card of each kind, two of the colour cards among them, and the share popover, each with its place in the
    /// window.
    private static async Task Panels(BoardWindow window, string dir, StringBuilder log, string name)
    {
        var state = window.StateForQa;
        await ViewAt(state, window.SurfaceForQa, CardsAll, 0.5);
        var cards = state.Doc.Items.Where(i => i.DeletedAt is null).DistinctBy(i => (i.Kind, i.ColorToken?.SourceMode, i.Image?.Caption is null)).ToList();
        foreach (var card in cards)
        {
            state.SetSelection([card.Id], card.Id);
            state.SetWorkCardAsked(true);
            await Task.Delay(150);
            Panel(window.WorkCardForQa, $"{card.Kind}{card.ColorToken?.SourceMode}{(card.Image?.Caption is null ? "" : "Named")}");
        }
        state.ClearSelection();
        state.SetSharePopoverOpen(true);
        await Task.Delay(300);
        Panel(AllIn<BoardSharePopover>((FrameworkElement)window.Content).First(), "Share");
        state.SetSharePopoverOpen(false);

        void Panel(FrameworkElement panel, string what)
        {
            var content = (FrameworkElement)window.Content;
            var at = panel.TranslatePoint(default, content);
            log.AppendLine(FormattableString.Invariant($"panel {name}-panel-{what} {at.X:0} {at.Y:0} {panel.ActualWidth:0} {panel.ActualHeight:0}"));
            Shoot(window, dir, $"{name}-panel-{what}");
        }
    }

    // ── what is on the board ────────────────────────────────────────────────────────────────────

    /// The board of a shoot: a picture, a note, a colour card, a live checklist and three pictures in a frame.
    private static void FillScene(BoardUiState state, string photo, string chart)
    {
        string first = PutPicture(state, photo, 24, 14, 356, 296);
        Change(state, first, item => item.Image!.Caption = Tr("비 오는 날", "Rainy day"));
        string note = PutNote(state, Tr("로고 크기 확인\n포스터에서는 조금 더 작게, 여백은 넉넉히", "Check the logo\nA little smaller on the poster, with room round it"), StickyColor.Amber, 458, 44);
        Change(state, note, item => (item.W, item.H) = (150, 146));
        Put(state, BoardItemKind.ColorToken, new Rect(628, 14, 246, 168), item =>
        {
            item.ColorToken!.SourceMode = ColorSourceMode.Selection;
            item.ColorToken.PaletteHex = ["#E06A5A", "#F1B9C3", "#5F737E", "#E9BF57", "#3F7F70"];
        });
        Put(state, BoardItemKind.Ui, new Rect(628, 214, 246, 254), item => item.Ui = Checklist());
        string warm = Framed(state, Tr("후보", "Options"), new Rect(24, 346, 566, 250), null, strip: false);
        string cool = Framed(state, Tr("색을 입힌 프레임", "A frame with a colour"), new Rect(910, 30, 380, 300), "#6BB2E3", strip: true);
        for (int i = 0; i < 3; i++)
        {
            string id = PutPicture(state, i == 1 ? chart : photo, 38 + (i * 184), 364, 170, 218);
            Change(state, id, item => (item.FrameId, item.Image!.Caption) = (warm, Tr($"{"ABC"[i]}안", $"Option {"ABC"[i]}")));
            if (i == 2) Cite(state, id);
        }
        string wide = PutPicture(state, photo, 930, 60, 340, 220);
        Change(state, wide, item => (item.FrameId, item.Image!.Filter, item.Locked) = (cool, ImageFilter.ValueL, true));
        state.ApplyOps(BoardLinks.Connect(state.Doc, state.Session.Ops, note, first, Now()));
        var comment = new BoardPinComment { Id = BoardOpFactory.NewId(), X = 930, Y = 380, Author = Tr("하늘", "Sky"), Text = Tr("이 색을 표지에도 쓸까요", "Shall we use this colour on the cover too"), CreatedAt = Now() };
        state.ApplyOps([state.Session.Ops.UpsertComment(comment)]);
    }

    /// The six notes: one pinned, one with a source, one turned, an empty one, one of a single line and one with more
    /// words than it holds.
    private static (string Pinned, string Plain, string Turned) FillNotes(BoardUiState state)
    {
        string more = Tr("장소를 두 곳 더 찾아 두고 비가 오지 않는 날도 준비합니다. ", "Find two more places, and plan for a day without rain. ");
        (StickyColor Tint, string Words)[] notes =
        [
            (StickyColor.Amber, Tr("고정해 둔 메모\n자리에서 움직이지 않습니다", "A pinned note\nIt stays where it is")),
            (StickyColor.Rose, Tr("출처가 있는 메모\n링크를 함께 보여 줍니다", "A note with a source\nIts link shows on the edge")),
            (StickyColor.Mint, Tr("기울인 메모\n글자도 함께 기웁니다", "A turned note\nIts words turn with it")),
            (StickyColor.Sky, ""),
            (StickyColor.Lavender, Tr("한 줄 메모", "One line alone")),
            (StickyColor.Neutral, string.Concat(Enumerable.Repeat(more, 6))),
        ];
        var ids = new string[notes.Length];
        for (int i = 0; i < notes.Length; i++)
        {
            string id = ids[i] = PutNote(state, notes[i].Words, notes[i].Tint, 24 + (i * 218), 720);
            if (i == 0) Change(state, id, item => item.Locked = true);
            if (i == 1) Cite(state, id);
            if (i == 2) Change(state, id, item => item.Rotation = 6);
        }
        return (ids[0], ids[^1], ids[2]);
    }

    /// The other kinds of card, and pictures and colours in each of their states. The text card's id.
    private static string FillKinds(BoardUiState state, string photo, string chart)
    {
        string plain = PutPicture(state, chart, 24, 980, 240, 190);
        string flipped = PutPicture(state, photo, 24, 1190, 240, 190);
        Change(state, flipped, item => item.Image!.Filter = ImageFilter.Deutan);
        new BoardCardMaker(state).ColorToken();
        state.ApplyOps([Moved(state, state.PrimarySelectedId!, 284, 980, 340, 190, 0, state.NextZ())]);
        Put(state, BoardItemKind.ColorToken, new Rect(284, 1190, 130, 90), item =>
        {
            item.ColorToken!.SourceMode = ColorSourceMode.Frame;
            item.ColorToken.PaletteHex = ["#E06A5A", "#F1B9C3", "#5F737E", "#E9BF57", "#3F7F70", "#22303A"];
        });
        Put(state, BoardItemKind.Typo, new Rect(284, 1300, 340, 150), item => (item.Typo!.FontFamily, item.Typo.SampleText, item.Typo.FontSize) = ("Segoe UI", Tr("가나다 ABC 123", "The quick brown fox 123"), 30));
        var (a, b) = (state.FindLiveItem(plain)!.Image!, state.FindLiveItem(flipped)!.Image!);
        Put(state, BoardItemKind.Compare, new Rect(644, 980, 300, 220), item => (item.Compare!.AssetHashA, item.Compare.ExtensionA, item.Compare.AssetHashB, item.Compare.ExtensionB) = (a.AssetHash, a.Extension, b.AssetHash, b.Extension));
        Put(state, BoardItemKind.FilePin, new Rect(434, 1190, 190, 90), item => (item.FilePin!.FileName, item.FilePin.Extension, item.FilePin.Bytes) = (Tr("촬영 순서표.pdf", "Shot order.pdf"), "pdf", 1_480_000));
        Put(state, BoardItemKind.AiTask, new Rect(644, 1220, 300, 110), item => (item.AiTask!.SourceKind, item.AiTask.Status, item.AiTask.Summary) = (AiTaskSource.Chat, AiTaskStatus.Running, Tr("후보 세 장의 색을 비교하고 있습니다", "Comparing the colours of the three options")));
        Put(state, BoardItemKind.AiTask, new Rect(644, 1346, 300, 104), item => (item.AiTask!.SourceKind, item.AiTask.Status, item.AiTask.Summary) = (AiTaskSource.Lab, AiTaskStatus.Done, Tr("시안 세 장을 만들었습니다", "Made three options")));
        PutText(state, Tr("촬영 준비 체크리스트", "Shoot checklist"), Tr("- [x] 콘셉트 보드 확정\n- [x] 모델 섭외\n- [x] 장소 예약\n- [ ] 소품 목록 정리\n- [ ] 촬영 순서표 공유", "- [x] Settle the concept board\n- [x] Book the model\n- [x] Book the place\n- [ ] List the props\n- [ ] Share the shot order"), 964, 980, 300, 260);
        PutText(state, "", "## " + Tr("할 일\n비 오는 날의 **따뜻한 색**을 찾습니다. 우산, 장화, 젖은 길 위의 꽃잎이 중심입니다.\n- [x] 우산 빌리기\n- [ ] 장화 고르기", "To do\nWe look for the **warm colours** of a rainy day, in umbrellas, boots and petals on a wet road.\n- [x] Borrow umbrellas\n- [ ] Choose boots"), 964, 1260, 300, 190);
        return state.Doc.Items.Last(i => i.Kind == BoardItemKind.Markdown).Id;
    }

    private static void FillStamps(BoardUiState state)
    {
        string[] kinds = ["approve", "revise", "question", "good", "star", "check", "idea", "hold", "a longer name", ""];
        for (int i = 0; i < kinds.Length; i++) Stamp(kinds[i], 930 + (i % 4 * 100), 440 + (i / 4 * 70), 72);
        Stamp("good", 500, 500, 72);
        Stamp("approve", 300, 210, 120);

        void Stamp(string kind, double x, double y, double side)
        {
            var stamp = new BoardStamp { Id = BoardOpFactory.NewId(), StampKind = kind, X = x, Y = y, W = side, H = side, CreatedAt = Now() };
            state.ApplyOps([state.Session.Ops.UpsertStamp(stamp)]);
        }
    }

    // ── small helpers ───────────────────────────────────────────────────────────────────────────

    private static long Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static void Put(BoardUiState state, BoardItemKind kind, Rect place, Action<BoardItem> fill)
    {
        var item = BoardItem.Create(kind, Now());
        (item.X, item.Y, item.W, item.H, item.Z) = (place.X, place.Y, place.Width, place.Height, state.NextZ());
        fill(item);
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
    }

    private static void Change(BoardUiState state, string id, Action<BoardItem> change)
    {
        var item = BoardJson.Clone(state.FindLiveItem(id)!);
        change(item);
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
    }

    private static string Framed(BoardUiState state, string title, Rect place, string? tag, bool strip)
    {
        var frame = new BoardFrame { Id = BoardOpFactory.NewId(), Title = title, X = place.X, Y = place.Y, W = place.Width, H = place.Height, ColorTag = tag, ShowPaletteStrip = strip, CreatedAt = Now() };
        state.ApplyOps([state.Session.Ops.UpsertFrame(frame, BoardOpFactory.NewBatchId())]);
        return frame.Id;
    }

    /// Gives a card the web address it came from, as the board tools' `sourceUrl` does.
    private static void Cite(BoardUiState state, string id)
    {
        var op = state.Session.Ops.UpsertItem(state.FindLiveItem(id)!, BoardOpFactory.NewBatchId());
        var node = JsonNode.Parse(op.Value!.Value.GetRawText())!;
        node["sourceUrl"] = "https://example.com/reference";
        state.ApplyOps([op with { Value = BoardJson.Parse(node.ToJsonString()) }]);
    }
}
