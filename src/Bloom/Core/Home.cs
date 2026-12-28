using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Core;

/// One block of the empty view (the home): which, whether it shows, and how (홈 편집).
internal sealed class HomeWidget
{
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    public string Key { get; set; } = "";
    public string? Id { get; set; } // a second instance of a kind; the first is known by its key
    [System.Text.Json.Serialization.JsonIgnore]
    public string Identity => Id is { } id && id.Length > Key.Length + 1 && id[Key.Length] == '#' && id.StartsWith(Key, StringComparison.Ordinal) ? id : Key;
    public int X { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public bool Own { get; set; }
    public HomeHead? Head { get; set; }
    // Keep an unknown size for the version that wrote it, but never use its number as a row count.
    internal HomeHead? KnownHead => Head is HomeHead.None or HomeHead.Small or HomeHead.Large ? Head : null;
    public string? Group { get; set; }
    public bool Separate { get; set; }
    public string? In { get; set; }
    public bool Shown { get; set; }
    public string[]? HiddenAccounts { get; set; }
    public bool HideReset { get; set; }
    public bool HideOtherLimits { get; set; }
    private HomeSurface? plate;
    public HomeSurface Plate
    {
        get => plate ?? (Key is "heading" or "clock" ? HomeSurface.Clear : HomeSurface.Card);
        set => plate = value;
    }
    public bool On { get; set; } = true;
    public int? Column { get; set; } // its column on a wide home, 0 to Home.MaxColumns - 1; null in a list kept before columns (Home.Order picks)

    /// The column as a list from before three columns kept it (false left, true right), read into Column and still
    /// written beside it, so a Bloom from before reads its blocks in its two columns (the third one's on the right).
    public bool? Right
    {
        get => Column is { } c ? c > 0 : null;
        set
        {
            if (value is { } right) Column ??= right ? 1 : 0;
        }
    }

    public int? Span { get; set; } // how many columns wide (Home.Span); null = one
    public int? Count { get; set; } // a list block's rows (Home.Count); null = its kind's

    /// The height of what stands under its header (Home.Height), in dip at 100 %; null = its own. No other number is held:
    /// a file edited by hand could bring one that cannot be written back.
    public double? Height
    {
        get;
        set => field = value is > 0 and < double.PositiveInfinity ? value : null;
    }

    public bool Collapsed { get; set; } // only its header shows
    public bool? Apart { get; set; } // on a plate of its own, or on that of the block above it (Home.SetApart); null = as its width has it
    public string? Period { get; set; } // a token block's span (Ai\TokenPeriod's name); null = the last 24 hours
    public bool? LargeTimer { get; set; } // a single large countdown in place of the reminders below it
    public string? Heading { get; set; }
    public string? HeadingTail { get; set; } // null: today's date
    public string? PicturePath { get; set; }
    public double? PictureAspect { get; set; } // width over height, so planning the plate needs no file access
    public string? ButtonId { get; set; } // an app, a command or one of the quick timers
    public string? Assistant { get; set; } // null: the assistant Tab would use

    /// The same block, changed on its own from here on (HomeState).
    public HomeWidget Copy() => (HomeWidget)MemberwiseClone();
}

/// The home when the search line is empty. A page keeps the positions and sizes of its blocks on the grid.
/// Column, span and the order within each band still describe the page to versions that read columns.
/// They also give each kind of block its place until the home is first laid out.
internal static class Home
{
    /// The block with the volume and a few of the system view's switches (Engine.HomeSystem.cs).
    public const string SystemKey = "system";

    /// The favorites, and the apps opened most often: two rows of icons (Ui\Controls\FavStrip.cs), drawn as one where they
    /// stand one after another.
    public const string FavoritesKey = "favorites", MostUsedKey = "mostused";

    /// Bloom's own commands (Core\HomeCommands.cs): a list of all there are, until a number of them is set.
    public const string CommandsKey = "commands";

