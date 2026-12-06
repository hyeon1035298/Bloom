using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set lab`: the AI chat window at full size with made-up conversations, T3 threads and 디자인 실험실 sessions
/// (never sent): a conversation with the rail "이 대화의 질문" at 2560 × 1392 (a 2560 × 1440 screen less its taskbar),
/// the same at 1280 × 672, the lab's 새 실험, a saved session opened again, and its ⋯; each kind's 새 실험 and each kind's
/// result from a real session in the data folder (KindScreens). Then a real window on monitor
/// `--display` (2 by default, never activated) opened maximized by ChatWindow.Place, un-maximized, closed and opened
/// again: what it did is in lab.txt.
internal static partial class Captures
{
    /// The window sizes of the frames: a maximized window on a 2560 × 1440 screen and on a 1280 × 720 one.
    private const double WideWindowWidth = 2560, WideWindowHeight = 1392, SmallWindowWidth = 1280, SmallWindowHeight = 672;

    private static async Task LabScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        var log = new StringBuilder();
        // a dev data folder takes deletions once its settings file is there (Paths.Deletable)
        Settings.Save();
        Settings.Flush();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), min = 60_000;
        string shot = Path.Combine(dir, Tr("모니터링 화면.png", "monitoring.png")), log1 = Path.Combine(dir, "server.log"), csv = Path.Combine(dir, "errors-by-hour.csv");
        SavePng(Dashboard(), shot);
        await File.WriteAllTextAsync(log1, "2026-12-06 03:12:04 ERROR payment timeout\n");
        await File.WriteAllTextAsync(csv, "hour,errors\n02,96\n03,1482\n04,212\n");

        ChatThread T(string id, string ko, string en, string model, long ago) => new() { Id = "qa-" + id, Title = Tr(ko, en), Model = model, Created = now - ago, Updated = now - ago };
        var open = T("log", "로그 분석", "Log analysis", "sonnet", 0);
        open.Messages.Add(new ChatMessage { Role = "user", Text = Tr("어제 서버 로그에서 오류가 몰린 시간대를 찾아줘. 첨부한 그림은 그때 모니터링 화면이야.", "Find when the errors piled up in yesterday's server log. The picture is the monitoring screen from then."), Image = shot, Files = new() { log1 } });
        open.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("오전 3시대에 오류 2,390건 가운데 1,482건, 62%가 몰렸습니다.\n\n- **03:12** 결제 API 시간 초과 시작, 1분에 40건 안팎\n- **03:40** 재시도가 겹치며 1분에 118건으로 가장 많음\n- **04:05** 연결 풀을 다시 띄운 뒤 평소 수준\n\n첨부한 화면의 504도 같은 시간 초과에서 나왔습니다.", "1,482 of the 2,390 errors, 62%, came in the 3 a.m. hour.\n\n- **03:12** payment API timeouts start, about 40 a minute\n- **03:40** retries pile up, peaking at 118 a minute\n- **04:05** back to normal once the connection pool restarted\n\nThe 504 on the attached screen comes from the same timeouts.") });
        open.Messages.Add(new ChatMessage { Role = "user", Text = Tr("시간대별 건수를 뽑는 스크립트도 줘", "Give me a script that counts them by hour too") });
        open.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("ERROR 줄을 시간별로 세는 스크립트입니다.\n\n```python\nfrom collections import Counter\nimport re\n\nhours = Counter()\nwith open(\"server.log\", encoding=\"utf-8\") as f:\n    for line in f:\n        if \" ERROR \" in line:\n            m = re.match(r\"\\d{4}-\\d{2}-\\d{2} (\\d{2}):\", line)\n            if m:\n                hours[m.group(1)] += 1\n\nfor hour, n in sorted(hours.items()):\n    print(f\"{hour}시  {n:>5}\")\n```\n\nserver.log와 같은 폴더에서 실행하면 03시가 가장 크게 나옵니다.", "A script that counts the ERROR lines by hour.\n\n```python\nfrom collections import Counter\nimport re\n\nhours = Counter()\nwith open(\"server.log\", encoding=\"utf-8\") as f:\n    for line in f:\n        if \" ERROR \" in line:\n            m = re.match(r\"\\d{4}-\\d{2}-\\d{2} (\\d{2}):\", line)\n            if m:\n                hours[m.group(1)] += 1\n\nfor hour, n in sorted(hours.items()):\n    print(f\"{hour}h  {n:>5}\")\n```\n\nRun it next to server.log: 03 comes out on top.") });
        open.Messages.Add(new ChatMessage { Role = "user", Text = Tr("결과를 CSV로 저장해줘", "Save the result as a CSV") });
        open.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("시간별 건수를 CSV로 저장했습니다. 열두 줄이고 03시가 1,482건입니다.", "Saved the counts by hour as a CSV. Twelve rows; 03 has 1,482."), Files = new() { csv } });
        var threads = new[]
        {
            T("sales", "3분기 매출 정리", "Q3 sales summary", "sonnet", 4 * min),
            T("notes", "회의록 요약", "Meeting notes summary", "opus", 26 * 60 * min),
            T("deploy", "배포 점검표", "Release checklist", "chatgpt", 4 * 24 * 60 * min),
            T("regex", "정규식 연습", "Regex practice", "haiku", 5 * 24 * 60 * min),
            T("ja", "일본어 문장 교정", "Japanese sentence check", "sonnet", 9 * 24 * 60 * min),
            open,
            T("trip", "여행 짐 목록", "Packing list", "sonnet", 25 * 60 * min),
            T("poster", "포스터 문구 다듬기", "Poster copy polish", "opus", 3 * 24 * 60 * min),
            T("pdf", "PDF 표 옮기기", "Moving PDF tables", "sonnet", 6 * 24 * 60 * min),
            T("xl", "엑셀 XLOOKUP 질문", "An Excel XLOOKUP question", "haiku", 16 * 24 * 60 * min),
        };
        foreach (var t in threads.Where(t => t != open)) t.Messages.Add(new ChatMessage { Role = "user", Text = t.Title });
        host.Chats.Threads.InsertRange(0, threads);
        host.Chats.SetLiveForQa(threads[0], true);
        var made = new List<ChatGroup>();
        ChatGroup Group(string ko, string en, params ChatThread[] inside)
        {
            var g = host.Chats.NewGroup();
            host.Chats.Rename(g, Tr(ko, en));
            foreach (var t in inside) t.Group = g.Id;
            made.Add(g);
            return g;
        }
        Group("업무", "Work", threads[0], threads[1], threads[2]);
        Group("공부", "Study", threads[3], threads[4]);
        var link = MadeUpT3(host);

        // 디자인 실험실: saved sessions of each kind (their screens stand in until each kind's own is built)
        var sessions = new List<LabSession>();
        LabSession Session(LabKind kind, string ko, string en, string provider, string model, double minutesAgo)
        {
            var s = LabStore.New(kind);
            s.Title = Tr(ko, en);
            s.Status = LabStatus.Done;
            s.Ai = new LabAiChoice(provider, model, LabAiChoice.Level);
            s.Created = DateTime.Now.AddMinutes(-minutesAgo);
            LabStore.Save(s);
            sessions.Add(s);
            return s;
        }
        string gpt = AiModels.Normalize("chatgpt");
        var poster = Session(LabKind.ImagePrompt, "추상 포스터", "Abstract poster", "claude", "opus", 0.2);
        Session(LabKind.ImagePrompt, "전시 포스터 레퍼런스", "Exhibition poster reference", "chatgpt", gpt, 26 * 60);
        Session(LabKind.ImagePrompt, "잡지 표지 색면", "Magazine cover colour fields", "claude", "opus", 3 * 24 * 60);
        Session(LabKind.TypeQa, "봄날의 산책 레터링", "Spring walk lettering", "claude", "opus", 60);
        Session(LabKind.TypeQa, "로고 타입 두 버전", "Two logotype versions", "claude", "opus", 3 * 24 * 60);
        Session(LabKind.Taste, "example.com", "example.com", "claude", "opus", 25 * 60);
        Session(LabKind.Frames, "할 일 앱 캡처", "To-do app screenshot", "claude", "opus", 120);
        Session(LabKind.Frames, "대시보드 화면", "Dashboard screen", "claude", "opus", 5 * 24 * 60);

        Theme.Apply("dark");
        var cw = new ChatWindow(host, open) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = WideWindowWidth, Height = WideWindowHeight };
        try
        {
            cw.Show();
            async Task Cap(string name)
            {
                await Task.Delay(450);
                await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{l}-{name}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                await Task.Delay(150);
            }
            await Cap("lab1-chat-2560");
            log.AppendLine($"rail: {string.Join(" | ", cw.RailForQa)}");
            cw.Width = SmallWindowWidth;
            cw.Height = SmallWindowHeight;
            await Cap("lab2-chat-1280");
            cw.Width = WideWindowWidth;
            cw.Height = WideWindowHeight;
            cw.ShowLab();
            await Cap("lab3-new-2560");
            cw.OpenSessionForQa(poster);
            await Cap("lab4-session-2560");
            cw.CaptureLabMenuForQa(poster, Path.Combine(dir, $"{l}-lab5-session-menu.png"));
            cw.Width = SmallWindowWidth;
            cw.Height = SmallWindowHeight;
            cw.NewExperiment(LabKind.Frames);
            await Cap("lab6-new-1280");
            Theme.Apply("light");
            cw.Width = WideWindowWidth;
            cw.Height = WideWindowHeight;
            cw.OpenSessionForQa(poster);
            await Cap("lab7-session-light");
            Theme.Apply("dark");
            await KindScreens(cw, sessions, Cap, log);
        }
        finally
        {
            cw.Close();
        }
        int left = LabStore.All().Count(LabSideList.Untouched);
        log.AppendLine($"empty sessions left after closing: {left}");

        await PlaceCheck(host, open, log);
        await File.WriteAllTextAsync(Path.Combine(dir, "lab.txt"), log.ToString());
        RealT3(host, link);
        host.Chats.SetLiveForQa(threads[0], false);
        foreach (var g in made) host.Chats.DeleteGroup(g);
        foreach (var t in threads) host.Chats.Threads.Remove(t);
        foreach (var s in sessions) LabStore.Delete(s);
    }

    /// Each kind's 새 실험 (the kind cards over its start panel) at 2560, then each kind's result from a real saved
    /// session found in the data folder (one a run left, copied into `--data` under local\lab\<kind>\; the made-up ones
    /// have nothing in them), the one with the most results, at 2560, and ImagePrompt's and Frames' at 1280 too.
    private static async Task KindScreens(ChatWindow cw, List<LabSession> madeUp, Func<string, Task> cap, StringBuilder log)
    {
        cw.Width = WideWindowWidth;
        cw.Height = WideWindowHeight;
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            cw.NewExperiment(kind);
            await cap($"lab8-new-{kind.Key()}-2560");
        }
        var real = LabStore.All()
            .Where(s => madeUp.TrueForAll(m => m.Id != s.Id) && s.Status == LabStatus.Done && s.Results.Count > 0)
            .GroupBy(s => s.Kind)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.Results.Count).First());
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            if (!real.TryGetValue(kind, out var s))
            {
                log.AppendLine($"{kind.Key()}: no saved session in the data folder");
                continue;
            }
            cw.OpenSessionForQa(s);
            await cap($"lab9-result-{kind.Key()}-2560");
            log.AppendLine($"{kind.Key()}: {s.Title} ({s.Results.Count} results) · bar: {string.Join(" | ", cw.LabBarForQa)}");
        }
        cw.Width = SmallWindowWidth;
        cw.Height = SmallWindowHeight;
        foreach (var kind in new[] { LabKind.ImagePrompt, LabKind.Frames })
        {
            if (!real.TryGetValue(kind, out var s)) continue;
            cw.OpenSessionForQa(s);
            await cap($"lab10-result-{kind.Key()}-1280");
        }
        cw.Width = WideWindowWidth;
        cw.Height = WideWindowHeight;
    }

    /// A real window on the QA monitor placed as a user's is (ChatWindow.Place): maximized at first, its normal bounds
    /// and state kept across a close.
    private static async Task PlaceCheck(Host host, ChatThread t, StringBuilder log)
    {
        var s = Settings.Current;
        s.ChatMaximized = true;
        s.ChatBounds = null;
        var mons = Launcher.Monitors();
        var info = new Native.Win32.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.Win32.MONITORINFO>() };
        Native.Win32.GetMonitorInfo(mons[Math.Clamp((host.Opt.Display ?? 2) - 1, 0, mons.Count - 1)], ref info);
        var work = info.rcWork;
        log.AppendLine($"work area: {work.Left},{work.Top},{work.Right},{work.Bottom}");
        ChatWindow Make()
        {
            var cw = new ChatWindow(host, t) { ShowActivated = false };
            NoActivate(cw);
            // where it opens: centred on the QA monitor rather than the primary one
            cw.WindowStartupLocation = WindowStartupLocation.Manual;
            var dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow ?? cw);
            cw.Left = (work.Left + work.Right) / 2.0 / dpi.DpiScaleX - cw.Width / 2;
            cw.Top = (work.Top + work.Bottom) / 2.0 / dpi.DpiScaleY - cw.Height / 2;
            cw.Place();
            // a window shown unactivated can't be shown maximized: it is maximized once it shows
            bool maximized = cw.WindowState == WindowState.Maximized;
            cw.WindowState = WindowState.Normal;
            cw.Show();
            if (maximized) cw.WindowState = WindowState.Maximized;
            log.AppendLine($"placed: {(maximized ? "maximized" : "normal")}");
            return cw;
        }
        bool locked = LockSetForegroundWindow(LSFW_LOCK); // the user's typing stays in the user's window
        try
        {
            await PlaceRuns(Make, s, log);
        }
        finally
        {
            if (locked) LockSetForegroundWindow(LSFW_UNLOCK);
        }
    }

    private static async Task PlaceRuns(Func<ChatWindow> Make, Settings s, StringBuilder log)
    {
        var first = Make();
        await Task.Delay(600);
        log.AppendLine($"first open: {first.WindowState}, {first.ActualWidth:0} x {first.ActualHeight:0}");
        first.WindowState = WindowState.Normal;
        await Task.Delay(300);
        first.Left += 40;
        first.Top += 30;
        await Task.Delay(200);
        log.AppendLine($"un-maximized: {first.WindowState}, {first.Left:0},{first.Top:0} {first.ActualWidth:0} x {first.ActualHeight:0}; kept maximized = {s.ChatMaximized}");
        first.Close();
        log.AppendLine($"kept bounds: {string.Join(",", s.ChatBounds ?? Array.Empty<double>())}");
        var again = Make();
        await Task.Delay(600);
        log.AppendLine($"opened again: {again.WindowState}, {again.Left:0},{again.Top:0} {again.ActualWidth:0} x {again.ActualHeight:0}");
        again.WindowState = WindowState.Maximized;
        await Task.Delay(300);
        again.Close();
        log.AppendLine($"maximized and closed: kept maximized = {s.ChatMaximized}");
    }

    /// A made-up monitoring screen (a header, three numbers' cards, a bar chart with its peak in red).
    private static BitmapSource Dashboard()
    {
        const int W = 640, H = 400;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEC, 0xEE, 0xF2)), null, new Rect(0, 0, W, H));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xDD, 0xE1, 0xE7)), null, new Rect(0, 0, W, 40));
            dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xB4, 0x43, 0x3F)), null, new Point(22, 20), 6, 6);
            for (int i = 0; i < 3; i++) dc.DrawRoundedRectangle(Brushes.White, null, new Rect(20 + i * 205, 56, 190, 70), 8, 8);
            dc.DrawRoundedRectangle(Brushes.White, null, new Rect(20, 140, 600, 240), 8, 8);
            int[] bars = { 6, 5, 7, 96, 14, 6, 5, 4, 6, 5, 7, 6 };
            for (int i = 0; i < bars.Length; i++)
            {
                double h = bars[i] * 1.9;
                var fill = i == 3 ? new SolidColorBrush(Color.FromRgb(0xB4, 0x43, 0x3F)) : new SolidColorBrush(Color.FromRgb(0x9A, 0xA5, 0xB1));
                dc.DrawRectangle(fill, null, new Rect(48 + i * 46, 360 - h, 22, h));
            }
        }
        var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    private static void SavePng(BitmapSource picture, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(picture));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
