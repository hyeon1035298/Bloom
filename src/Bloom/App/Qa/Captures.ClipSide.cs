using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Board.App;
using Bloom.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-side: the launcher's sidebar. Quick AI, a board and the notes open in the launcher itself, and the calculator is
    /// put on the list and opened.
    private static Task SideClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-side", async (_, check) =>
    {
        var s = Settings.Current;
        bool offscreen = BoardWindow.OffScreenForQa;
        BoardWindow.OffScreenForQa = true;
        try
        {
            ClipNotes();
            string id = ClipBoard(host, dir);
            await host.Boards.CloseAsync(id);
            (s.HomeSidebarHidden, s.SidebarCommands) = (false, null);
            using var stage = LauncherStage(w, 1136, 652);
            Theme.Apply("dark");
            SetClipHome(14, ("usage", 0, 12, 4), ("notes", 0, 4, 5), ("timers", 4, 4, 5), (Home.SystemKey, 8, 4, 5), ("week", 0, 12, 5));
            BoardRoom Room() => BoardOwners.PlaceOf(id)!.Room!;

            // every view once before, so that none is made while the pointer waits for it
            w.Go(Mode.Chat, "");
            await Task.Delay(300);
            w.Go(Mode.Root, "");
            host.ShowRecentBoard();
            await ClipRecorder.Until(() => BoardOwners.PlaceOf(id)?.Room is not null);
            await CoversMade();
            foreach (var mode in new[] { Mode.Notes, Mode.Calc, Mode.Root })
            {
                w.Go(mode, "");
                await Task.Delay(300);
            }
            w.Refresh(true);
            await Task.Delay(600);

            using var clip = Film(stage, dir, "side");
            await clip.Go(new System.Windows.Point(600, 440), 0.04);
            await clip.Hold(0.4);

            // a question asked and answered
            var t = new ChatThread { Id = "clip-side", Title = "", Model = "sonnet" };
            await Open("cmd:ai", 0.6);
            w.ShowChat(t);
            await clip.Hold(0.35);
            string ask = Said("제주 3박 일정 짜 줘, 첫날은 동쪽으로", "Plan three nights in Jeju, east side first");
            await clip.Type(ask, text => w.SetTextForQa(text), En ? 32 : 20);
            await clip.Hold(0.2);
            await Answer(w, clip, t, ask, Said(
                "제주 3박 일정입니다.\n\n1. **첫날** 성산, 섭지코지, 세화 해변\n2. **둘째 날** 한라산 둘레길, 서귀포 시장\n3. **셋째 날** 협재 해변, 애월 카페 거리",
                "Here are three nights in Jeju.\n\n1. **Day 1** Seongsan, Sehwa beach\n2. **Day 2** Hallasan trail, Seogwipo\n3. **Day 3** Hyeopjae beach, Aewol"));
            await clip.Hold(0.6);

            // a board
            await Open("cmd:board", 0.4);
            await ClipRecorder.Until(() => BoardOwners.PlaceOf(id)?.Room is { IsVisible: true });
            check("the board is in the launcher", w.Mode == Mode.Board);
            Room().Page.Surface.FitToContent();
            await CoversMade();
            await clip.Hold(1.0);

            // the notes
            await Open("cmd:notes", 0.45);
            await clip.Hold(0.7);

            // one more on the list, and opened. A press the pointer is not really over shuts the list (Launcher.Actions.cs), so
            // its line is run by itself.
            string more = Entry("calc");
            await clip.Go(Called(w, Tr("명령 고르기", "Choose Commands")), 0.45);
            await clip.Press();
            await clip.Hold(0.35);
            Row Line() => Seen<Row>(w.FrameForQa).Last(r => r.IsVisible && System.Windows.Automation.AutomationProperties.GetName(r) == more);
            Line().BringIntoView();
            await clip.Hold(0.15);
            await clip.Go(Line(), 0.5, 0.4);
            await clip.Grab(() => Line().Clicked!());
            check("the calculator is on the list", SidebarCommands.Has("calc"));
            await clip.Hold(0.45);
            w.CloseActionsForQa();
            await clip.Hold(0.15);
            await Open("calc", 0.5);
            await clip.Hold(0.25);
            await clip.Type("1,280,000 * 0.033", text => w.SetTextForQa(text), 24);
            await clip.Hold(0.9);

            await Run(Tr("홈", "Home"), 0.5);
            await clip.Hold(0.5);
            await Finish(clip, check, 0.3);

            static string Entry(string command) => SidebarCommands.Offered().Find(e => e.Id == command).Title;
            Task Open(string command, double seconds) => Run(Entry(command), seconds);
            // a row of the sidebar is run by the mouse's own release over it, which there is none of here (RailEntries)
            async Task Run(string name, double seconds)
            {
                await clip.Go(Called(w, name), seconds, 0.45);
                await clip.Grab(() => Invoke(Called(w, name)));
            }
        }
        finally
        {
            BoardOwners.CloseAll();
            BoardWindow.OffScreenForQa = offscreen;
        }
    });

    /// The sample board, closed: its id.
    private static string ClipBoard(Host host, string dir)
    {
        string photo = Path.Combine(dir, "photo.png"), chart = Path.Combine(dir, "ref.png");
        SavePng(Drawn(BoardPictograms.ImageFile(), 8), photo);
        SavePng(Dashboard(), chart);
        string id = host.Boards.Create(Said("봄 캠페인", "Spring campaign")).Id;
        var filled = new BoardUiState(host.Boards, id, Said("나", "Me"));
        FillScene(filled, photo, chart);
        return id;
    }

    /// `ask` is sent in the launcher's chat `t`, and `answer` comes in a few words at a time.
    private static async Task Answer(Launcher w, ClipRecorder clip, ChatThread t, string ask, string answer)
    {
        t.Messages.Add(new ChatMessage { Role = "user", Text = ask });
        var reply = new ChatMessage { Role = "assistant", Text = "", Streaming = true, Status = Tr("생각하는 중…", "Thinking…") };
        t.Messages.Add(reply);
        w.ShowChat(t);
        await clip.Hold(0.4);
        reply.Status = null;
        await Grow(clip, answer, text =>
        {
            (reply.Text, reply.Streaming) = (text, text.Length < answer.Length);
            w.ShowChat(t);
        });
    }
}
