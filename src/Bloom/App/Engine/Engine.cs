using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

internal enum Mode
{
    Root,
    Files,
    Threads,
    Chat,
    Clipboard,
    Calendar,
    Quicklinks,
    Processes,
    Ocr, // the text read from the screen
    Lens, // Bloom Lens: an area of the screen, what to do with it
    Captures, // pictures in the capture folder and the remaining Lens copies
    Timers, // timers and reminders
    Color, // the colour picked last: its forms, gradients from it, recent colours
    Group, // what is in a favorites folder
    Form, // a few questions in the search line (new / edit quicklink)
    Windows, // the open windows, to switch to
    Emoji, // emoji and symbols to paste
    Recent, // the files Windows lists as recently opened
    System, // toggles: dark mode, sound, radios, …
    Quick, // AI actions on the selected / copied text
    Commands, // 내 명령: scripts, snippets, chains
    Layout, // 창 배치: where the window in front goes
    Winget, // 앱 설치: winget's catalogue
    Inbox, // 알림 센터: how the AI commands that ran on their own went
    Palette, // 컬러 팔레트: the colours of a picture (Bloom Lens › 7), the one picked with its gradients
    Board, // a board, opened from the rail
    Notes, // 메모 opened from the rail: the list with the chosen note beside it
    Calc, // 계산기 opened from the rail, whose line is the launcher's
    Keys, // 단축키 opened from the rail: the shortcuts given to single items
    Player, // 미니 플레이어 opened from the rail
}

/// Builds the result sections for each view. Fast sources (apps, commands, settings, calculator,
/// tabs, bookmarks, history) answer synchronously; Everything answers a moment later.
internal sealed partial class Engine
{
    private readonly Host host;
    private AppIndex Apps => host.Apps;

    public Engine(Host host, PathLookup? pathLookup = null)
    {
        this.host = host;
        this.pathLookup = pathLookup ?? new PathLookup();
    }

    // ── other views ─────────────────────────────────────────────────────────────────────────────
    /// File search kinds (Launcher.FileTabs, Ctrl+Tab), the first five in the search line and the rest behind them: an
    /// Everything filter put before the words. The work tools have their own (유니티, 블렌더, 어도비), so .unitypackage is
    /// not 압축 and .psd not 이미지.
    public static readonly (string key, string name, char glyph, string filter)[] FileKinds =
    {
        ("all", Tr("전체", "All"), G.Search, ""),
        ("doc", Tr("문서", "Documents"), G.Document, "file: ext:pdf;doc;docx;hwp;hwpx;txt;md;rtf;odt;xls;xlsx;csv;ppt;pptx"),
        ("pic", Tr("이미지", "Images"), '\uEB9F', "file: ext:jpg;jpeg;png;gif;webp;bmp;tif;tiff;heic;avif;svg;ico"),
        ("video", Tr("영상", "Video"), '\uE714', "file: ext:mp4;mkv;mov;avi;webm;wmv;m4v;flv;ts"),
        ("folder", Tr("폴더", "Folder"), G.Folder, "folder:"),
        (MusicKind, Tr("음악", "Music"), '\uE8D6', "file: ext:mp3;wav;flac;m4a;aac;ogg;opus;wma"),
        ("unity", Tr("유니티", "Unity"), '\uE7FC', "file: ext:unitypackage;unity"),
        ("blender", Tr("블렌더", "Blender"), '\uE70F', "file: ext:blend;blend1"),
        ("adobe", Tr("어도비", "Adobe"), '\uE790', "file: ext:psd;psb;ai;aep;aet;prproj;mogrt;indd;xd"),
        ("exe", Tr("실행 파일", "Executables"), G.App, "file: ext:exe;msi;bat;cmd;ps1"),
        ("zip", Tr("압축", "Archives"), '\uF012', "file: ext:zip;7z;rar;tar;gz"),
    };

    public const string MusicKind = "audio";

    /// The kind of that key, 전체 when there is none. 음악 leaves out the files the settings call small (SmallMusic); it is
    /// added here, where every search takes its kind's filter from.
    public static (string key, string name, char glyph, string filter) FileKind(string key)
    {
        var kind = Array.Find(FileKinds, k => k.key == key) is { key: not null } k ? k : FileKinds[0];
        return kind.key == MusicKind ? kind with { filter = kind.filter + SmallMusic.Term(Settings.Current.MusicLeastMb) } : kind;
    }

