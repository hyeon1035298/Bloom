using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board-more-glass`: the board window in 글래스 where its room or what it holds is out of the ordinary, dark then
/// light: the smallest window alone, with the chat and with the pen (bm-1, bm-2, bm-3), one as large as a screen (bm-4,
/// and the other kinds of card in bm-6), a shared board with a guest on it and one waiting (bm-5), and a board of two
/// hundred cards (bm-7). What panning and zooming that board costs is in board-more-glass.txt.
internal static partial class Captures
{
    private const double SmallestWide = 860, SmallestTall = 560, ScreenWide = 1920, ScreenTall = 1040;

    /// The large board: how many cards, how many beside each other and how far apart.
    private const int CrowdCards = 200, CrowdAcross = 20, CrowdStep = 230;

    /// One run of a pan or a zoom: its frames, when it turns back, and how far a frame moves the view (pixels) or scales it.
    private const int MoveFrames = 90, MoveTurn = 30, PanEach = 9, DrawnFrames = 12;
    private const double ZoomEach = 1.012, CrowdZoom = 0.5;

    private static async Task BoardMoreScreens(Host host, Launcher w, string dir)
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
            string boardId = manager.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            var filled = new BoardUiState(manager, boardId, Tr("나", "Me"));
            FillScene(filled, photo, chart);
            FillNotes(filled);
            FillKinds(filled, photo, chart);
            FillStamps(filled);
            await manager.CloseAsync(boardId);
            Talk(manager, boardId);
            string note = filled.Doc.Items.First(i => i.Kind == BoardItemKind.Sticky).Id;
            BoardChatLog.Append(manager.BoardDir(boardId), new BoardChatMessage(BoardOpFactory.NewId(), "peer-1", Tr("하늘", "Sky"), "editor", Tr("로고는 조금만 더 작게 부탁합니다", "A slightly smaller logo, please"), note, Now()));
            string crowd = await Crowd(manager, photo, chart);

            settings.UiStyle = UiStyle.GlassKey;
            UiStyle.RaiseChanged();
            foreach (string theme in new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                if (host.OpenBoard(boardId) is not { } window)
                {
                    log.AppendLine("board: not opened");
                    return;
                }
                await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded);
                await Rooms(window, dir, theme);
                await Guests(window, dir, theme, manager, boardId);
                await Crowded(window, dir, theme, crowd, log);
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
            await File.WriteAllTextAsync(Path.Combine(dir, "board-more-glass.txt"), log.ToString());
        }
    }

    private static async Task Rooms(BoardWindow window, string dir, string theme)
    {
        var state = window.StateForQa;
        (window.Width, window.Height) = (SmallestWide, SmallestTall);
        await Task.Delay(300);
        window.SurfaceForQa.FitToContent();
        await CoversMade();
        Shoot(window, dir, $"bm-{theme}-1-smallest");
        state.SetChatOpen(true, BoardChatTab.Ai);
        await Task.Delay(400);
        Shoot(window, dir, $"bm-{theme}-2-smallest-ai");
        state.SetChatOpen(false);
        state.SetTool(BoardTool.Pen);
        await Task.Delay(400);
        Shoot(window, dir, $"bm-{theme}-3-smallest-pen");
        state.SetTool(BoardTool.Select);

        (window.Width, window.Height) = (ScreenWide, ScreenTall);
        await Task.Delay(300);
        await ViewAt(state, window.SurfaceForQa, CardsTop, 1);
        Shoot(window, dir, $"bm-{theme}-4-large");
        await ViewAt(state, window.SurfaceForQa, CardsKinds, 1);
        Shoot(window, dir, $"bm-{theme}-6-kinds");
        (window.Width, window.Height) = (GlassBoardWide, GlassBoardTall);
        await Task.Delay(300);
    }

    /// Two guests join over this PC alone: one is let in and points at a card, the other waits at the door.
    private static async Task Guests(BoardWindow window, string dir, string theme, BoardManager manager, string boardId)
    {
        const string GuestColor = "#5FA8D3";
        string first = Tr("하늘", "Sky");
        var state = window.StateForQa;
        var share = await manager.StartShareAsync(boardId, new BoardShareOptions { Transport = BoardShareTransport.LocalOnly });
        using var here = await Joined(share, first);
        using var waits = await Joined(share, Tr("민호", "Minho"));
        await Task.Delay(400);
        if (share.Peers.FirstOrDefault(p => p.Nick == first) is { } peer) share.ApprovePeer(peer.ClientId);
        await ViewAt(state, window.SurfaceForQa, CardsTop, 1);
        state.SetChatOpen(true, BoardChatTab.Team);
        await Task.Delay(500);
        state.UpdateRemoteCursor(new BoardRemoteCursor("peer-1", first, GuestColor, CardsTop.X, CardsTop.Y, Now()));
        await Task.Delay(200);
        Shoot(window, dir, $"bm-{theme}-5-guests");
        state.SetSharePopoverOpen(true);
        await Task.Delay(300);
        Shoot(window, dir, $"bm-{theme}-5-guests-share");
        state.SetSharePopoverOpen(false);
        state.SetChatOpen(false);
        await manager.StopShareAsync(boardId);
        await Task.Delay(300);
    }

    private static async Task<ClientWebSocket> Joined(BoardHostProcess share, string nick)
    {
        var socket = new ClientWebSocket();
        socket.Options.Proxy = null;
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{share.LocalPort}/ws?t={share.ViewLink!.Token}&nick={Uri.EscapeDataString(nick)}"), CancellationToken.None);
        return socket;
    }

    private static async Task<string> Crowd(BoardManager manager, string photo, string chart)
    {
        const double Side = 200;
        string id = manager.Create(Tr("카드 이백 장", "Two hundred cards")).Id;
        var state = new BoardUiState(manager, id, Tr("나", "Me"));
        StickyColor[] tints = [StickyColor.Rose, StickyColor.Amber, StickyColor.Mint, StickyColor.Sky, StickyColor.Lavender];
        for (int i = 0; i < CrowdCards; i++)
        {
            double x = i % CrowdAcross * CrowdStep, y = i / CrowdAcross * CrowdStep;
            if (i % 4 == 0) PutPicture(state, i % 8 == 0 ? photo : chart, x, y, Side, Side);
            else if (i % 4 == 1) PutText(state, Tr("촬영 준비", "Shoot prep"), Tr("- [x] 모델 섭외\n- [ ] 소품 목록 정리", "- [x] Book the model\n- [ ] List the props"), x, y, Side, Side);
            else PutNote(state, Tr("장소 확인", "Check the place"), tints[i % tints.Length], x, y);
        }
        await manager.CloseAsync(id);
        return id;
    }

    private static async Task Crowded(BoardWindow window, string dir, string theme, string crowd, StringBuilder log)
    {
        window.ShowBoard(crowd);
        await Task.Delay(700);
        var (state, surface) = (window.StateForQa, window.SurfaceForQa);
        var middle = new Point(CrowdAcross * CrowdStep / 2, CrowdCards / CrowdAcross * CrowdStep / 2);
        await ViewAt(state, surface, middle, CrowdZoom);
        await Task.Delay(500);
        Shoot(window, dir, $"bm-{theme}-7-crowd");

        double core = CyclesOfACore();
        for (int round = 1; round <= 3; round++)
        {
            string pan = await ViewMoves(core, state, onward => state.Viewport.PanX += onward ? PanEach : -PanEach);
            string zoom = await ViewMoves(core, state, onward => state.Viewport.SetZoom(state.Viewport.Zoom * (onward ? ZoomEach : 1 / ZoomEach)));
            log.AppendLine($"{theme} {round}: pan {pan}; zoom {zoom}; the window drawn whole while it pans {DrawnWhole(window, state):0.0} ms");
            await ViewAt(state, surface, middle, CrowdZoom);
        }
    }

    /// The CPU a view that moves in every frame takes, there and back again.
    private static async Task<string> ViewMoves(double core, BoardUiState state, Action<bool> step)
    {
        int frames = 0;
        var done = new TaskCompletionSource();
        ulong from = Cycles();
        var clock = Stopwatch.StartNew();
        CompositionTarget.Rendering += Step;
        await done.Task;
        CompositionTarget.Rendering -= Step;
        double used = (Cycles() - from) / core * 1000 / MoveFrames;
        return $"{used:0.00} ms of a core a frame at {MoveFrames / clock.Elapsed.TotalSeconds:0} frames a second";

        void Step(object? sender, EventArgs e)
        {
            if (frames == MoveFrames)
            {
                done.TrySetResult();
                return;
            }
            step(frames++ / MoveTurn % 2 == 0);
            state.NotifyViewportChanged();
        }
    }

    /// The middle time (ms) to draw the whole window anew after each step of a pan.
    private static double DrawnWhole(BoardWindow window, BoardUiState state)
    {
        const double Dpi = 96;
        var content = (FrameworkElement)window.Content;
        var picture = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, Dpi, Dpi, PixelFormats.Pbgra32);
        var took = new double[DrawnFrames];
        for (int i = 0; i < DrawnFrames; i++)
        {
            state.Viewport.PanX += PanEach;
            state.NotifyViewportChanged();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            var clock = Stopwatch.StartNew();
            picture.Clear();
            picture.Render(content);
            took[i] = clock.Elapsed.TotalMilliseconds;
        }
        Array.Sort(took);
        return took[DrawnFrames / 2];
    }

    /// What the process has used of the CPU. Its times would do for seconds of work, but they are counted in ticks of
    /// 16 ms, and a frame takes less.
    private static ulong Cycles() => QueryProcessCycleTime(Process.GetCurrentProcess().Handle, out ulong c) ? c : 0;

    /// The cycles a thread counts in a second in which nothing else takes its core.
    private static double CyclesOfACore()
    {
        double most = 0;
        for (int i = 0; i < 20; i++)
        {
            _ = QueryThreadCycleTime(GetCurrentThread(), out ulong from);
            long start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 3) { }
            double took = Stopwatch.GetElapsedTime(start).TotalSeconds;
            _ = QueryThreadCycleTime(GetCurrentThread(), out ulong to);
            most = Math.Max(most, (to - from) / took);
        }
        return most;
    }

    [DllImport("kernel32.dll")] private static extern bool QueryProcessCycleTime(IntPtr process, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
}
