using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-glass`: the board window in 글래스, dark then light, on a window off the screen with five boards in the
/// list: the list beside the board (bd-1), the outline (bd-2), the pen's colours (bd-3), the 카드 drawer (bd-4), the side
/// folded with a picture chosen and the AI's chat open (bd-5), both chats beside the list (bd-6, bd-7), the document
/// (bd-8), a new board (bd-9), a board deleted (bd-10), the share popover (bd-11), a narrow window with the side over
/// the board (bd-12), and a card chosen with its work card (bd-13).
internal static partial class Captures
{
    private const double GlassBoardWide = 1204, GlassBoardTall = 760, GlassBoardNarrow = 860;

    /// Where the board's own zero lies on the canvas in the pictures at 100%.
    private const double SceneLeft = -2, SceneTop = 8;

    private static async Task BoardGlassScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        var settings = Settings.Current;
        string was = settings.UiStyle;
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        try
        {
            var manager = host.Boards;
            string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
            SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
            SavePng(Dashboard(), chart);
            await OtherBoards(manager, photo, chart);
            string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            FillScene(new BoardUiState(manager, boardId, Tr("나", "Me")), photo, chart);
            await manager.CloseAsync(boardId);
            Talk(manager, boardId);

            foreach (string theme in new[] { "dark", "light" })
            {
                settings.UiStyle = UiStyle.GlassKey;
                UiStyle.RaiseChanged();
                Theme.Apply(theme);
                if (host.OpenBoard(boardId) is not { } window)
                {
                    log.AppendLine("board: not opened");
                    return;
                }
                (window.Width, window.Height) = (GlassBoardWide, GlassBoardTall);
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                await Task.Delay(300);
                await GlassScenes(window, dir, $"{theme}-", manager, boardId);
                window.Close();
                await Task.Delay(300);
            }
        }
        catch (Exception e)
        {
            log.AppendLine("error: " + e);
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            settings.UiStyle = was;
            Theme.Apply(settings.Theme);
            UiStyle.RaiseChanged();
            await File.WriteAllTextAsync(Path.Combine(dir, "board-glass.txt"), log.ToString());
        }
    }

    private static async Task GlassScenes(BoardWindow window, string dir, string theme, BoardManager manager, string boardId)
    {
        var state = window.StateForQa;
        var surface = window.SurfaceForQa;
        Task AtScene(double zoom = 1) => ViewAt(state, surface, new Point(((surface.ActualWidth / 2) - SceneLeft) / zoom, ((surface.ActualHeight / 2) - SceneTop) / zoom), zoom);
        async Task Take(string name)
        {
            await Task.Delay(350);
            Shoot(window, dir, "bd-" + theme + name);
        }

        await AtScene();
        await CoversMade();
        await Take("1-list");

        window.SideForQa.ShowTab(BoardSideTab.Outline);
        state.SetSelection([state.Doc.Items.First(i => i.Kind == BoardItemKind.ColorToken).Id]);
        await Take("2-outline");
        state.ClearSelection();
        window.SideForQa.ShowTab(BoardSideTab.Boards);

        state.SetTool(BoardTool.Pen);
        await Take("3-pen");
        state.SetTool(BoardTool.Select);
        window.ToolsForQa.OpenDrawerForQa();
        await Take("4-drawer");
        window.ToolsForQa.CloseDrawer();

        string picture = state.Doc.Items.First(i => i.Kind == BoardItemKind.Image).Id;
        window.FoldSideForQa(true);
        state.SetChatOpen(true, BoardChatTab.Ai);
        state.SetSelection([picture], picture);
        await Task.Delay(300);
        await ViewAt(state, surface, new Point(((surface.ActualWidth / 2) - 20) / 0.95, ((surface.ActualHeight / 2) - 78) / 0.95), 0.95);
        await Take("5-folded-ai");
        window.FoldSideForQa(false);
        state.ClearSelection();
        await Task.Delay(300);
        surface.FitToContent();
        await Take("6-ai");

        await manager.StartShareAsync(boardId, new BoardShareOptions { Transport = BoardShareTransport.LocalOnly });
        state.SetChatOpen(true, BoardChatTab.Team);
        await Take("7-team");
        await manager.StopShareAsync(boardId);
        state.SetChatOpen(false);

        var note = state.Doc.Items.FirstOrDefault(i => i.DeletedAt is null && i.Kind == BoardItemKind.Markdown);
        if (note is null)
        {
            PutText(state, Tr("촬영 준비", "Shoot prep"), "## " + Tr("할 일\n- [x] 콘셉트 보드 확정\n- [x] 모델 섭외\n- [ ] 소품 목록 정리\n\n비 오는 날의 **따뜻한 색**을 찾습니다. 우산, 장화, 젖은 길 위의 꽃잎이 중심입니다.", "To do\n- [x] Settle the concept board\n- [x] Book the model\n- [ ] List the props\n\nWe look for the **warm colours** of a rainy day, in umbrellas, boots and petals on a wet road."), 1400, 0, 320, 300);
            note = state.Doc.Items.First(i => i.DeletedAt is null && i.Kind == BoardItemKind.Markdown);
        }
        state.SetViewMode(BoardViewMode.Document);
        window.DocumentViewForQa.FocusMarkdownItem(note.Id);
        await Take("8-document");
        state.SetViewMode(BoardViewMode.Board);

        window.NewBoard();
        await Task.Delay(500);
        await Take("9-new");
        string made = window.ShownId;
        window.ShowBoard(boardId);
        await Task.Delay(400);
        (state, surface) = (window.StateForQa, window.SurfaceForQa);
        await AtScene();
        await window.DeleteForQaAsync(made);
        await Take("10-deleted");

        state.SetSharePopoverOpen(true);
        await Take("11-share");
        state.SetSharePopoverOpen(false);

        window.Width = GlassBoardNarrow;
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(300);
        window.FoldSideForQa(false);
        await Take("12-narrow-peek");
        window.FoldSideForQa(true);
        state.SetChatOpen(false);
        window.Width = GlassBoardWide;
        await Task.Delay(300);

        await AtScene();
        string colour = state.Doc.Items.First(i => i.Kind == BoardItemKind.ColorToken).Id;
        state.SetSelection([colour], colour);
        state.SetWorkCardAsked(true);
        await Take("13-work-card");
    }

    /// What was said on the board before: an ask to the AI with its answer and the checklist it made, and two lines
    /// between two people.
    private static void Talk(BoardManager manager, string boardId)
    {
        var ui = Checklist();
        manager.UiChat.Save(boardId, new BoardUiChatSurface { SurfaceId = ChatSurfaceId, Library = ui.Library, Title = ui.Title, Program = ui.Program, State = ui.State, CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        string folder = manager.BoardDir(boardId), aiDir = Path.Combine(folder, BoardAiCoordinator.AiChatFolder);
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardOpFactory.NewId(), manager.ActorId, Tr("나", "Me"), "host", Tr("촬영 전에 챙길 것 정리해 줘", "List what to get ready before the shoot"), null, now - 4000));
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardOpFactory.NewId(), BoardAiCoordinator.AiAuthorId, "AI", "host", Tr("다섯 가지로 정리했습니다. 체크하면서 쓰면 됩니다.", "Here are five things. Check them off as you go."), null, now - 2000));
        BoardChatLog.Append(aiDir, new BoardChatMessage(BoardAiCoordinator.UiMessagePrefix + ChatSurfaceId, BoardAiCoordinator.UiAuthorId, "AI", "host", ui.Title, null, now));
        BoardChatLog.Append(folder, new BoardChatMessage(BoardOpFactory.NewId(), "peer-1", Tr("하늘", "Sky"), "editor", Tr("B안 장화 색이 제일 먼저 눈에 들어옵니다", "The boots in option B catch the eye first"), null, now - 200_000));
        BoardChatLog.Append(folder, new BoardChatMessage(BoardOpFactory.NewId(), manager.ActorId, Tr("나", "Me"), "host", Tr("좋습니다, 그 색으로 갑시다", "Good, that colour it is"), null, now - 100_000));
    }
}