    public async Task<List<Section>?> Files(string text, string kind, Func<bool> current)
    {
        var fk = FileKind(kind);
        if (!host.Everything.Running)
        {
            if (host.FileIndexProgress is { } starting) return FileSections(text, [], fk.filter.Length > 0, starting);
            var (hint, start) = host.EverythingNotRunning();
            return [new(null)
            {
                Empty = new(G.Info, Tr("Everything 실행 안 됨", "Everything is not running"), hint,
                    Steps: [new() { Title = Tr("실행", "Run"), StayOpen = true, Run = start }]),
            }];
        }
        var list = await FilesOf(text, fk.filter, current);
        if (!current()) return null; // the line changed while Everything looked: no need to build its rows
        return FileSections(text, list.ConvertAll(f => FromFile(f, true, text)), fk.filter.Length > 0, list.Count == 0 ? host.FileIndexProgress : null);
    }

    /// What the file view lists, newest first: with nothing typed what changed this week, else everything with the words in
    /// its name. What the line names exactly comes before the rest, however long ago it was changed.
    private async Task<List<EvItem>> FilesOf(string text, string filter, Func<bool> current)
    {
        const uint newest = EverythingClient.SortDateModifiedDesc;
        if (text.Trim().Length == 0)
            return await host.Everything.OutsideNoise("dm:last7days " + (filter.Length > 0 ? filter : "file:"), MostFiles, newest) ?? [];
        var words = new FileWords(text);
        string kind = filter.Length > 0 ? filter + " " : "";
        var list = await host.Everything.Query(kind + words.Names, MostFiles, newest) ?? [];
        if (list.Count < MostFiles || words.Itself is null || list.Exists(words.Is) || !current()) return words.First(list);
        var itself = await host.Everything.Query(kind + words.Itself, MostNamed, newest) ?? [];
        return [.. itself, .. list.GetRange(0, MostFiles - itself.Count)];
    }

    /// How many files with the very name typed are looked for when none is among the newest.
    private const int MostNamed = 10;

    private const int MostFiles = 200;

    /// The file view's list: what was found with how many there are, and for words typed the other places to look.
    internal List<Section> FileSections(string text, List<ResultItem> found, bool filtered = false, string? indexing = null)
    {
        string typed = text.Trim();
        int n = found.Count;
        string many = n >= MostFiles ? Tr($"결과 {n}개 이상", $"{n}+ results") : n == 1 ? Tr("결과 1개", "1 result") : Tr($"결과 {n}개", $"{n} results");
        var files = new Section(typed.Length == 0 ? Tr("최근 수정한 항목", "Recently Modified") : n > 0 ? many : null);
        files.Items.AddRange(found);
        if (n == 0)
        {
            // Before the first index an empty reply is not a miss. Enter stays local instead of sending the name to the web.
            ActionItem[] steps = filtered ? [new() { Title = Tr("모든 종류에서 찾기", "Search all types"), StayOpen = true, Run = () => host.Window.SetFileKind("all") }]
                : indexing is not null ? [new() { Title = Tr("다시 시도", "Retry"), StayOpen = true, Run = () => host.Window.Refresh(true) }] : [];
            files.Empty = indexing is not null ? new(G.Search, indexing, Working: true, Steps: steps)
                : new(G.Search, typed.Length == 0 ? Tr("검색 결과 없음", "No results found") : Tr($"‘{typed}’ 파일 없음", $"No files match ‘{typed}’"),
                    Tr("이름 일부나 ext:pdf, dm:today로 찾을 수 있습니다.", "Try part of the name, ext:pdf or dm:today."), Steps: steps);
        }
        var sections = new List<Section> { files };
        if (typed.Length == 0) return sections;
        var elsewhere = new Section(Tr("다른 곳에서 찾기", "Search elsewhere")) { Fallback = true };
        if (Features.On("chat"))
        {
            var ask = AiItem(typed, null);
            (ask.Title, ask.Subtitle) = (Tr("AI에게 묻기", "Ask AI"), null);
            // Tab on a file asks about the file: the words have the key when there is none
            if (n > 0) ask.AccessoryKeys = null;
            elsewhere.Items.Add(ask);
        }
        var web = WebItem(typed);
        (web.Title, web.Subtitle) = (Tr("웹 검색", "Search the web"), Browser.Web.EngineName);
        elsewhere.Items.Add(web);
        sections.Add(elsewhere);
        return sections;
    }

