using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set railtools`: 메모, 계산기, 단축키 and 미니 플레이어 opened from the sidebar in the launcher itself, in three looks;
    /// then searched, written in and with nothing kept, in a narrow launcher, and in the least one, which has no sidebar.
    private static async Task RailToolScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the sidebar scenes.");
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands, s.PlayerMode, s.ItemKeys);
        var tools = new[] { (Id: "cmd:notes", Mode: Mode.Notes, Name: "1-notes"), (Id: "calc", Mode: Mode.Calc, Name: "2-calc"), (Id: "keys", Mode: Mode.Keys, Name: "3-keys"), (Id: "cmd:player", Mode: Mode.Player, Name: "4-player") };
        void Press(string id)
        {
            string name = SidebarCommands.Offered().Find(e => e.Id == id).Title;
            var entry = Seen<InvokeBorder>(w.FrameForQa).Single(b => b.IsVisible && AutomationProperties.GetName(b) == name);
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(entry).GetPattern(PatternInterface.Invoke)!).Invoke();
        }
        async Task Look(string style, string theme, double wide, double high)
        {
            s.UiStyle = style;
            UiStyle.RaiseChanged();
            Theme.Apply(theme);
            (w.Width, w.Height) = (wide, high);
            w.Go(Mode.Root);
            await Task.Delay(300);
        }
        async Task AllTools(string name, bool rail, bool filled = true)
        {
            foreach (var tool in tools)
            {
                if (rail) Press(tool.Id);
                else w.Go(tool.Mode);
                await Task.Delay(500);
                if (w.Mode != tool.Mode) throw new InvalidOperationException(tool.Id + " did not open in the launcher.");
                if (filled && tool.Mode == Mode.Calc) w.SetTextForQa("1,280,000 * 0.033");
                await Task.Delay(250);
                // the player reads what plays now again and again: the song is put in it for the picture alone
                if (filled && w.HostedForQa is PlayerTool player) player.SongForQa(Cover(0), TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212));
                w.Capture(Path.Combine(dir, name + tool.Name + ".png"));
            }
        }
        async Task Typed(string id, string text, string name)
        {
            Press(id);
            await Task.Delay(300);
            w.SetTextForQa(text);
            await Task.Delay(700);
            await Snap(w, dir, name);
        }
        try
        {
            (s.HomeSidebarHidden, s.PlayerMode, s.ItemKeys) = (false, PlayerWays.Direct, []);
            s.SidebarCommands = ["cmd:ai", "cmd:board", "cmd:timer", "cmd:calendar", .. tools.Select(t => t.Id), "cmd:clipboard", "cmd:files", "cmd:color", "cmd:system"];
            await FillTools(dir);
            foreach (var (style, theme, wide, high) in new[] { (UiStyle.DefaultKey, "dark", 1291, 1010), (UiStyle.LiquidKey, "dark", 1291, 900), (UiStyle.DefaultKey, "light", 1184, 700) })
            {
                await Look(style, theme, wide, high);
                await AllTools($"{style}-{theme}-", rail: true);
            }

            await Look(UiStyle.DefaultKey, "dark", 1291, 1010);
            await Typed("cmd:notes", "정", "more-1-notes-found");
            w.SetTextForQa("");
            w.NewNote();
            await Task.Delay(700);
            await Snap(w, dir, "more-2-note-new");
            await Typed("keys", "화면", "more-3-keys-found");
            await Typed("calc", "", "more-4-calc-empty");

            foreach (var (name, wide, high, rail) in new[] { ("middle-", 960, 640, true), ("least-", LauncherSize.MinWidth, LauncherSize.MinHeight, false) })
            {
                s.HomeSidebarHidden = !rail;
                await Look(UiStyle.DefaultKey, "dark", wide, high);
                await AllTools(name, rail);
            }
            s.HomeSidebarHidden = false;

            await Look(UiStyle.DefaultKey, "dark", 1291, 1010);
            foreach (var note in Notes.Ordered.ToList()) Notes.Delete(note);
            s.ItemKeys.Clear();
            CalcHistory.Clear();
            MusicPlayer.Queue.Clear();
            await AllTools("none-", rail: true, filled: false);
        }
        finally
        {
            w.Go(Mode.Root);
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden, s.SidebarCommands, s.PlayerMode, s.ItemKeys) = saved;
            UiStyle.RaiseChanged();
        }
    }

    /// Five notes, seven shortcuts, three kept sums and a queue of seven songs.
    private static async Task FillTools(string dir)
    {
        foreach (var note in Notes.Ordered.ToList()) Notes.Delete(note);
        foreach (string text in new[]
        {
            "장보기\n- 우유\n- 계란\n- 식빵",
            "읽을 책\n이번 달에 두 권, 도서관 예약 먼저",
            "여행 아이디어\n제주 3박, 렌터카, 첫날은 동쪽으로",
            "영상 편집 순서\n컷 편집, 색 보정, 자막, 소리 크기 맞추기",
            "금요일 회의\n견적서 다시 보내기, 일정 확정\n\n## 정할 것\n- [x] 시안 두 개 고르기\n- [ ] 촬영 날짜\n- [ ] 음악 사용 범위\n\n## 메모\n첫 화면은 밝은 쪽으로. 글자는 지금보다 한 단계 크게.",
        })
        {
            Notes.New(text);
            await Task.Delay(30); // each its own time
        }
        Notes.SetPinned(Notes.Ordered.First(), true);
        foreach (var (id, combo) in new[] { ("cmd:capture", "ctrl+alt+c"), ("cmd:color", "ctrl+alt+p"), ("cmd:notes", "ctrl+alt+m"), ("cmd:layout", "ctrl+alt+w"), ("cmd:clipboard", "ctrl+alt+v"), ("cmd:record", "ctrl+alt+r"), ("cmd:lab", "ctrl+alt+d") })
            ItemKeys.Set(new Favorites.Entry { Id = id, Kind = "cmd", Title = SidebarCommands.Offered().Find(e => e.Id == id).Title }, combo);
        CalcHistory.Keep(new CalcAnswer { Expr = "5km to mi", Value = "3.10686 mi", Copy = "3.10686" });
        CalcHistory.Keep(new CalcAnswer { Expr = "1,250,000 / 12", Value = "104,166.67", Copy = "104166.67" });
        CalcHistory.Keep(new CalcAnswer { Expr = "48,000 * 1.1", Value = "52,800", Copy = "52800" });
        foreach (var (name, artist) in new[] { ("새벽 산책", "데모 테이프"), ("Paper lanterns", "Studio"), ("First light", "Studio"), ("늦은 버스", "데모 테이프"), ("Low tide", "Studio"), ("창가", "데모 테이프"), ("Last stop", "Studio") })
            MusicPlayer.Queue.Add(new Track(Path.Combine(dir, name + ".wav"), name, artist));
        MusicPlayer.Queue.Index = 0;
    }
}
