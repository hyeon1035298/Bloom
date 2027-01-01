using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Bloom.Board;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// With BLOOM_QA_GLASS_WINDOWS=board, capture the board and its AI column in both themes
/// against a picture and against the most demanding solid background for text contrast.
internal static partial class Captures
{
    private const double WorkWide = 1240, WorkTall = 796;

    private static async Task GlassBoard(Host host, string file, Window backdrop, Win32.RECT monitor)
    {
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        try
        {
            string dir = Path.GetDirectoryName(file) ?? ".";
            string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
            SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
            SavePng(Dashboard(), chart);
            await OtherBoards(host.Boards, photo, chart);
            string id = host.Boards.Create(Tr("봄 캠페인", "Spring campaign")).Id;
            FillCampaign(new BoardUiState(host.Boards, id, Tr("나", "Me")), photo, chart);
            if (host.OpenBoard(id) is not { } window) return;
            await OnGlass(window, backdrop);
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            window.StateForQa.SetChatOpen(true, BoardChatTab.Ai);
            await WorkLooks(window, "board", file, backdrop, monitor);
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
        }
    }

    /// The window grabbed in GlassStyle in each theme over the picture and over the plain backdrop hardest on that theme's
    /// words.
    private static async Task WorkLooks(Window window, string name, string file, Window backdrop, Win32.RECT monitor)
    {
        var log = new StringBuilder();
        IntPtr h = new WindowInteropHelper(window).Handle;
        foreach (string theme in new[] { "dark", "light" })
        {
            SettingEffects.UiStyle(GlassStyle);
            Theme.Apply(theme);
            foreach (bool plain in new[] { false, true })
            {
                backdrop.Background = !plain && BackPicture(theme) is { } picture ? picture : theme == "dark" ? System.Windows.Media.Brushes.White : System.Windows.Media.Brushes.Black;
                await Task.Delay(1200);
                string look = $"{name}-{theme}{(plain ? "-plain" : "")}";
                if (Covers(backdrop, monitor)) Grab(h, file.Replace(".png", $"-{look}.png"), monitor);
                Placed(log, look, h);
                Under(log, look, h);
            }
        }
        SettingEffects.UiStyle(UiStyle.DefaultKey);
        await File.AppendAllTextAsync(file.Replace(".png", "-work.txt"), log.ToString());
    }

    /// A window that opened off the screen, on the backdrop, never activated.
    private static async Task OnGlass(Window window, Window backdrop)
    {
        IntPtr h = new WindowInteropHelper(window).Handle;
        Quiet(h);
        (window.Width, window.Height) = (WorkWide, WorkTall);
        var at = backdrop.PointToScreen(new Point(200, 140));
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, (int)at.X, (int)at.Y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        await Task.Delay(700);
    }
}