    public List<Section> Threads(string text)
    {
        var sections = new List<Section>();
        var q = new Query(text);
        var s = ThreadSection();
        var top = new Section(null);
        top.Items.Add(new ResultItem
        {
            Id = "thread:new",
            Kind = ItemKind.Ai,
            Title = q.IsEmpty ? Tr("새 대화", "New chat") : Tr($"“{text.Trim()}” 새 대화로 묻기", $"Ask “{text.Trim()}” in new chat"),
            Subtitle = T3Session.On ? host.Chats.T3.BloomChatModel() is { } model
                ? "T3 Code, " + host.Chats.T3.ModelLabel(model) : "T3 Code" : AiModels.Who(AiModels.DefaultModel()),
            Icon = IconSpec.Of(G.Sparkle, true),
            PrimaryLabel = Tr("시작", "Start"),
            StayOpen = true,
            Run = () =>
            {
                if (q.IsEmpty) host.OpenChat(null);
                else host.Ask(text.Trim(), host.Chats.New());
            },
        });
        sections.Add(top);
        foreach (var t in host.Chats.Threads)
        {
            if (!q.IsEmpty && Matcher.Score(q, t.TitleMatch) <= 0) continue;
            s.Items.Add(ThreadItem(t, t.Preview));
        }
        if (s.Items.Count > 0) sections.Add(s);
        return sections;
    }

    private Section ThreadSection() => new(Tr("AI 채팅", "AI chat"), Tr($"{host.Chats.Threads.Count}개", $"{host.Chats.Threads.Count}"));

    private ResultItem ThreadItem(ChatThread t, string preview) => new()
    {
        Id = "thread:" + t.Id,
        Kind = ItemKind.Thread,
        Title = t.Title,
        Subtitle = preview,
        Accessory = (AiModels.IsT3(t.Model) ? "T3, " : "") + (host.Chats.GroupOf(t) is { } g ? g.Name + ", " : "") + Ago(DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime),
        Icon = IconSpec.Of(G.Chat),
        PrimaryLabel = Tr("열기", "Open"),
        StayOpen = true,
        Run = () => host.OpenChat(t),
        MoreActions = () => [new() { Title = Tr("대화 삭제", "Delete chat"), Glyph = G.Delete, Danger = true, StayOpen = true, Run = () => host.AskDeleteThread(t) }],
    };

    /// Titles are already on screen. Snapshot live text on the UI and read closed conversations on a worker.
    public async Task<bool> AddMessageMatches(string text, List<Section> shown, Func<bool> current)
    {
        string words = text.Trim();
        if (!ChatSearch.LongEnough(words)) return false;
        var titles = shown.Count > 1 ? shown[1] : null;
        var found = titles?.Items.Select(item => item.Id).ToHashSet();
        var rest = host.Chats.Threads.Where(t => found?.Contains("thread:" + t.Id) != true).ToArray();
        if (rest.Length == 0) return false;
        var sources = rest.Select(t => (t.Archive, Live: t.Archive is null ? t.Messages.Select(m => m.Text).ToArray() : null)).ToArray();
        var lines = new string?[sources.Length];
        // A newer query need not wait for the rest of a large directory.
        const int batch = 64;
        for (int start = 0; start < sources.Length; start += batch)
        {
            int first = start;
            await Task.Run(() =>
            {
                int end = Math.Min(first + batch, sources.Length);
                for (int i = first; i < end; i++)
                    lines[i] = sources[i].Archive is { } file ? file.Find(words) : ChatSearch.Line(sources[i].Live!, words);
            });
            if (!current()) return false;
        }
        var section = titles ?? ThreadSection();
        int before = section.Items.Count;
        for (int i = 0; i < rest.Length; i++)
            if (lines[i] is { } line && host.Chats.Threads.Contains(rest[i]))
                section.Items.Add(ThreadItem(rest[i], line));
        if (section.Items.Count == before) return false;
        if (titles is null) shown.Add(section);
        return true;
    }
}
