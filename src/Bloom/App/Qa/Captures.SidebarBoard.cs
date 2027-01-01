using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Board.App;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set sidebar-board`: a board opened from the sidebar in the launcher, with the sidebar out and away, with the
    /// board list out, in Liquid and at the launcher's smallest, then the same page in a board window. sidebar-board.txt: the widths.
    private static async Task SidebarBoardScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the sidebar scenes.");
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands);
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        var log = new StringBuilder();
        void Press(string name) => ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(
            Seen<InvokeBorder>(w.FrameForQa).Last(b => b.IsVisible && AutomationProperties.GetName(b) == name)).GetPattern(PatternInterface.Invoke)!).Invoke();
        try
        {
            string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
            SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
            SavePng(Dashboard(), chart);
            string id = host.Boards.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            var filled = new BoardUiState(host.Boards, id, Tr("나", "Me"));
            FillScene(filled, photo, chart);
            FillNotes(filled);
            await host.Boards.CloseAsync(id);

            (s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands) = (UiStyle.DefaultKey, false, null);
            UiStyle.RaiseChanged();
            Theme.Apply("dark");
            (w.Width, w.Height) = (1184, 700);
            await Shot(w, dir, "side-board-0-home", Mode.Root, "");
            Press(Tr("보드", "Board"));

            async Task Take(string name)
            {
                await Task.Delay(500);
                var room = BoardOwners.PlaceOf(id)!.Room!;
                room.Page.Surface.FitToContent();
                await CoversMade();
                await Snap(w, dir, name);
                log.AppendLine($"{name}: launcher {w.Width:0}x{w.Height:0}, view {room.ActualWidth:0}, list {room.Shares.Side:0}, board {room.Page.ActualWidth:0}, tool row {room.Page.Tools.WidthForQa}, {room.Page.Head.RoomForQa}");
            }
            await Take("side-board-1-rail");
            Press(Tr("보드 목록", "Boards"));
            await Take("side-board-2-list");
            Press(Tr("보드 목록", "Boards"));
            s.HomeSidebarHidden = true;
            w.RefreshHomeSidebar();
            await Take("side-board-3-no-rail");
            (s.UiStyle, s.HomeSidebarHidden) = (UiStyle.LiquidKey, false);
            UiStyle.RaiseChanged();
            w.RefreshHomeSidebar();
            await Take("side-board-7-liquid");
            (s.UiStyle, s.HomeSidebarHidden) = (UiStyle.DefaultKey, true);
            UiStyle.RaiseChanged();
            w.RefreshHomeSidebar();
            (w.Width, w.Height) = (LauncherSize.MinWidth, LauncherSize.MinHeight);
            await Take("side-board-4-smallest");
            Press(Tr("보드 목록", "Boards"));
            await Take("side-board-5-smallest-list");
            (w.Width, w.Height) = (1184, 700);

            Press(Tr("창으로 열기 (Ctrl+Shift+O)", "Open in a Window (Ctrl+Shift+O)"));
            await Task.Delay(500);
            if (BoardOwners.PlaceOf(id) is not BoardWindow window) throw new InvalidOperationException("The board did not go on in a window.");
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            Shoot(window, dir, "side-board-6-window");
            log.AppendLine($"after it: launcher on {w.Mode}");
        }
        finally
        {
            BoardOwners.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
            w.Go(Mode.Root);
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands) = saved;
            UiStyle.RaiseChanged();
            await File.WriteAllTextAsync(Path.Combine(dir, "sidebar-board.txt"), log.ToString());
        }
    }
}
