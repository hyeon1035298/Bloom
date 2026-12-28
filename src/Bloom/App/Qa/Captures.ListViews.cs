using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set toolviews-files`, `-clips`, `-clipskip`, `-emoji`, `-layout`: the file search, the clipboard with its snippets,
/// an app kept out of it, the emoji and the window layout, in each style and theme, with made-up files and clips (written
/// under the capture and the data folder) and the sample monitors: nothing of this PC is read, pasted or moved. Run them
/// with --demo; each is a set of its own, so that all can run at once on data folders of their own.
internal static partial class Captures
{
    /// The launcher's smallest size, for the views that lay out by the room they have.
    private const double SmallWidth = 760, SmallHeight = 476;

    /// `view` drawn in every style and theme, its pictures' names starting with both; what it notes goes to a text file.
    private static async Task InEachLook(string dir, string name, Func<string, StringBuilder, Task> view)
    {
        if (!Demo.On) throw new InvalidOperationException("the tool views show this PC's files and windows without --demo");
        var s = Settings.Current;
        string was = s.UiStyle;
        var log = new StringBuilder();
        try
        {
            foreach (string style in DrawnStyles)
            {
                s.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    await view($"{style}-{theme}", log);
                }
            }
        }
        finally
        {
            s.UiStyle = was;
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
        if (log.Length > 0) await File.WriteAllTextAsync(Path.Combine(dir, name + ".txt"), log.ToString());
    }

    private static async Task FileViewScreens(Host host, Launcher w, string dir)
    {
        string typed = Tr("견적", "quote");
        var files = SampleFiles(Path.Combine(dir, "files"));
        await InEachLook(dir, "files", async (p, _) =>
        {
            async Task Show(string name, string text, List<EvItem> found, int down)
            {
                w.Go(Mode.Files, text);
                await Task.Delay(500); // its own search answers first: none runs in a demo
                w.QaRender(host.Engine.FileSections(text, found.ConvertAll(f => host.Engine.FromFile(f, true, text))));
                w.MoveForQa(down);
                await Task.Delay(500);
                await Snap(w, dir, $"{p}-{name}");
            }
            w.SetFileKind("all");
            await Show("f1-files", typed, files, 0);
            await Show("f2-picture", typed, files, 2);
            await Show("f3-text", typed, files, 3);
            await Menu(w, dir, $"{p}-f3-text-menu");
            await Show("f3-folder", typed, files, 4);
            await Menu(w, dir, $"{p}-f3-folder-menu");
            await Show("f4-none", Tr("없는 이름", "nothing"), [], 0);
            // the picture once more as a cloud drive has it before it is fetched
            string picture = Path.Combine(files[2].Dir, files[2].Name);
            File.SetAttributes(picture, FileAttributes.Offline);
            await Show("f6-not-here", typed, files, 2);
            File.SetAttributes(picture, FileAttributes.Normal);
            w.SetFileKind("audio");
            await Show("f5-other-kind", "", [], 0);
        });
        await RecentCaptureScreens(host, w, dir);
    }

    /// 더보기 open on the selected row.
    private static async Task Menu(Launcher w, string dir, string name)
    {
        w.OpenActions();
        await Task.Delay(300);
        await Snap(w, dir, name);
        w.CloseActionsForQa();
    }

    private static Task ClipViewScreens(Host host, Launcher w, string dir)
    {
        SampleClips(host);
        return InEachLook(dir, "clips", async (p, _) =>
        {
            await Shot(w, dir, $"{p}-c1-text", Mode.Clipboard, "", 700);
            for (int i = 2; i <= 5; i++)
            {
                w.MoveForQa(1);
                await Task.Delay(400);
                await Snap(w, dir, $"{p}-c{i}-{w.Selected?.Id.Split('-')[^1]}");
                if (w.Selected?.Data is ClipEntry { Kind: "image" }) await Menu(w, dir, $"{p}-c{i}-picture-menu");
            }
            w.SetClipTab(Launcher.ClipSnippetsTab);
            await Task.Delay(400);
            await Snap(w, dir, $"{p}-c6-snippets");
            w.Go(Mode.Root, "");
        });
    }

    /// An app kept out of the history: its line in 더보기, the question, and the lines in the settings that take it back.
    private static Task ClipSkipScreens(Host host, Launcher w, string dir)
    {
        SampleClips(host);
        return InEachLook(dir, "clipskip", async (p, _) =>
        {
            await Shot(w, dir, $"{p}-k1-text", Mode.Clipboard, "", 700);
            await Menu(w, dir, $"{p}-k2-menu");
            w.ActionsFor(w.Selected!).Find(a => a.Glyph == G.Hide)!.Run();
            await Task.Delay(300);
            await Snap(w, dir, $"{p}-k3-question");
            w.CloseActionsForQa();
            Settings.Current.ClipSkipApps = ["Slack", "Google Chrome"];
            var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
            sw.Show();
            sw.Page("tools");
            await Task.Delay(300);
            await SaveSettings(sw, Path.Combine(dir, $"{p}-k4-settings.png"));
            sw.Close();
            Settings.Current.ClipSkipApps = [];
        });
    }

    private static Task EmojiViewScreens(Host host, Launcher w, string dir) => InEachLook(dir, "emoji", async (p, log) =>
    {
        w.Go(Mode.Root, "");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        w.Go(Mode.Emoji, "");
        w.UpdateLayout();
        log.AppendLine($"{p}: grid built and laid out in {clock.ElapsedMilliseconds} ms");
        await Task.Delay(900);
        await Snap(w, dir, $"{p}-e1-emoji");
        foreach (var key in new[] { Key.Down, Key.Down, Key.Down, Key.Right, Key.Right }) w.GridKeyForQa(key);
        w.ShowNumbersForQa(true);
        await Task.Delay(500);
        await Snap(w, dir, $"{p}-e2-moved");
        w.ShowNumbersForQa(false);
        w.GridKeyForQa(Key.Up);
        for (int i = 0; i < 6; i++) w.GridKeyForQa(Key.PageDown);
        await Task.Delay(700);
        await Snap(w, dir, $"{p}-e3-far-down");
        await Shot(w, dir, $"{p}-e4-found", Mode.Emoji, Tr("하트", "heart"), 700);
        await Small(w, async () => await Shot(w, dir, $"{p}-e5-small", Mode.Emoji, "", 700));
    });

    private static Task LayoutViewScreens(Host host, Launcher w, string dir) => InEachLook(dir, "layout", async (p, log) =>
    {
        await Shot(w, dir, $"{p}-l1-layout", Mode.Layout, "");
        void Press(params Key[] keys)
        {
            foreach (var key in keys)
            {
                w.GridKeyForQa(key);
                log.AppendLine($"{p}: {key} → {w.Selected?.Title}");
            }
        }
        Press(Key.Right, Key.Right, Key.Right, Key.Right, Key.Down);
        await Snap(w, dir, $"{p}-l2-moved");
        Press(Key.Right, Key.Right, Key.Right);
        log.AppendLine($"{p}: numbers {w.ShowNumbersForQa(true)}");
        await Snap(w, dir, $"{p}-l3-next-screen");
        w.ShowNumbersForQa(false);
        Press(Key.Right);
        await Shot(w, dir, $"{p}-l4-found", Mode.Layout, "1/3");
        await Shot(w, dir, $"{p}-l5-none", Mode.Layout, Tr("없는 자리", "nowhere"));
        await Shot(w, dir, $"{p}-l6-restore", Mode.Layout, Tr("원래", "restore"));
        await Small(w, async () => await Shot(w, dir, $"{p}-l7-small", Mode.Layout, "", 700));
    });

    private static async Task Small(Launcher w, Func<Task> draw)
    {
        var (width, height) = (w.Width, w.Height);
        (w.Width, w.Height) = (SmallWidth, SmallHeight);
        await Task.Delay(200);
        await draw();
        (w.Width, w.Height) = (width, height);
        await Task.Delay(200);
    }

    /// Five files as a search finds them: a sheet and a document with nothing in them, a picture, a letter, their folder.
    private static List<EvItem> SampleFiles(string root)
    {
        string folder = Path.Combine(root, Tr("견적", "Quotes"));
        Directory.CreateDirectory(folder);
        var today = DateTime.Today;
        var found = new List<EvItem>();
        void Add(string name, DateTime changed, Action<string> write)
        {
            string path = Path.Combine(folder, name);
            write(path);
            found.Add(new EvItem { Name = name, Dir = folder, Size = new FileInfo(path).Length, Modified = changed });
        }
        Add(Tr("견적서_12월.xlsx", "Quote_December.xlsx"), today.AddHours(10).AddMinutes(42), f => File.WriteAllBytes(f, new byte[38 * 1024]));
        Add(Tr("견적서_12월_v2.pdf", "Quote_December_v2.pdf"), today.AddHours(10).AddMinutes(51), f => File.WriteAllBytes(f, new byte[112 * 1024]));
        Add(Tr("견적 비교.png", "Quote comparison.png"), today.AddDays(-1).AddHours(16), f => SavePng(Dashboard(), f));
        Add(Tr("견적 요청 메일.txt", "Quote request.txt"), today.AddDays(-4).AddHours(9), f => File.WriteAllText(f, Tr("안녕하세요.\n\n12월 행사에 쓸 로고, 명함, 포장 상자 견적을 부탁드립니다.\n수량은 명함 200장, 상자 50개이며 12월 28일까지 받으면 좋겠습니다.\n\n감사합니다.", "Hello,\n\nCould you send a quote for a logo, business cards and boxes for our December event?\nWe need 200 cards and 50 boxes by December 28.\n\nThank you.")));
        found.Add(new EvItem { Name = Path.GetFileName(folder), Dir = root, IsFolder = true, Modified = today.AddDays(-7).AddHours(11) });
        return found;
    }

    /// One clip of each kind, over the demo's own: a short text, a link, a colour, a picture, a longer text; two snippets.
    private static void SampleClips(Host host)
    {
        long now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        const int minute = 60_000;
        string longer = Tr("회의에서 정한 것\n\n첫 화면은 검색과 즐겨찾기만 남깁니다. 나머지는 설정에서 켠 사람에게만 보여 줍니다.\n글자 크기는 14로 맞추고, 버튼은 한 화면에 하나만 색을 씁니다.\n\n다음 회의는 화요일 오후 2시입니다. 그때까지 시안 두 개를 준비합니다. 지난 의견을 반영한 것 하나, 새로 시도한 것 하나입니다.",
            "What we agreed on\n\nThe first screen keeps the search and the favorites only. The rest is there for those who turn it on.\nText is 14, and one button per screen has a colour.\n\nWe meet again on Tuesday at 2 PM with two drafts: one with the last round's notes in it, one that tries something new.");
        const string picture = "qa-toolviews.png";
        string file = ClipboardHistory.ImagePath(new ClipEntry { Image = picture })!;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        SavePng(Dashboard(), file);
        host.Clipboard.Add(new ClipEntry { Id = "clip:qa-tv-long", Kind = "text", Text = longer, Copied = now - 9 * minute, Source = Tr("메모장", "Notepad") });
        host.Clipboard.Add(new ClipEntry { Id = "clip:qa-tv-picture", Kind = "image", Image = picture, Width = 640, Height = 400, Copied = now - 7 * minute, Source = Tr("캡처 도구", "Snipping Tool") });
        host.Clipboard.Add(new ClipEntry { Id = "clip:qa-tv-colour", Kind = "text", Text = "#3A7BD5", Copied = now - 6 * minute, Source = "Google Chrome" });
        host.Clipboard.Add(new ClipEntry { Id = "clip:qa-tv-link", Kind = "text", Text = "https://example.com/meeting", Copied = now - 5 * minute, Source = "Google Chrome" });
        host.Clipboard.Add(new ClipEntry { Id = "clip:qa-tv-short", Kind = "text", Text = Tr("서울시 중구 세종대로 110\n3층 디자인팀", "110 Main Street\n3rd floor, design team"), Copied = now - minute, Source = Tr("메모장", "Notepad") });
        UserCommands.Upsert(UserCommands.New("snippet", Tr("메일 인사", "Mail greeting"), Tr("안녕하세요, {date} 회의 자료 보내드립니다.\\n감사합니다.", "Hello, here are the notes for {date}.\\nThanks."), "hi"));
        UserCommands.Upsert(UserCommands.New("snippet", Tr("계좌 안내", "Payment details"), Tr("입금 확인 후 바로 발송됩니다.", "It ships as soon as the payment arrives."), null));
    }
}
