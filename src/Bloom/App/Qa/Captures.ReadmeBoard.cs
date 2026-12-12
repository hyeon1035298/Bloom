using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// The zoom the README's board is seen at, at most (all of it left of the chat).
    private const double ReadmeBoardZoom = 1.0;

    /// The README's board (R-board, in the readme set's dark at 2×): a poster, its colours and a note, the budget card the
    /// board AI put beside them (a table and two charts), and the chat that asked for it with the card's undo line. Before
    /// it, the same view while the card is half written (R-board-draft), for the update log's picture. The turn is the
    /// draft scenes' script (QaBoardAiRunner, no CLI); its words are theirs. After it, the board as a shared one sees it
    /// (ReadmeShareScreens).
    private static async Task ReadmeBoardScreens(Host host, string dir)
    {
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        var manager = host.Boards;
        string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
        Poster(dir);
        string imageId = Host.AddImageCard(manager, boardId, Path.Combine(dir, "palette-poster.png"));
        if (host.OpenBoard(boardId) is not { } window)
        {
            BoardWindow.OffScreenForQa = offscreen;
            return;
        }
        try
        {
            for (int i = 0; i < 40 && !window.IsLoaded; i++) await Task.Delay(100);
            var state = window.StateForQa;
            var surface = window.SurfaceForQa;
            window.UiCardsForQa.Kit.Shell = new QaShell();
            window.ChatForQa.Panel.SurfaceKit.Shell = window.UiCardsForQa.Kit.Shell;
            state.RefreshSnapshot();
            state.ApplyOps([Moved(state, imageId, 0, 0, 320, 200, 0, state.NextZ())]);
            var colors = BoardItem.Create(BoardItemKind.ColorToken);
            colors.ColorToken!.SourceMode = ColorSourceMode.Seed;
            colors.ColorToken.SeedHex = "#D1495B";
            colors.ColorToken.PaletteHex = ["#F2A541", "#D1495B", "#7FB7BE", "#3C6E71", "#2E294E"]; // the poster's own
            (colors.X, colors.Y, colors.W, colors.H, colors.Z) = (0, 224, 340, 160, state.NextZ());
            var note = BoardItem.Create(BoardItemKind.Sticky);
            note.Sticky!.Text = Tr("견적은 3월 첫 주까지 받기", "Get quotes by the first week of March");
            (note.X, note.Y, note.W, note.H, note.Z) = (344, 0, 158, 158, state.NextZ());
            state.ApplyOps([state.Session.Ops.UpsertItem(colors), state.Session.Ops.UpsertItem(note)]);
            state.SetChatOpen(true, BoardChatTab.Ai);

            var turn = new DraftTurn(Tr("촬영 예산", "Shoot budget"), StreamBudgetProgram(), null, null)
            {
                Before = Tr("견적 메모의 다섯 항목을 정리해 보드에 놓겠습니다.", "I'll organize the five items from the quote notes and put them on the board."),
                After = Tr("촬영 예산 카드를 보드에 놓았습니다. 합계는 340만 원입니다.", "The shoot budget card is on the board. The total is 3.4 million won."),
            };
            turn.Landed.Go.TrySetResult();
            var run = StartDraftTurn(manager, boardId, turn, Tr("촬영 예산을 표와 차트로 정리해서 보드에 놓아 줘", "Put the shoot budget on the board as a table and chart"));

            // one view for both pictures, so the update log's fade from one to the other keeps everything in place
            await turn.Placed.Reached.Task.WaitAsync(DraftWait);
            await Task.Delay(200);
            if (surface.DraftLayer.Keys.Select(surface.DraftLayer.BoundsOf).FirstOrDefault() is { } spot)
                await DraftInSight(state, surface, spot, ReadmeBoardZoom);
            turn.Placed.Go.TrySetResult();
            await turn.Half.Reached.Task.WaitAsync(DraftWait);
            await Task.Delay(400);
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "R-board-draft.png"));
            turn.Half.Go.TrySetResult();

            await manager.Ai.WhenDone(run.RunId).WaitAsync(DraftWait);
            await Task.Delay(1000);
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "R-board.png"));
            await ReadmeShareScreens(manager, boardId, window, dir);
        }
        finally
        {
            QaBoardAiRunner.Shared.Script = null;
            window.Close();
            BoardWindow.OffScreenForQa = offscreen;
        }
    }
}
