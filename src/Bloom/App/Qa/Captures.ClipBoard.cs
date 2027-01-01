using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-board: the board's window. Another board is opened from the list and the first one again, a card is found by the
    /// outline, and the AI is asked in the column at the right.
    private static Task BoardClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-board", async (_, check) =>
    {
        const double wide = 1180, high = 736;
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        using var stage = new ClipStage(wide + 2 * ClipEdge, high + 2 * ClipEdge, BackPicture("dark"));
        try
        {
            Theme.Apply("dark");
            string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
            SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
            SavePng(Dashboard(), chart);
            await OtherBoards(host.Boards, photo, chart);
            string title = Tr("봄 캠페인", "Spring campaign"), id = host.Boards.Create(title).Id;
            FillCampaign(new BoardUiState(host.Boards, id, Tr("나", "Me")), photo, chart);
            await host.Boards.CloseAsync(id);
            var window = host.OpenBoard(id)!;
            (window.Width, window.Height) = (wide, high);
            await Task.Delay(400);
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            var all = (FrameworkElement)window.Content;
            stage.Put(all, new Point(ClipEdge, ClipEdge), () => Radii.Window);

            using var clip = Film(stage, dir, "board");
            await clip.Go(new Point(wide * .62, high * .72), 0.04);
            await clip.Hold(0.6);
            await Press(Tr("로고 후보", "Logo options"), 0.6);
            await ClipRecorder.Until(() => window.ShownId != id);
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            check("the other board is in the same window", window.ShownId != id);
            await clip.Hold(1.0);
            await Press(title, 0.4);
            await ClipRecorder.Until(() => window.ShownId == id);
            window.SurfaceForQa.FitToContent();
            await CoversMade();
            await clip.Hold(0.6);

            var outline = Called(window.SideForQa, Tr("목차", "Outline"));
            await clip.Go(outline, 0.45);
            await clip.Press();
            await clip.Hold(0.5);
            await Press(Tr("촬영 준비 체크리스트", "Shoot checklist"), 0.45);
            await clip.Hold(1.2);

            await clip.Go(Called(window.ToolsForQa, "AI"), 0.6);
            await clip.Press();
            await clip.Hold(0.4);
            check("the AI's column is out", window.ChatForQa.IsVisible);
            var ask = window.ChatForQa.Panel.BoxesForQa.Ai;
            await clip.Go(ask, 0.45, 0.4);
            await clip.Type(Said("남은 일을 카드로 나눠 줘", "Split what is left into cards"), text => ask.Text = text, En ? 26 : 16);
            await clip.Hold(0.9);
            await Finish(clip, check);

            // a line of the side, called so
            async Task Press(string name, double seconds)
            {
                BoardSideRow Line() => Seen<BoardSideRow>(window.SideForQa).First(r => r.IsVisible && Seen<TextBlock>(r).Any(t => t.Text == name));
                await clip.Go(Line(), seconds, 0.5);
                await clip.Press();
            }
        }
        finally
        {
            BoardWindow.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
        }
    });
}
