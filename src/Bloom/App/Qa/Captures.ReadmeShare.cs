using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Host;
using Bloom.Board.WebViewer;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// The README board as its host sees it while shared, for the update log's picture: a guest's laser drawn round the
    /// colour card and a second guest waiting to be let in (R-board-share), then the first guest's message with the
    /// chat opened on it (R-board-chat). The share runs on this PC only (loopback, nobody joins); the guests'
    /// events are raised as its server raises them, and the chimes follow the data folder's notice sound.
    private static async Task ReadmeShareScreens(BoardManager manager, string boardId, BoardWindow window, string dir)
    {
        const string guestId = "qa-guest-1";
        string guest = Tr("민아", "Mina");
        window.StateForQa.SetChatOpen(false);
        await manager.StartShareAsync(boardId, new BoardShareOptions
        {
            Transport = BoardShareTransport.LocalOnly,
            AllowEdit = true,
            AllowViewCursor = true,
            AllowViewChat = true,
            ViewerHtml = BoardWebViewerAssets.GetHtml,
        }).ConfigureAwait(true);
        await Task.Delay(AiToastWait); // the AI's undo toast above the notices goes first
        try
        {
            await SharedBoardShots(manager, boardId, window, dir, guestId, guest);
        }
        finally
        {
            await manager.StopShareAsync(boardId).ConfigureAwait(true);
        }
    }

    /// How long the board's AI toast stays (BoardToast.Stay), and a little more.
    private static readonly TimeSpan AiToastWait = TimeSpan.FromSeconds(10.5);

    private static async Task SharedBoardShots(BoardManager manager, string boardId, BoardWindow window, string dir, string guestId, string guest)
    {

        // one loop round the colour card (0, 224, 340 x 160), a dot every 25 ms like a moving pointer
        const int steps = 24;
        for (int i = 0; i <= steps; i++)
        {
            double a = (Math.PI * 2 * i / steps) - (Math.PI / 2);
            manager.RaiseCursorMoved(new BoardCursorMoved(boardId, guestId, guest, 170 + (Math.Cos(a) * 205), 304 + (Math.Sin(a) * 105), 1));
            await Task.Delay(25);
        }
        var waiting = new WaitingClient("qa-guest-2", Tr("준", "Joon"), ShareRole.Edit, AdmissionState.Pending, DateTimeOffset.UtcNow, true, 0, "");
        manager.RaiseSharePeers(new BoardSharePeers(boardId, [waiting]));
        await Task.Delay(150);
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "R-board-share.png"));

        string text = Tr("가운데 빨강을 포인트 색으로 쓰면 어떨까요?", "How about the red in the middle as the accent?");
        manager.AppendPeerChat(boardId, new BoardChatMessage(BoardOpFactory.NewId(), guestId, guest, "view", text, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
        window.StateForQa.SetChatOpen(true, BoardChatTab.Team); // as the message's card does when clicked
        await Task.Delay(800);
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "R-board-chat.png"));
    }
}
