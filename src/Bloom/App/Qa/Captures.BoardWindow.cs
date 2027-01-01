using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-window`: the parts round the board, on a window off the screen with five boards in the list: the list
/// and a row's menu (bw-1), the outline (bw-2), the line over a picture with a filter picked, its 더보기 and a colour's
/// place under it (bw-3), the pen's colours (bw-4) and the 카드 drawer (bw-5), both chat tabs on a board shared to
/// nobody (bw-6, bw-7), with the cards an @ offers and 대화 비우기 asking, the side folded beside the open chat (bw-8), the document drawn and in writing (bw-9), a new
/// board (bw-10), a board deleted and brought back (bw-11), the narrowest window with and without the chat (bw-12), then
/// the list, the picture's line and the new board in the light theme and in 글래스 (bw-13), and a board with
/// every card (bw-14, Captures.BoardCards.cs). How long the window took to open and what the process holds, the widths and
/// what each step did are in board-window.txt.
internal static partial class Captures
{
    private const double WindowWide = 1240, WindowTall = 796, WindowNarrow = 860;

    private static async Task BoardWindowScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        bool offscreen = BoardWindow.OffScreenForQa;
        var settings = Settings.Current;
        string style = settings.UiStyle;
        BoardWindow.OffScreenForQa = true;
        try
        {
            var manager = host.Boards;
            string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
            SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
            SavePng(Dashboard(), chart);
            await OtherBoards(manager, photo, chart);
            string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            string imageId = FillCampaign(new BoardUiState(manager, boardId, Tr("나", "Me")), photo, chart);
            await manager.CloseAsync(boardId);

            var clock = Stopwatch.StartNew();
            if (host.OpenBoard(boardId) is not { } window)
            {
                log.AppendLine("board: not opened");
                return;
            }
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
            log.AppendLine($"opened: first layout and drawing after {clock.ElapsedMilliseconds} ms");
            (window.Width, window.Height) = (WindowWide, WindowTall);
            await Task.Delay(300);
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            log.AppendLine($"list: {window.SharesForQa}, boards {manager.ListLive().Count}");
            Shoot(window, dir, "bw-1-list");
            string other = manager.List().First(b => b.Id != boardId).Id;
            foreach ((string id, string name) in new[] { (boardId, "shown"), (other, "other") })
            {
                var rows = window.SideForQa.List.MenuItems(id);
                log.AppendLine($"menu of the {name} board: " + string.Join(" | ", rows.Select(r => r.Title.Length == 0 ? "(line)" : r.Title)));
                SaveMenu(rows, Path.Combine(dir, $"bw-1-menu-{name}.png"));
            }

            window.SideForQa.ShowTab(BoardSideTab.Outline);
            await Task.Delay(300);
            Shoot(window, dir, "bw-2-outline");
            window.SideForQa.ShowTab(BoardSideTab.Boards);

            await PictureLine(window, dir, log, imageId);
            await Tools(window, dir, log);
            await ChatColumn(window, dir, log, manager, boardId, imageId);
            await Document(window, dir, log);
            await NewAndDeleted(window, dir, log, manager);
            await Narrow(window, dir, log, imageId, boardId);
            await Looks(window, dir, settings, imageId, boardId, [(UiStyle.DefaultKey, "light"), (UiStyle.GlassKey, "dark"), (UiStyle.GlassKey, "light")]);
            await BoardCardScreens(window, dir, log, settings, manager, photo, chart);
            log.AppendLine($"held: private {Process.GetCurrentProcess().PrivateMemorySize64 >> 20} MB, managed {GC.GetTotalMemory(true) >> 20} MB");
            window.Close();
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            settings.UiStyle = style;
            Theme.Apply(settings.Theme);
            UiStyle.RaiseChanged();
            await File.WriteAllTextAsync(Path.Combine(dir, "board-window.txt"), log.ToString());
        }
    }

    // ── the scenes ──────────────────────────────────────────────────────────────────────────────

    private static async Task PictureLine(BoardWindow window, string dir, StringBuilder log, string imageId)
    {
        var state = window.StateForQa;
        var line = window.PictureLineForQa;
        state.SetSelection([imageId], imageId);
        await Task.Delay(400);
        log.AppendLine($"picture: line {line.Visibility}, stacked {line.StackedForQa}, {line.ActualWidth:0}x{line.ActualHeight:0} at {line.Margin.Left:0},{line.Margin.Top:0}, work card {window.WorkCardForQa.Visibility}");
        Shoot(window, dir, "bw-3-picture");

        var filters = AllIn<InvokeBorder>(line).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        Click(filters[Tr("좌우 반전", "Flip horizontal")]);
        Click(filters[Tr("더보기", "More")]);
        await Task.Delay(400);
        var card = state.FindLiveItem(imageId)!;
        log.AppendLine($"picture: filter {card.Image!.Filter}, more asked {state.WorkCardAsked}, work card {window.WorkCardForQa.Visibility}");
        Shoot(window, dir, "bw-3-picture-more");
        state.SetWorkCardAsked(false);
        Click(filters[Tr("원본", "Original")]);

        var hits = BoardImageStrip.Swatches(card.Image, BoardImageStrip.Of(card, state.Doc)!.Value)
            .Select(s => BoardImageStrip.HexAt(card, state.Doc, new Point(s.Place.X + (s.Place.Width / 2), s.Place.Y + 3)) == s.Hex).ToList();
        log.AppendLine($"picture: {hits.Count} colours, each found where it is drawn {hits.All(h => h)}, none above them {BoardImageStrip.HexAt(card, state.Doc, new Point(card.X + 30, card.Y + 60)) is null}");
        state.ClearSelection();
    }

    private static async Task Tools(BoardWindow window, string dir, StringBuilder log)
    {
        var state = window.StateForQa;
        state.SetTool(BoardTool.Pen);
        await Task.Delay(250);
        Shoot(window, dir, "bw-4-pen");
        state.SetTool(BoardTool.Select);
        window.ToolsForQa.OpenDrawerForQa();
        await Task.Delay(250);
        log.AppendLine($"drawer: open {window.ToolsForQa.DrawerOpen}");
        Shoot(window, dir, "bw-5-drawer");
        window.ToolsForQa.CloseDrawer();
    }

    /// The column opened on a fitted view, then on one zoomed in on the picture; the team's talk on a board shared to
    /// this PC alone.
    private static async Task ChatColumn(BoardWindow window, string dir, StringBuilder log, BoardManager manager, string boardId, string imageId)
    {
        var state = window.StateForQa;
        var surface = window.SurfaceForQa;
        surface.FitToContent();
        await Task.Delay(200);
        double fitted = state.Viewport.Zoom;
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        log.AppendLine($"chat on a fitted board: {window.SharesForQa}, zoom {fitted:0.000} -> {state.Viewport.Zoom:0.000}");
        Shoot(window, dir, "bw-6-ai");
        state.SetChatOpen(false);
        await Task.Delay(200);

        var card = state.FindLiveItem(imageId)!;
        state.SetSelection([imageId], imageId);
        await ViewAt(state, surface, new Point(card.X - 100, card.Y + 100), 1.25);
        double zoom = state.Viewport.Zoom, right = state.Viewport.WorldToScreen(new Point(card.X + card.W, card.Y)).X;
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        log.AppendLine($"chat on a zoomed board: zoom {zoom:0.000} -> {state.Viewport.Zoom:0.000}, the picture's right edge {right:0} -> {state.Viewport.WorldToScreen(new Point(card.X + card.W, card.Y)).X:0} of {surface.ActualWidth:0}");
        Shoot(window, dir, "bw-6-ai-zoomed");
        state.SetChatOpen(false);

        await manager.StartShareAsync(boardId, new BoardShareOptions { Transport = BoardShareTransport.LocalOnly });
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string folder = manager.BoardDir(boardId);
        BoardChatLog.Append(folder, new BoardChatMessage(BoardOpFactory.NewId(), "peer-1", Tr("하늘", "Sky"), "editor", Tr("B안 장화 색이 제일 먼저 눈에 들어옵니다", "The boots in option B catch the eye first"), null, now - 200_000));
        BoardChatLog.Append(folder, new BoardChatMessage(BoardOpFactory.NewId(), manager.ActorId, Tr("나", "Me"), "host", Tr("좋습니다, 그 색으로 갑시다", "Good, that colour it is"), null, now - 100_000));
        state.RefreshSnapshot();
        surface.FitToContent();
        state.SetChatOpen(true, BoardChatTab.Team);
        await Task.Delay(500);
        Shoot(window, dir, "bw-7-team");
        var chat = window.ChatForQa.Panel;
        Click(AllIn<InvokeBorder>(chat).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == Tr("카드 멘션", "Mention a card")));
        await Task.Delay(300);
        // the list is a popup, a window of its own
        var list = PresentationSource.CurrentSources.OfType<System.Windows.Interop.HwndSource>().Select(s => s.RootVisual).OfType<FrameworkElement>().FirstOrDefault(r => r is not Window && AllIn<Row>(r).Any());
        if (list is not null) Shots.Save(list, Path.Combine(dir, "bw-7-mention.png"));
        else log.AppendLine("no list of cards after a press on @");
        chat.BoxesForQa.Team.Clear();
        window.FoldSideForQa(true);
        await Task.Delay(300);
        log.AppendLine($"side folded: {window.SharesForQa}, kept {Settings.Current.BoardSideFolded}");
        Shoot(window, dir, "bw-8-folded");
        window.FoldSideForQa(false);
        await manager.StopShareAsync(boardId);
        chat.AskClearForQa(); // only a conversation nobody else has can be emptied
        await Task.Delay(300);
        Shoot(window, dir, "bw-7-clear");
        state.SetChatOpen(false);
        await Task.Delay(300);
    }

    private static async Task Document(BoardWindow window, string dir, StringBuilder log)
    {
        var state = window.StateForQa;
        var note = state.Doc.Items.First(i => i.DeletedAt is null && i.Kind == BoardItemKind.Markdown);
        state.SetViewMode(BoardViewMode.Document);
        window.DocumentViewForQa.FocusMarkdownItem(note.Id);
        await Task.Delay(500);
        log.AppendLine($"document: side on {window.SideForQa.Tab}");
        Shoot(window, dir, "bw-9-document");
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(300);
        Shoot(window, dir, "bw-9-document-ai");
        state.SetChatOpen(false);
        state.SetViewMode(BoardViewMode.Board);
        await Task.Delay(200);
        log.AppendLine($"back on the board: side on {window.SideForQa.Tab}");
    }

    private static async Task NewAndDeleted(BoardWindow window, string dir, StringBuilder log, BoardManager manager)
    {
        string first = window.ShownId;
        window.NewBoard();
        await Task.Delay(700);
        string made = window.ShownId;
        log.AppendLine($"new board: shown in the same window {made != first}, start {window.EmptyStartForQa.Visibility}");
        Shoot(window, dir, "bw-10-new");
        window.SurfaceForQa.AddNote();
        await Task.Delay(200);
        log.AppendLine($"a note on it: start {window.EmptyStartForQa.Visibility}, cards {window.StateForQa.Doc.Items.Count(i => i.DeletedAt is null)}");

        window.ShowBoard(first);
        await Task.Delay(500);
        foreach (string id in new[] { manager.List()[^1].Id, first })
        {
            int before = manager.ListLive().Count;
            string title = manager.ListLive().Find(b => b.Id == id)!.Title, folder = manager.BoardDir(id);
            await window.DeleteForQaAsync(id);
            await Task.Delay(500);
            log.AppendLine($"deleted \"{title}\": boards {before} -> {manager.ListLive().Count}, folder {(Directory.Exists(folder) ? "kept" : "gone")}, the first board shown {window.ShownId == first}");
            Shoot(window, dir, id == first ? "bw-11-deleted-shown" : "bw-11-deleted");
            window.SideForQa.UndoBar.Undo();
            await Task.Delay(900);
            log.AppendLine($"brought back: boards {manager.ListLive().Count}, folder {(Directory.Exists(folder) ? "there" : "missing")}, the first board shown {window.ShownId == first}, cards {window.StateForQa.Doc.Items.Count(i => i.DeletedAt is null)}");
        }
    }

    private static async Task Narrow(BoardWindow window, string dir, StringBuilder log, string imageId, string boardId)
    {
        if (window.ShownId != boardId) window.ShowBoard(boardId);
        window.Width = WindowNarrow;
        await Task.Delay(300);
        var state = window.StateForQa;
        window.SurfaceForQa.FitToContent();
        state.SetSelection([imageId], imageId);
        await Task.Delay(300);
        log.AppendLine($"narrow: {window.SharesForQa}, line stacked {window.PictureLineForQa.StackedForQa}, {window.PictureLineForQa.ActualWidth:0}");
        Shoot(window, dir, "bw-12-narrow");
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        log.AppendLine($"narrow with the chat: {window.SharesForQa}, line stacked {window.PictureLineForQa.StackedForQa}, {window.PictureLineForQa.ActualWidth:0}, side kept folded {Settings.Current.BoardSideFolded}, chat width kept {Settings.Current.BoardChatWidth:0}");
        Shoot(window, dir, "bw-12-narrow-ai");
        window.FoldSideForQa(false);
        await Task.Delay(300);
        Shoot(window, dir, "bw-12-narrow-peek");
        window.FoldSideForQa(true);
        state.SetChatOpen(false);
        await Task.Delay(300);
        log.AppendLine($"narrow, the chat closed: {window.SharesForQa}");
        window.Width = WindowWide;
        await Task.Delay(300);
    }

    private static async Task Looks(BoardWindow window, string dir, Settings settings, string imageId, string boardId, (string Look, string Theme)[] looks)
    {
        foreach ((string look, string theme) in looks)
        {
            settings.UiStyle = look;
            UiStyle.RaiseChanged();
            Theme.Apply(theme);
            var state = window.StateForQa;
            window.SurfaceForQa.FitToContent();
            state.SetSelection([imageId], imageId);
            await CoversMade();
            Shoot(window, dir, $"bw-13-{look}-{theme}");
            window.NewBoard();
            await Task.Delay(700);
            Shoot(window, dir, $"bw-13-{look}-{theme}-new");
            window.ShowBoard(boardId);
            await Task.Delay(400);
        }
    }

    // ── what is on the boards ───────────────────────────────────────────────────────────────────

    private static async Task OtherBoards(BoardManager manager, string photo, string chart)
    {
        (string Title, Action<BoardUiState> Fill)[] boards =
        [
            (Tr("색 모음", "Colours"), state =>
            {
                StickyColor[] tints = [StickyColor.Rose, StickyColor.Amber, StickyColor.Mint, StickyColor.Sky, StickyColor.Lavender, StickyColor.Rose];
                for (int i = 0; i < tints.Length; i++) PutNote(state, "", tints[i], i % 3 * 220, i / 3 * 220);
            }),
            (Tr("포트폴리오 정리", "Portfolio"), state =>
            {
                for (int i = 0; i < 4; i++) PutPicture(state, i % 2 == 0 ? chart : photo, i % 2 * 420, i / 2 * 320, 400, 300);
            }),
            (Tr("로고 후보", "Logo options"), state =>
            {
                for (int i = 0; i < 9; i++) PutPicture(state, photo, i % 3 * 240, i / 3 * 190, 220, 170);
            }),
            (Tr("촬영 준비", "Shoot prep"), state =>
            {
                PutPicture(state, photo, 0, 0, 480, 340);
                PutNote(state, Tr("장소 확인", "Check the place"), StickyColor.Mint, 520, 0);
                PutText(state, Tr("준비물", "To bring"), Tr("- 우산 세 개\n- 장화\n- 반사판", "- three umbrellas\n- boots\n- a reflector"), 520, 230, 320, 240);
            }),
        ];
        foreach ((string title, var fill) in boards)
        {
            string id = manager.Create(title).Id;
            fill(new BoardUiState(manager, id, Tr("나", "Me")));
            await manager.CloseAsync(id);
        }
    }

    /// The board the captures stand on: a picture and a note linked to it, a text, a colour card and three pictures in a
    /// frame. The first picture's id.
    private static string FillCampaign(BoardUiState state, string photo, string chart)
    {
        string first = PutPicture(state, photo, 0, 0, 360, 300);
        string note = PutNote(state, Tr("로고 크기 확인\n포스터에서는 조금 더 작게", "Check the logo size\nA little smaller on the poster"), StickyColor.Amber, 440, 30);
        PutText(state, Tr("촬영 준비 체크리스트", "Shoot checklist"), "## " + Tr("할 일\n- [x] 콘셉트 보드 확정\n- [x] 모델 섭외\n- [ ] 소품 목록 정리\n\n비 오는 날의 **따뜻한 색**을 찾습니다. 우산, 장화, 젖은 길 위의 꽃잎이 중심입니다.", "To do\n- [x] Settle the concept board\n- [x] Book the model\n- [ ] List the props\n\nWe look for the **warm colours** of a rainy day, in umbrellas, boots and petals on a wet road."), 700, 0, 320, 300);
        new BoardCardMaker(state).ColorToken();
        state.ApplyOps([Moved(state, state.PrimarySelectedId!, 1060, 0, 340, 200, 0, state.NextZ())]);
        var frame = new BoardFrame { Id = BoardOpFactory.NewId(), Title = Tr("후보", "Options"), X = 0, Y = 360, W = 820, H = 300, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        state.ApplyOps([state.Session.Ops.UpsertFrame(frame, BoardOpFactory.NewBatchId())]);
        for (int i = 0; i < 3; i++)
        {
            var item = BoardJson.Clone(state.FindLiveItem(PutPicture(state, i == 1 ? chart : photo, 20 + (i * 265), 390, 245, 240))!);
            item.FrameId = frame.Id;
            item.Image!.Caption = Tr($"{"ABC"[i]}안", $"Option {"ABC"[i]}");
            state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        }
        state.ApplyOps(BoardLinks.Connect(state.Doc, state.Session.Ops, note, first, frame.CreatedAt));
        state.ClearSelection();
        return first;
    }

    private static string PutPicture(BoardUiState state, string file, double x, double y, double width, double height)
    {
        string id = Host.AddImageCard(state.Manager, state.BoardId, file);
        state.RefreshSnapshot();
        state.ApplyOps([Moved(state, id, x, y, width, height, 0, state.NextZ())]);
        return id;
    }

    private static string PutNote(BoardUiState state, string words, StickyColor tint, double x, double y)
    {
        var item = BoardItem.Create(BoardItemKind.Sticky, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        (item.X, item.Y, item.W, item.H, item.Z) = (x, y, 200, 200, state.NextZ());
        item.Sticky!.Text = words;
        item.Sticky.ColorSlot = tint;
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        return item.Id;
    }

    private static void PutText(BoardUiState state, string title, string text, double x, double y, double width, double height)
    {
        var item = BoardItem.Create(BoardItemKind.Markdown, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        (item.X, item.Y, item.W, item.H, item.Z) = (x, y, width, height, state.NextZ());
        item.Markdown!.Title = title;
        item.Markdown.Text = text;
        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
    }

    // ── small helpers ───────────────────────────────────────────────────────────────────────────

    private static void Shoot(BoardWindow window, string dir, string name) => Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, name + ".png"));

    /// The small pictures of the list are read and drawn on a thread of their own.
    private static async Task CoversMade()
    {
        const int Tries = 40;
        await Task.Delay(400);
        for (int i = 0; i < Tries && !BoardCovers.Idle; i++) await Task.Delay(100);
        await Task.Delay(200);
    }

    private static RenderTargetBitmap Drawn(FrameworkElement picture, double scale)
    {
        picture.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        picture.Arrange(new Rect(picture.DesiredSize));
        const double Dpi = 96;
        var made = new RenderTargetBitmap((int)(picture.ActualWidth * scale), (int)(picture.ActualHeight * scale), Dpi * scale, Dpi * scale, PixelFormats.Pbgra32);
        made.Render(picture);
        made.Freeze();
        return made;
    }
}