    public static readonly (string key, string name, string about, char glyph, bool on, int count, int column)[] Kinds =
    {
        ("usage", Tr("AI 사용량", "AI Usage"), Tr("Claude Code와 Codex의 5시간, 주간 사용량", "5-hour and weekly usage for Claude Code and Codex"), G.Model, true, 0, 0),
        ("tokens", Tr("토큰 사용량", "Token Usage"), Tr("API 환산액, 토큰, 호출, 캐시 적중률. 처음 켜면 기록 전체를 백그라운드에서 한 번 읽습니다 (압축된 Codex 기록 제외)", "Est. API cost, tokens, calls, cache hit rate. Scans full history once in background on first enable (excludes compacted Codex logs)"), G.Speed, false, 0, 0),
        ("tokenchart", Tr("토큰 그래프", "Token Chart"), Tr("시간과 날짜별 토큰 막대그래프. 처음 켜면 기록 전체를 백그라운드에서 한 번 읽습니다 (압축된 Codex 기록 제외)", "Hourly and daily token bar chart. Scans full history once in background on first enable (excludes compacted Codex logs)"), G.Clock, false, 0, 0),
        ("tokenmodels", Tr("모델별 사용량", "Usage by Model"), Tr("토큰을 많이 쓴 모델과 비율, effort 비율. 처음 켜면 기록 전체를 백그라운드에서 한 번 읽습니다 (압축된 Codex 기록 제외)", "Top models by token share and effort breakdown. Scans full history once in background on first enable (excludes compacted Codex logs)"), G.Sliders, false, 5, 1),
        ("tokensessions", Tr("세션별 사용량", "Usage by Session"), Tr("토큰을 많이 쓴 세션, 제목, 폴더, effort. 처음 켜면 기록 전체를 백그라운드에서 한 번 읽습니다 (압축된 Codex 기록 제외)", "Top sessions by token usage, title, folder, and effort. Scans full history once in background on first enable (excludes compacted Codex logs)"), G.Tag, false, 5, 1),
        ("timers", Tr("타이머와 알림", "Timers and reminders"), Tr("진행 중인 타이머와 알림", "Active timers and reminders"), G.Stopwatch, true, 3, 0),
        ("week", Tr("이번 주", "This week"), Tr("오늘부터 7일 알림", "Reminders for the next 7 days"), G.Calendar, true, 0, 0),
        ("favorites", Tr("즐겨찾기", "Favorites"), Tr("아이콘 줄 (Ctrl+1…9)", "Icon row (Ctrl+1…9)"), G.Star, true, 0, 1),
        (MostUsedKey, Tr("자주 여는 앱", "Most Opened Apps"), Tr("Bloom에서 자주 여는 앱의 아이콘 줄입니다. 순서는 하루에 한 번만 바뀝니다", "Icon row of the apps you open most from Bloom. The order changes at most once a day"), G.Bolt, false, 6, 1),
        ("recent", Tr("최근 사용", "Recent Items"), Tr("최근에 연 앱과 파일", "Recently opened apps and files"), G.History, true, 5, 1),
        ("recentfiles", Tr("최근 파일", "Recent Files"), Tr("Windows가 기억하는 최근에 연 파일", "Recently opened files from Windows history"), G.Document, false, 3, 1),
        ("clipboard", Tr("최근 복사", "Recently copied"), Tr("클립보드 기록의 최근 항목", "Recent items from clipboard history"), G.Paste, false, 3, 1),
        ("threads", Tr("최근 AI 채팅", "Recent AI chats"), Tr("이어 가기 좋은 대화", "Recent AI chats to continue"), G.Chat, false, 3, 1),
        ("aiwork", Tr("AI 작업", "AI tasks"), Tr("승인과 답변이 필요한 작업부터 표시합니다. 작업 알림을 켜야 합니다", "Shows tasks awaiting approval or a reply first. Requires Task Notifications"), G.Bell, false, 3, 1),
        ("t3projects", Tr("T3 프로젝트", "T3 Projects"), Tr("프로젝트를 누르면 최근 대화를 이어갑니다. 새 대화는 Ctrl+Enter로 엽니다", "Select a project to continue its recent chat. Press Ctrl+Enter for a new chat"), G.Folder, false, 3, 1),
        ("notes", Tr("메모", "Notes"), Tr("최근 메모, 누르면 메모 창에서 열기, 새 메모", "Recent notes, click to open in Notes window, or start a new note"), G.Document, false, 3, 1),
        ("player", Tr("플레이어", "Player"), Tr("지금 재생 중인 곡과 이전, 재생, 다음 버튼. Bloom이 재생하지 않으면 다른 앱의 곡을 보여 줍니다", "Now playing track and playback controls. Shows media from other apps when Bloom is idle"), Music.PlayerGlyph.Music, false, 0, 1),
        ("boards", Tr("보드", "Boards"), Tr("최근 보드, 누르면 보드 창에서 열기, 새 보드", "Recent boards, click to open in a board window, or start a new board"), G.Board, false, 3, 1),
        (SystemKey, Tr("시스템", "System"), Tr("볼륨, 소리 출력 장치, 마이크, 다크 모드, 블루투스, 화면 끄기", "Volume and audio output, microphone, dark mode, Bluetooth, display off"), G.Volume, false, 0, 1),
        (CommandsKey, Tr("명령", "Command"), Tr("Bloom의 기능 목록", "List of Bloom features and commands"), G.Settings, true, 0, 1),
        ("clock", Tr("시계와 날짜", "Clock and date"), Tr("날짜와 시간", "Date and time"), G.Clock, false, 0, 1),
        ("heading", Tr("제목", "Heading"), Tr("표시 이름", "Display Name"), G.Letters, false, 0, 1),
        ("picture", Tr("그림", "Picture"), Tr("그림 고르기", "Choose a picture"), '\uEB9F', false, 0, 1),
        ("button", Tr("큰 버튼", "Big button"), Tr("실행", "Run"), G.Bolt, false, 0, 1),
        ("ask", Tr("AI에게 묻기", "Ask AI"), Tr("무엇이든 물어보세요", "Ask anything"), G.Chat, false, 0, 1),
        // 디자인 실험실 (Ui\Lab\LabHomeBlocks.cs): its block and one per experiment, all off until added
        (LabHomeBlocks.Lab, Tr("디자인 실험실", "Design Lab"), Tr("네 가지 도구 시작 버튼과 최근 작업", "Start buttons for the four tools and recent jobs"), G.Palette, false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.ImagePrompt), LabKindText.Name(LabKind.ImagePrompt), LabHomeBlocks.About, LabKindText.Glyph(LabKind.ImagePrompt), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.TypeQa), LabKindText.Name(LabKind.TypeQa), LabHomeBlocks.About, LabKindText.Glyph(LabKind.TypeQa), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.Taste), LabKindText.Name(LabKind.Taste), LabHomeBlocks.About, LabKindText.Glyph(LabKind.Taste), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.Frames), LabKindText.Name(LabKind.Frames), LabHomeBlocks.About, LabKindText.Glyph(LabKind.Frames), false, LabHomeBlocks.RecentCount, 1),
    };

    /// The tab of 홈 편집's drawer each kind is found in (Ui\HomeDrawer), the PC's parts in one of their own beside the block
    /// that has a few of them.
    public static readonly (HomeTab tab, string[] keys)[] Tabs =
    [
        (HomeTab.Ai, ["usage", "tokens", "tokenchart", "tokenmodels", "tokensessions", "threads", "aiwork", "t3projects", "ask"]),
        (HomeTab.Plans, ["timers", "week", "notes", "boards", "clock", "heading"]),
        (HomeTab.Files, ["recent", "recentfiles", "clipboard", "picture"]),
        (HomeTab.System, [.. PcPart.All.Select(p => p.HomeKey), SystemKey]),
        (HomeTab.Tools, [FavoritesKey, MostUsedKey, "player", SystemKey, CommandsKey, "button"]),
        (HomeTab.Lab, [LabHomeBlocks.Lab, .. Enum.GetValues<LabKind>().Select(LabHomeBlocks.Key)]),
    ];

    /// The most columns the home can be split into (홈 편집's 1 · 2 · 3).
    public const int MaxColumns = 3;

    /// The rows a list block can be set to show.
    public const int CountMin = 1, CountMax = 12;

    /// The commands whose feature can sit on the home (Ctrl+K → 홈에 고정).
    public static string? ForCommand(string id) => id switch
    {
        "cmd:calendar" => "week",
        "cmd:clipboard" => "clipboard",
        "cmd:threads" => "threads",
        "cmd:notes" => "notes",
        "cmd:player" => "player",
        "cmd:board" => "boards",
        "cmd:system" => SystemKey,
        _ => null,
    };

    /// A PC part stays in the list only while it is on the home.
    public static bool IsPart(string key) => PcPart.OnHome(key) is not null;

    /// Each copy has its own place. What the block is called and what it offers belong to its kind.
    public static string KindKey(string key) => key.IndexOf('#') is > 0 and var at ? key[..at] : key;

    public static string Name(string key) =>
        PcPart.OnHome(key) is { } pc ? pc.Name : Kind(KindKey(key)).name ?? key;

    /// What a block shows, in a line (설정 > 홈 화면).
    public static string About(string key) =>
        Kind(KindKey(key)).about ?? "";

    /// The trial at the front, then another page, else the home in settings.
    private static HomeState? Reading => instead ?? HomeBook.Current;

    /// The number of columns before conversion, or zero for a home whose columns were never chosen.
    public static int Picked() => (Reading?.Columns ?? Settings.Current.HomeColumnCount) is var n && n is >= 1 and <= MaxColumns ? n : 0;

    /// Where `count` columns part, as kept: two columns' share as it has always been kept, three's on their own.
    public static double[]? Cuts(int count) => Reading is { } other ? other.Cuts(count) : count == 2 ? [Settings.Current.HomeSplit] : Settings.Current.HomeSplit3;

    [ThreadStatic] private static HomeState? instead; // the home read in place of the one kept (As)
    /// A trial home stays separate even when an unrelated setting is saved while it is drawn.
    public static T As<T>(HomeState home, Func<T> make)
    {
        var before = instead;
        instead = home;
        try
        {
            return make();
        }
        finally
        {
            instead = before;
        }
    }

    public static int Room => Reading?.Room ?? Settings.Current.HomeRoom;
    public static int Wide => Reading?.Wide ?? Settings.Current.HomeWide;
    public static bool Trial => instead is not null;

    /// Keep the page's dimensions with the blocks, including on a copy prepared for undo or a drawer preview.
    public static void SetGrid(HomePage page, int? columns)
    {
        if (Reading is { } state)
        {
            (state.Room, state.Wide) = (page.Room, page.Wide);
            if (columns is { } count) state.Columns = count;
            Save();
            return;
        }
        var settings = Settings.Current;
        (settings.HomeRoom, settings.HomeWide) = (page.Room, page.Wide);
        if (columns is { } n) settings.HomeColumnCount = n;
        Save();
    }

    /// The home was changed: kept, unless it is another one read in its place (As).
    internal static void Save()
    {
        if (instead is not null) return;
        HomeBook.Save();
        Settings.Save();
    }

    /// Room alone is not a grid. Older versions can replace every block without knowing the page's height.
    public static bool OnGrid => Room > 0 && (Reading?.Blocks ?? Settings.Current.Home)?.Exists(w => w is { W: > 0 }) == true;

    /// Which tracks a run of neighbours occupies: twelve after conversion, otherwise the saved columns.
    public static int Kept() => OnGrid ? HomeGrid.Tracks : Picked() is > 0 and var n ? n : 2;

    /// Every known block once, in the user's order, the first column's first (new kinds join with their defaults). A
    /// list kept before columns is split where it keeps its order (Split); a null in a hand-edited list goes. Parts
    /// (IsPart) are blocks of their own, as many as were added: each is kept while its key reads.
    public static List<HomeWidget> Order() => Reading is { } other ? other.Blocks : Settings.Current.Home = Ordered(Settings.Current.Home);

    /// What is on the home of a first start, over the icons across its foot: few enough blocks that in the window Bloom comes
    /// with full lists keep their rows and every icon is in sight. A home that is kept has its own (Kinds says what joins it).
    private static readonly (string Key, int Column)[] FirstBlocks = [("usage", 0), (CommandsKey, 0), ("recent", 1)];

    /// The rest stands before the icons, so that one switched on comes over them.
    private static List<HomeWidget> First() =>
    [
        .. FirstBlocks.Select(b => new HomeWidget { Key = b.Key, Column = b.Column }),
        .. Kinds.Where(k => k.key != FavoritesKey && !Array.Exists(FirstBlocks, b => b.Key == k.key)).Select(k => new HomeWidget { Key = k.key, On = false, Column = k.column }),
        new HomeWidget { Key = FavoritesKey, Column = 0, Span = MaxColumns },
    ];

    /// The blocks `kept` in the settings file, as Order has them (none: those of a first start).
    internal static List<HomeWidget> Ordered(List<HomeWidget>? kept)
    {
        if (kept is not { Count: > 0 }) kept = First();
        var known = Kinds.Select(k => k.key).ToHashSet();
        var list = kept.Where(w => w is { Key.Length: > 0 } && (known.Contains(w.Key) || IsPart(w.Key))).GroupBy(w => w.Identity).Select(g => g.First()).ToList();
        if (list.TrueForAll(w => w.Column is null)) Split(list);
        foreach (var k in Kinds)
            if (!list.Exists(w => w.Identity == k.key)) list.Add(new HomeWidget { Key = k.key, On = k.on, Column = k.column });
        foreach (var w in list) w.Column = Math.Clamp(w.Column ?? Kind(w.Key).column, 0, MaxColumns - 1);
        if (!list.Exists(w => w.W > 0)) Stack(list);
        return list;
    }

    private static (string key, string name, string about, char glyph, bool on, int count, int column) Kind(string key) => Kinds.FirstOrDefault(k => k.key == key);

    private static int Col(HomeWidget w) => w.Column ?? 0;

    /// A list from before columns: the left column is its first blocks, as many as put the fewest blocks in a column
    /// other than their kind's (the default order splits as the defaults do), so one column shows it as it was.
    private static void Split(List<HomeWidget> list)
    {
        int best = 0, fewest = int.MaxValue;
        for (int k = 0; k <= list.Count; k++)
        {
            int off = 0;
            for (int i = 0; i < list.Count; i++)
                if (Kind(list[i].Key).column > 0 != (i >= k)) off++;
            if (off < fewest) (fewest, best) = (off, k);
        }
        for (int i = 0; i < list.Count; i++) list[i].Column = i >= best ? 1 : 0;
    }

    /// Within each band the first column's blocks first, then the next's, each column in its order. A block over several
    /// columns stays between its bands.
    internal static void Stack(List<HomeWidget> list)
    {
        int from = 0;
        for (int i = 0; i <= list.Count; i++)
        {
            if (i < list.Count && Span(list[i]) == 1) continue;
            foreach (var w in list.GetRange(from, i - from).OrderBy(Col)) list[from++] = w;
            from = i + 1;
        }
    }

    /// The first column a block stands in when the home shows `columns` of them: its own, or the last one shown that
    /// leaves it its width.
    public static int Shown(HomeWidget w, int columns) => Cover(w, columns).First;

    private static HomeCover Cover(HomeWidget w, int columns) => HomeCover.Of(Col(w), Span(w), columns);

    /// The columns blocks are kept in that one of column `column`, `span` wide, stands in while `columns` of them are laid
    /// out, a bit each. One column is its own alone. A wider block that lies over the last one laid out lies over those
    /// folded into it too, whose blocks stand there.
    public static int KeptBits(int column, int span, int columns)
    {
        if (columns == HomeGrid.Tracks) return ((1 << span) - 1) << column;
        if (span <= 1) return 1 << column;
        var over = HomeCover.Of(column, span, columns);
        return (1 << (over.End >= columns ? MaxColumns : over.End)) - (1 << over.First);
    }

    private static int KeptBits(HomeWidget w, int columns) => KeptBits(Col(w), Span(w), columns);

    public static bool Separate(string key) => (Reading?.Blocks ?? Settings.Current.Home)?.Exists(w => w.Identity == key && (w.Separate || w.In is not null)) == true;

    public static bool CanRepeat(string kind) => kind is "clock" or "heading" or "picture" or "button" or "recent" or "recentfiles"
        or "clipboard" or "notes" or "t3projects" or "threads" or "boards";

    public static HomeWidget CopyOf(HomeWidget original)
    {
        var copy = original.Copy();
        (copy.Group, copy.In, copy.Shown) = (null, null, false);
        var all = Order();
        int suffix = 2;
        do copy.Id = $"{copy.Key}#{suffix++}";
        while (all.Exists(w => w.Identity == copy.Identity));
        all.Add(copy);
        return copy;
    }

    public static HomeWidget? Of(string key) => Order().Find(w => w.Identity == key);

    public static bool IsOn(string key) => Of(key)?.On ?? false;

    /// A live update concerns any copy on the open page, not just the original or a page being previewed.
    public static bool HasOnPage(string kind, bool expandedOnly = false) =>
        (HomeBook.Current?.Blocks ?? Settings.Current.Home)?.Exists(w => w is { On: true } && w.Key == kind && (!expandedOnly || !w.Collapsed)) == true;

    /// A block on or off; a part off leaves the home (it is added again from 홈 편집's drawer).
    public static void Set(string key, bool on)
    {
        if (Of(key) is not { } w)
        {
            if (on && IsPart(key)) Add(key, 0, 1); // switched back on in 설정 before its list was drawn anew
            return;
        }
        if (!on && w.In is not null) HomeLayers.Out(key);
        if (!on && (IsPart(key) || w.Identity != w.Key)) Order().Remove(w);
        else w.On = on;
        Save();
    }

    /// A block's switch in 설정: off, a copy or a part too keeps what was set on it, and on again it is the same one.
    /// Only 홈 편집 takes one away for good (Set).
    public static void Switch(string key, bool on)
    {
        if (on || Of(key) is not { } w)
        {
            Set(key, on);
            return;
        }
        if (w.In is not null) HomeLayers.Out(key);
        w.On = false;
        Save();
    }

    /// Whether block `key` is a list: its height is that of its rows, and how many they are can be set.
    public static bool IsList(string key) => key == CommandsKey || UsualCount(key) > 0;

    /// The count of a list as kept for an earlier Bloom.
    public static int Count(HomeWidget w)
    {
        if (w.Key == CommandsKey) return w.Count is { } set ? Math.Clamp(set, CountMin, CountMost(w.Key)) : 0;
        return UsualCount(w.Key) is > 0 and var kind ? Math.Clamp(w.Count ?? kind, CountMin, CountMax) : 0;
    }

    /// The most rows list `key` can be set to: of the commands, as many as are picked.
    private static int CountMost(string key) => key == CommandsKey ? Math.Max(CountMin, HomeCommands.Shown().Count) : CountMax;

    /// The rows a list block shows on a home with no room to spare, where none are set for it; 0 for a block of no rows.
    public static int UsualCount(string key) => Kind(KindKey(key)).count;

    /// List `key` with `count` rows; null: with none set, as its kind is.
    public static void SetCount(string key, int? count)
    {
        if (!IsList(key) || Of(key) is not { } w) return;
        w.Count = count is { } rows ? Math.Clamp(rows, CountMin, CountMost(key)) : null;
        Save();
    }

    /// How many columns wide a block is, 1 to MaxColumns. MaxColumns is the whole width, however many columns there are.
    public static int Span(HomeWidget w) => Math.Clamp(w.Span ?? 1, 1, MaxColumns);

    /// A block made wider or narrower. One that was one column wide takes the place it has in its own column in the others
    /// too: as many of their blocks stand above it as of its own column's. `column`: the one it starts in then, where that
    /// is not its own (one over the whole width does not show its own).
    public static void SetSpan(string key, int span, int? column = null)
    {
        if (Of(key) is not { } w) return;
        span = Math.Clamp(span, 1, MaxColumns);
        var list = Order();
        if (span > 1 && Span(w) == 1) Level(list, w);
        w.Span = span > 1 ? span : null;
        if (column is { } to) w.Column = Math.Clamp(to, 0, MaxColumns - 1);
        Stack(list);
        Save();
    }

    /// The band of block `w`, still one column wide, put in the order it has once `w` cuts it in two.
    private static void Level(List<HomeWidget> list, HomeWidget w)
    {
        int at = list.IndexOf(w), from = list.FindLastIndex(at, x => Span(x) > 1) + 1, end = list.FindIndex(at, x => Span(x) > 1);
        if (end < 0) end = list.Count;
        int kept = Kept(), own = Shown(w, kept), rank = list.GetRange(from, at - from).Count(x => x.On && Shown(x, kept) == own);
        var passed = new int[kept];
        List<HomeWidget> above = [], below = [];
        for (int i = from; i < end; i++)
        {
            var x = list[i];
            if (x == w) continue;
            int column = Shown(x, kept);
            bool higher = column == own ? i < at : passed[column] < rank;
            (higher ? above : below).Add(x);
            if (x.On) passed[column]++;
        }
        above.Add(w);
        above.AddRange(below);
        foreach (var x in above) list[from++] = x;
    }

    /// The height set for what stands under a block's header, its card alone, so that it means the same in every style;
    /// null: as high as it is by itself. A list block has none: its height is its rows (Count).
    public static double? Height(HomeWidget w) => IsList(w.Key) ? null : w.Height;

    public static void SetHeight(string key, double? height)
    {
        if (IsList(key) || Of(key) is not { } w) return;
        w.Height = height;
        Save();
    }

    /// Whether a block has a height, a count of rows or (`width`) a width of its own. One without a height or a count takes
    /// what room the home has over.
    public static bool Sized(HomeWidget w, bool width = true) =>
        width && Span(w) > 1 || Height(w) is not null || w.Count is not null && IsList(w.Key);

    /// Whether a block that stands right under one as wide as it in the same columns shares its plate or has one of its own
    /// (Ui\Controls\HomeColumns.cs). Until it is set (null), blocks beside others share, and those as wide as the whole home
    /// do not.
    public static void SetApart(string key, bool? apart)
    {
        if (Of(key) is not { } w) return;
        w.Apart = apart;
        Save();
    }

    /// A block as high and (`width`) as wide as its kind is.
    public static void ResetSize(string key, bool width = true)
    {
        if (Of(key) is not { } w) return;
        (w.Height, w.Count) = (null, null);
        if (width) SetSpan(key, 1);
        else Save();
    }

    public static void SetCollapsed(string key, bool collapsed)
    {
        if (Of(key) is not { } w) return;
        w.Collapsed = collapsed;
        Save();
    }

    /// A token block's span (Ai\TokenPeriod's name), kept as its chips set it.
    public static void SetPeriod(string key, string period)
    {
        if (Of(key) is not { } w) return;
        w.Period = period;
        Save();
    }

    /// The blocks' order, columns, switches, widths, heights and whether they stand apart in a word: the home's look hangs
    /// on it (Ui\Launcher\Launcher.Kept.cs). `on`: of those that are on alone.
    public static string Arrangement(bool on = false) => string.Join(",", Order().Where(w => w.On || !on).Select(w =>
        w.Identity + (w.W > 0 ? $"{w.X}+{w.W}x{w.H}{(w.Own ? "!" : "")}" : "") + (w.On ? "" : "-") + Col(w) + (Span(w) is > 1 and var span ? "x" + span : "") + (Height(w) is { } height ? FormattableString.Invariant($"h{height}") : "") + (w.Apart is { } apart ? apart ? "/" : "+" : "")));

    /// A block put down between two others (dragged, or moved a place): before `below`, else after `above` (null and
    /// null: an empty column's end), in column `column` of the `columns` laid out. That column holds the kept columns
    /// from its own to, for the last one laid out, the last there is (those folded into it); the block takes the one
    /// of them its neighbours allow that is nearest its own, so in one column a block between two of a column joins it
    /// and one between two columns keeps its own.
    /// A block over several columns has other neighbours in each: it goes under those of the blocks `over` that stand in
    /// the columns it comes to lie over, `column` the first of them (`over` null: under all the list has up to the two
    /// neighbours). `shown`: the blocks on the home (null: every block), which are the ones `over` tells of.
    public static void Drop(string key, string? above, string? below, int column, int columns, IReadOnlyCollection<string>? over = null, IReadOnlyCollection<string>? shown = null)
    {
        var list = Order();
        if (list.Find(w => w.Key == key) is not { } w) return;
        var a = list.Find(x => x.Key == above && x != w);
        var b = list.Find(x => x.Key == below && x != w);
        columns = Math.Clamp(columns, 1, MaxColumns);
        if (Span(w) > 1)
        {
            over ??= [.. list.Take(b is not null ? list.IndexOf(b) : a is not null ? list.IndexOf(a) + 1 : 0).Select(x => x.Key)];
            PutUnder(list, w, over, column, columns, shown);
        }
        else PutBetween(list, w, a, b, column, columns);
        Stack(list);
        Save();
    }

    /// Drop for a block of one column. A neighbour says its column only within the band it goes into.
    private static void PutBetween(List<HomeWidget> list, HomeWidget w, HomeWidget? a, HomeWidget? b, int column, int columns)
    {
        list.Remove(w);
        int at = b is not null ? list.IndexOf(b) : a is not null ? list.IndexOf(a) + 1 : -1;
        int least = Math.Clamp(column, 0, columns - 1), most = least < columns - 1 ? least : MaxColumns - 1, lo = least, hi = most;
        if (a is not null)
        {
            int up = list.IndexOf(a);
            if (!list.GetRange(Math.Min(up, at), Math.Abs(at - up)).Exists(x => Span(x) > 1)) lo = Math.Clamp(Col(a), least, most);
        }
        if (b is not null && Span(b) == 1) hi = Math.Clamp(Col(b), least, most);
        int to = Math.Clamp(Col(w), lo, Math.Max(lo, hi));
        if (at < 0) at = list.FindIndex(x => Span(x) > 1 || Col(x) > to) is >= 0 and var next ? next : list.Count;
        w.Column = to;
        list.Insert(at, w);
    }

    /// Drop for a block over several columns: the blocks in the columns it lies over go before it or after it as `over`
    /// says, and with each go those it keeps the order with, which stand above it or below it in a column of theirs. The
    /// others stand beside it and stay on the side of it they have in the list, but for those it moves down past, which
    /// come before it: in fewer columns the first column's still come first. One not on the home follows those that are and
    /// never takes one of them along.
    private static void PutUnder(List<HomeWidget> list, HomeWidget w, IReadOnlyCollection<string> over, int column, int columns, IReadOnlyCollection<string>? shown)
    {
        if (Shown(w, columns) != HomeCover.Of(column, Span(w), columns).First) w.Column = column;
        bool Seen(HomeWidget x) => shown is null || shown.Contains(x.Key);
        int mine = KeptBits(w, columns), beside = list.IndexOf(w), higher = 0, unseen = 0, lower = 0;
        list.RemoveAt(beside);
        var before = new bool[list.Count];
        for (int i = list.Count - 1; i >= 0; i--)
        {
            int bits = KeptBits(list[i], columns);
            bool seen = Seen(list[i]);
            before[i] = (bits & (seen ? higher : higher | unseen)) != 0 || (bits & mine) != 0 && over.Contains(list[i].Key);
            if (!before[i]) continue;
            if (seen) higher |= bits;
            else unseen |= bits;
            beside = Math.Max(beside, i);
        }
        List<HomeWidget> above = [], below = [];
        for (int i = 0; i < list.Count; i++)
        {
            int bits = KeptBits(list[i], columns);
            bool told = (bits & mine) != 0 && Seen(list[i]);
            if (before[i] || i < beside && !told && (bits & lower) == 0)
            {
                above.Add(list[i]);
                continue;
            }
            below.Add(list[i]);
            lower |= bits;
        }
        list.Clear();
        list.AddRange([.. above, w, .. below]);
    }

    /// The blocks 홈 편집's drawer offers, by their keys: those switched off, in their order, then the PC's parts that are not
    /// on the home. Features switched off in 설정 > 기능 are left out.
    /// A finished home can leave copies off; a tile only adds the original.
    public static List<string> Offered() =>
        [.. Order().Where(w => !w.On && w.Identity == w.Key && !IsPart(w.Key)).Select(w => w.Key).Concat(PcPart.All.Select(p => p.HomeKey).Where(key => !IsOn(key))).Where(Features.Shows)];

    /// A block on again at the end of column `column` of the `columns` laid out (one: after the home's last block).
    public static void Add(string key, int column, int columns)
    {
        var rest = Order().Where(w => w.Key != key).ToList();
        AddAt(key, rest.FindLast(w => columns <= 1 || Cover(w, columns).Has(column))?.Key, null, column, columns, [.. rest.Select(w => w.Key)]);
    }

    /// A block on again where its tile from 홈 편집's drawer was dropped: between two others, or under the blocks `over`,
    /// as Drop puts it. A part not on the home yet joins it.
    public static void AddAt(string key, string? above, string? below, int column, int columns, IReadOnlyCollection<string>? over = null, IReadOnlyCollection<string>? shown = null)
    {
        if (Of(key) is null && IsPart(key)) Order().Add(new HomeWidget { Key = key, On = true, Column = Math.Clamp(column, 0, MaxColumns - 1) });
        if (Of(key) is not { } w) return;
        w.On = true;
        Drop(key, above, below, column, columns, over, shown);
    }

    /// The blocks a move goes past, in order: those on the home (`shown`; null: every block, 설정's list), all of them
    /// in one column, those that stand in a column of the block's when there are more (`columns`, as laid out).
    private static List<HomeWidget> Line(HomeWidget w, int columns, IReadOnlyCollection<string>? shown) =>
        Order().Where(x => (shown is null || shown.Contains(x.Key) || x == w) && Cover(x, columns).Meets(Cover(w, columns))).ToList();

    /// Whether a block can move a place up (-1) or down (+1) on the home as laid out in `columns`.
    public static bool CanStep(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (Of(key) is not { } w) return false;
        var line = Line(w, columns, shown);
        int j = line.IndexOf(w) + d;
        return j >= 0 && j < line.Count;
    }

    /// One place up (-1) or down (+1) past the blocks as laid out (Line): in one column a block past its column's end
    /// joins the next column there. A block over several columns goes past the nearest one in each of them.
    public static void Step(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (!CanStep(key, d, columns, shown)) return;
        var w = Of(key)!;
        var line = Line(w, columns, shown);
        if (Span(w) > 1)
        {
            int at = line.IndexOf(w);
            var above = line.GetRange(0, at);
            List<HomeWidget> ahead = d < 0 ? [.. above.AsEnumerable().Reverse()] : line.GetRange(at + 1, line.Count - at - 1);
            var nearest = ahead.Where((x, i) => !ahead.GetRange(0, i).Exists(y => Cover(y, columns).Meets(Cover(x, columns))));
            Drop(key, null, null, Shown(w, columns), columns, [.. (d < 0 ? above.Except(nearest) : above.Concat(nearest)).Select(x => x.Key)], shown);
            return;
        }
        int gap = line.IndexOf(w) + d;
        line.Remove(w);
        Drop(key, gap > 0 ? line[gap - 1].Key : null, gap < line.Count ? line[gap].Key : null, Shown(w, columns), columns);
    }

    /// Whether there is a column to go to at the left (-1) or right (+1) among `columns`.
    public static bool CanMoveAcross(string key, int d, int columns) =>
        Of(key) is { } w && columns > 1 && Cover(w, columns) is var from && from.First + d >= 0 && from.End + d <= columns;

    /// Into the column before (-1) or after (+1) among `columns`, at the same place among the blocks on the home. A
    /// block over several columns moves by one of them. What stands above or below it on both sides of the move stays so.
    public static void MoveAcross(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (!CanMoveAcross(key, d, columns)) return;
        var w = Of(key)!;
        var from = Cover(w, columns);
        int to = from.First + d, left = d > 0 ? from.First : from.End - 1, entered = d > 0 ? from.End : to;
        var line = Line(w, columns, shown);
        int at = line.IndexOf(w);
        var above = line.GetRange(0, at);
        var other = Order().Where(x => x != w && Cover(x, columns).Has(entered) && (shown is null || shown.Contains(x.Key))).ToList();
        int least = other.FindLastIndex(above.Contains) + 1, most = other.FindIndex(x => line.IndexOf(x) > at);
        int rank = above.Skip(least > 0 ? above.IndexOf(other[least - 1]) + 1 : 0).Count(x => Cover(x, columns).Has(left));
        int gap = Math.Min(least + rank, most < 0 ? other.Count : most);
        w.Column = to; // its own column is the one it goes to (Drop keeps the nearest its neighbours allow)
        Drop(key, gap > 0 ? other[gap - 1].Key : null, gap < other.Count ? other[gap].Key : null, to, columns, [.. above.Concat(other.Take(gap)).Select(x => x.Key)], shown);
    }
}
