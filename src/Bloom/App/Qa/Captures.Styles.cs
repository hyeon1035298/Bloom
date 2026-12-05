using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set styles`: the same screens in each 스타일 (기본, 이슬) and theme: the launcher's home and a search, the
/// actions menu, 설정 > 일반 and 설정 > 런처, the AI chat window, a notice and a question window, a menu beside the
/// controls (ContentSheet) and a toast long enough to wrap. Windows that build
/// their shapes once are made again for each style. The settings' style and theme are put back afterwards.
internal static partial class Captures
{
    private static async Task StyleScreens(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var s = Settings.Current;
        string was = s.UiStyle;
        var t = LogThread("qa-styles");
        t.Created = t.Updated = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        host.Chats.Threads.Insert(0, t);
        var link = MadeUpT3(host); // the chat window's T3 section: made-up threads, never this PC's
        TrafficLights.LitForQa = true; // 이슬's window buttons as in the window in front
        try
        {
            foreach (string style in new[] { UiStyle.DefaultKey, UiStyle.DewKey })
            {
                s.UiStyle = style;
                UiStyle.RaiseChanged();
                var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Height = 900 };
                var cw = new ChatWindow(host, t) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
                var nw = new NoticeWindow { Offscreen = true };
                sw.Show();
                cw.Show();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    string p = $"{l}-{style}-{theme}";
                    await Shot(w, dir, $"{p}-1-home", Mode.Root, "", 700);
                    await Shot(w, dir, $"{p}-2-search", Mode.Root, Tr("메모", "Notes"));
                    w.OpenActions();
                    await Snap(w, dir, $"{p}-3-menu");
                    foreach (var (page, n) in new[] { ("general", 4), ("launcher", 5) })
                    {
                        sw.Page(page);
                        await Task.Delay(350);
                        await SaveSettings(sw, Path.Combine(dir, $"{p}-{n}-settings-{page}.png"));
                    }
                    await Task.Delay(350);
                    await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{p}-6-chat.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    nw.Clear();
                    nw.Add(SampleDone("Codex", Tr("결제 모듈 테스트 추가", "Add payment module tests"), 12));
                    await Task.Delay(400);
                    await nw.Dispatcher.InvokeAsync(() => nw.Capture(Path.Combine(dir, $"{p}-7-notice.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    SaveConfirm(UninstallQuestion(), Path.Combine(dir, $"{p}-8-dialog.png"));
                    ContentSheet(Path.Combine(dir, $"{p}-9-content.png"));
                    w.Go(Mode.Root, "");
                    await Task.Delay(450);
                    // 홈 편집's: long enough to wrap; held for the picture
                    w.HoldToast(Tr("홈 편집 · 블록 제목 줄을 끌어 옮기고 제목을 눌러 접기 · ▲ ▼ ‹ › 이동, − + 개수, ✕ 숨기기 · ‘+ 블록 추가’로 다시 넣기 · 끝내려면 Esc", "Edit Home · Drag block headers to move, click title to collapse · ▲ ▼ ‹ › move, − + count, ✕ hide · Re-add via ‘+ Add Block’ · Esc to finish"));
                    await Snap(w, dir, $"{p}-10-toast");
                    w.HideToast();
                }
                nw.Close();
                cw.Close();
                sw.Close();
            }
        }
        finally
        {
            TrafficLights.LitForQa = false;
            s.UiStyle = was;
            host.Chats.Threads.Remove(t);
            RealT3(host, link);
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
    }
}
