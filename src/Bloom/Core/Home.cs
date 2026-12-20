using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Lab;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Core;

/// One block of the empty view (the home): which, whether it shows, and how (홈 편집).
internal sealed class HomeWidget
{
    public string Key { get; set; } = "";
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

    public int? Count { get; set; } // a list block's rows (Home.Count); null = its kind's
    public bool Collapsed { get; set; } // only its header shows
    public string? Period { get; set; } // a token block's span (Ai\TokenPeriod's name); null = the last 24 hours
}

/// The home (the launcher with an empty search line) as blocks the user turns on and orders
/// (설정 > 홈 화면, or Ctrl+K "홈에 고정" on the calendar / clipboard / AI chat / notes / player commands). On a wide launcher the blocks
/// stand in up to three columns (Ui\Controls\HomeColumns.cs); the list keeps the first column's blocks first, then the
/// second's and the third's, so in one column they stack in its order. `count`: a list block's rows by default (0: not
/// a list); `column`: the column it starts in.
/// The columns as laid out may be fewer than a block's column (the count picked, or a launcher too narrow for it): a
/// block of a column not shown stands at the end of the last one shown, in its order, and goes back once there is room.
internal static class Home
{
    public static readonly (string key, string name, string about, char glyph, bool on, int count, int column)[] Kinds =
    {
        ("usage", Tr("AI 사용량", "AI Usage"), Tr("Claude Code · Codex에 물어본 5시간 · 주간 사용량", "5-hour and weekly usage for Claude Code · Codex"), G.Model, true, 0, 0),
        ("tokens", Tr("토큰 사용량", "Token Usage"), Tr("API 환산액 · 토큰 · 호출 · 캐시 적중률 · 처음 켜면 기록 전체를 백그라운드에서 한 번 읽음 · 압축된 Codex 기록 제외", "Est. API cost · Tokens · Calls · Cache hit rate · Scans full history once in background on first enable · Excludes compacted Codex logs"), G.Speed, false, 0, 0),
        ("tokenchart", Tr("토큰 그래프", "Token Chart"), Tr("시간 · 날짜별 토큰 막대그래프 · 처음 켜면 기록 전체를 백그라운드에서 한 번 읽음 · 압축된 Codex 기록 제외", "Hourly and daily token bar chart · Scans full history once in background on first enable · Excludes compacted Codex logs"), G.Clock, false, 0, 0),
        ("tokenmodels", Tr("모델별 사용량", "Usage by Model"), Tr("토큰을 많이 쓴 모델과 그 비율 · effort 비율 · 처음 켜면 기록 전체를 백그라운드에서 한 번 읽음 · 압축된 Codex 기록 제외", "Top models by token share · Effort breakdown · Scans full history once in background on first enable · Excludes compacted Codex logs"), G.Sliders, false, 5, 1),
        ("tokensessions", Tr("세션별 사용량", "Usage by Session"), Tr("토큰을 많이 쓴 세션 · 제목 · 폴더 · effort · 처음 켜면 기록 전체를 백그라운드에서 한 번 읽음 · 압축된 Codex 기록 제외", "Top sessions by token usage · Title · Folder · Effort · Scans full history once in background on first enable · Excludes compacted Codex logs"), G.Tag, false, 5, 1),
        ("timers", Tr("타이머 · 알림", "Timers · Reminders"), Tr("진행 중인 타이머와 알림 (있을 때만 표시)", "Active timers and reminders (shown only when running)"), G.Stopwatch, true, 3, 0),
        ("week", Tr("이번 주", "This week"), Tr("오늘부터 7일의 알림 — 날짜를 누르면 캘린더", "Reminders for the next 7 days — click a date to open Calendar"), G.Calendar, true, 0, 0),
        ("favorites", Tr("즐겨찾기", "Favorites"), Tr("아이콘 줄 · Ctrl+1…9", "Icon row · Ctrl+1…9"), G.Star, true, 0, 1),
        ("recent", Tr("최근 사용", "Recent Items"), Tr("최근에 연 앱 · 파일", "Recently opened apps and files"), G.History, true, 5, 1),
        ("recentfiles", Tr("최근 파일", "Recent Files"), Tr("Windows가 기억하는 최근에 연 파일", "Recently opened files from Windows history"), G.Document, false, 3, 1),
        ("clipboard", Tr("최근 복사", "Recently copied"), Tr("클립보드 기록의 최근 항목", "Recent items from clipboard history"), G.Paste, false, 3, 1),
        ("threads", Tr("최근 AI 채팅", "Recent AI chats"), Tr("이어 가기 좋은 대화", "Recent AI chats to continue"), G.Chat, false, 3, 1),
        ("aiwork", Tr("AI 작업", "AI tasks"), Tr("승인과 답변이 필요한 작업부터 표시합니다. 작업 알림을 켜야 합니다", "Shows tasks awaiting approval or a reply first. Requires Task Notifications"), G.Bell, false, 3, 1),
        ("t3projects", Tr("T3 프로젝트", "T3 Projects"), Tr("프로젝트를 누르면 새 대화를 엽니다. 최근 대화는 Ctrl+Enter로 이어갑니다", "Select a project for a new chat. Press Ctrl+Enter to continue its recent chat"), G.Folder, false, 3, 1),
        ("notes", Tr("메모", "Notes"), Tr("최근 메모 · 누르면 메모 창에서 열림 · 새 메모", "Recent notes · Click to open in Notes window · New note"), G.Document, false, 3, 1),
        ("player", Tr("플레이어", "Player"), Tr("지금 재생 중인 곡과 이전 · 재생 · 다음 · Bloom이 재생하지 않으면 다른 앱의 곡", "Now playing track and playback controls · Shows media from other apps when Bloom is idle"), Music.PlayerGlyph.Music, false, 0, 1),
        ("boards", Tr("보드", "Boards"), Tr("최근 보드 · 누르면 보드 창에서 열림 · 새 보드", "Recent boards · Click to open in a board window · New board"), G.Board, false, 3, 1),
        ("commands", Tr("명령", "Command"), Tr("Bloom의 기능 목록", "List of Bloom features and commands"), G.Settings, true, 0, 1),
        // 디자인 실험실 (Ui\Lab\LabHomeBlocks.cs): its block and one per experiment, all off until added
        (LabHomeBlocks.Lab, Tr("디자인 실험실", "Design Lab"), Tr("4가지 실험 시작 버튼과 최근 실험", "Start buttons for the four experiments and recent ones"), G.Palette, false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.ImagePrompt), LabKindText.Name(LabKind.ImagePrompt), LabHomeBlocks.About, LabKindText.Glyph(LabKind.ImagePrompt), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.TypeQa), LabKindText.Name(LabKind.TypeQa), LabHomeBlocks.About, LabKindText.Glyph(LabKind.TypeQa), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.Taste), LabKindText.Name(LabKind.Taste), LabHomeBlocks.About, LabKindText.Glyph(LabKind.Taste), false, LabHomeBlocks.RecentCount, 1),
        (LabHomeBlocks.Key(LabKind.Frames), LabKindText.Name(LabKind.Frames), LabHomeBlocks.About, LabKindText.Glyph(LabKind.Frames), false, LabHomeBlocks.RecentCount, 1),
    };

    /// The most columns the home can be split into (홈 편집's 1 · 2 · 3).
    public const int MaxColumns = 3;

    /// The rows a list block can be set to show (홈 편집's − n +).
    public const int CountMin = 1, CountMax = 10;

    /// The commands whose feature can sit on the home (Ctrl+K → 홈에 고정).
    public static string? ForCommand(string id) => id switch
    {
        "cmd:calendar" => "week",
        "cmd:clipboard" => "clipboard",
        "cmd:threads" => "threads",
        "cmd:notes" => "notes",
        "cmd:player" => "player",
        "cmd:board" => "boards",
        _ => null,
    };

    public static string Name(string key) => Kinds.FirstOrDefault(k => k.key == key).name ?? key;

    /// The columns picked in 홈 편집 (1 to MaxColumns), or 0 before a pick: two once the launcher is wide enough
    /// (Ui\Controls\HomeColumns.cs).
    public static int Picked() => Settings.Current.HomeColumnCount is var n && n is >= 1 and <= MaxColumns ? n : 0;

    /// The columns the blocks are kept in: those picked, or two before a pick (the columns the home has always had).
    public static int Kept() => Picked() is > 0 and var n ? n : 2;

    /// Every known block once, in the user's order, the first column's first (new kinds join with their defaults). A
    /// list kept before columns is split where it keeps its order (Split); a null in a hand-edited list goes.
    public static List<HomeWidget> Order()
    {
        var s = Settings.Current;
        if (s.Home is not { Count: > 0 })
            s.Home = Kinds.Select(k => new HomeWidget { Key = k.key, On = k.on, Column = k.column }).ToList();
        var known = Kinds.Select(k => k.key).ToHashSet();
        s.Home = s.Home.Where(w => w is not null && known.Contains(w.Key)).GroupBy(w => w.Key).Select(g => g.First()).ToList();
        if (s.Home.TrueForAll(w => w.Column is null)) Split(s.Home);
        foreach (var k in Kinds)
            if (!s.Home.Exists(w => w.Key == k.key)) s.Home.Add(new HomeWidget { Key = k.key, On = k.on, Column = k.column });
        foreach (var w in s.Home) w.Column = Math.Clamp(w.Column ?? Kind(w.Key).column, 0, MaxColumns - 1);
        Stack(s.Home);
        return s.Home;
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

    /// The first column's blocks first, then the next's, each column in its order.
    private static void Stack(List<HomeWidget> list)
    {
        var stacked = list.OrderBy(Col).ToList();
        list.Clear();
        list.AddRange(stacked);
    }

    /// The column a block stands in when the home shows `columns` of them: its own, or the last one shown.
    public static int Shown(HomeWidget w, int columns) => Math.Min(Col(w), Math.Max(1, columns) - 1);

    public static HomeWidget? Of(string key) => Order().Find(w => w.Key == key);

    public static bool IsOn(string key) => Of(key)?.On ?? false;

    public static void Set(string key, bool on)
    {
        if (Of(key) is not { } w) return;
        w.On = on;
        Settings.Save();
    }

    /// The rows a list block shows: its own count within CountMin…CountMax, else its kind's; 0 for a block of no rows.
    public static int Count(HomeWidget w) => Kind(w.Key).count is > 0 and var kind ? Math.Clamp(w.Count ?? kind, CountMin, CountMax) : 0;

    public static void SetCount(string key, int count)
    {
        if (Of(key) is not { } w || Count(w) == 0) return;
        w.Count = Math.Clamp(count, CountMin, CountMax);
        Settings.Save();
    }

    public static void SetCollapsed(string key, bool collapsed)
    {
        if (Of(key) is not { } w) return;
        w.Collapsed = collapsed;
        Settings.Save();
    }

    /// A token block's span (Ai\TokenPeriod's name), kept as its chips set it.
    public static void SetPeriod(string key, string period)
    {
        if (Of(key) is not { } w) return;
        w.Period = period;
        Settings.Save();
    }

    /// The blocks' order, columns and switches in a word: the home's look hangs on it (Ui\Launcher\Launcher.Kept.cs).
    public static string Arrangement() => string.Join(",", Order().Select(w => w.Key + (w.On ? "" : "-") + Col(w)));

    /// A block put down between two others (dragged, or moved a place): before `below`, else after `above` (null and
    /// null: an empty column's end), in column `column` of the `columns` laid out. That column holds the kept columns
    /// from its own to, for the last one laid out, the last there is (those folded into it); the block takes the one
    /// of them its neighbours allow that is nearest its own, so in one column a block between two of a column joins it
    /// and one between two columns keeps its own.
    public static void Drop(string key, string? above, string? below, int column, int columns)
    {
        var list = Order();
        if (list.Find(w => w.Key == key) is not { } w) return;
        var a = list.Find(x => x.Key == above && x != w);
        var b = list.Find(x => x.Key == below && x != w);
        columns = Math.Clamp(columns, 1, MaxColumns);
        int least = Math.Clamp(column, 0, columns - 1), most = least < columns - 1 ? least : MaxColumns - 1;
        int lo = Math.Clamp(a is null ? least : Col(a), least, most), hi = Math.Clamp(b is null ? most : Col(b), least, most);
        int to = Math.Clamp(Col(w), lo, Math.Max(lo, hi));
        list.Remove(w);
        int at = b is not null ? list.IndexOf(b)
            : a is not null ? list.IndexOf(a) + 1
            : list.FindIndex(x => Col(x) > to) is >= 0 and var next ? next : list.Count;
        w.Column = to;
        list.Insert(at, w);
        Stack(list);
        Settings.Save();
    }

    /// The blocks 홈 편집's "+ 블록 추가" offers, in their order: those switched off (a block of a feature switched off in
    /// 설정 > 기능 would not show on).
    public static List<HomeWidget> Hidden() => Order().Where(w => !w.On && Features.Shows(w.Key)).ToList();

    /// "+ 블록 추가": a block on again at the end of column `column` of the `columns` laid out (one: after the home's
    /// last block).
    public static void Add(string key, int column, int columns)
    {
        var rest = Order().Where(w => w.Key != key && (columns <= 1 || Shown(w, columns) == column)).ToList();
        AddAt(key, rest.Count > 0 ? rest[^1].Key : null, null, column, columns);
    }

    /// A block on again where its card from "+ 블록 추가" was dropped: between two others, as Drop puts it.
    public static void AddAt(string key, string? above, string? below, int column, int columns)
    {
        if (Of(key) is not { } w) return;
        w.On = true;
        Drop(key, above, below, column, columns);
    }

    /// The blocks a move goes past, in order: those on the home (`shown`; null: every block, 설정's list), all of them
    /// in one column, the block's column's when there are more (`columns`, as laid out).
    private static List<HomeWidget> Line(HomeWidget w, int columns, IReadOnlyCollection<string>? shown) =>
        Order().Where(x => (shown is null || shown.Contains(x.Key) || x == w) && (columns <= 1 || Shown(x, columns) == Shown(w, columns))).ToList();

    /// Whether a block can move a place up (-1) or down (+1) on the home as laid out in `columns`.
    public static bool CanStep(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (Of(key) is not { } w) return false;
        var line = Line(w, columns, shown);
        int j = line.IndexOf(w) + d;
        return j >= 0 && j < line.Count;
    }

    /// One place up (-1) or down (+1) past the blocks as laid out (Line): in one column a block past its column's end
    /// joins the next column there.
    public static void Step(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (!CanStep(key, d, columns, shown)) return;
        var w = Of(key)!;
        var line = Line(w, columns, shown);
        int gap = line.IndexOf(w) + d;
        line.Remove(w);
        Drop(key, gap > 0 ? line[gap - 1].Key : null, gap < line.Count ? line[gap].Key : null, Shown(w, columns), columns);
    }

    /// Whether ‹ (-1) or › (+1) has a column to go to among `columns`.
    public static bool CanMoveAcross(string key, int d, int columns) =>
        Of(key) is { } w && columns > 1 && Shown(w, columns) + d is var to && to >= 0 && to < columns;

    /// ‹ ›: into the column before (-1) or after (+1) among `columns`, at the same place among the blocks on the home.
    public static void MoveAcross(string key, int d, int columns, IReadOnlyCollection<string>? shown)
    {
        if (!CanMoveAcross(key, d, columns)) return;
        var w = Of(key)!;
        int to = Shown(w, columns) + d;
        int i = Line(w, columns, shown).IndexOf(w);
        var other = Order().Where(x => x != w && Shown(x, columns) == to && (shown is null || shown.Contains(x.Key))).ToList();
        int gap = Math.Min(i, other.Count);
        w.Column = to; // its own column is the one it goes to (Drop keeps the nearest its neighbours allow)
        Drop(key, gap > 0 ? other[gap - 1].Key : null, gap < other.Count ? other[gap].Key : null, to, columns);
    }

    /// Dragged in the settings list: the block goes before what was at `before` (Count = at the end).
    public static void MoveTo(string key, int before)
    {
        var list = Order();
        int i = list.FindIndex(w => w.Key == key);
        if (i < 0) return;
        var rest = list.Where(w => w.Key != key).ToList();
        int gap = Math.Clamp(before > i ? before - 1 : before, 0, rest.Count);
        Drop(key, gap > 0 ? rest[gap - 1].Key : null, gap < rest.Count ? rest[gap].Key : null, 0, 1);
    }

    /// 설정's ▲ ▼: one place up (-1) or down (+1) in the whole list, hidden blocks too.
    public static void Move(string key, int d) => Step(key, d, 1, null);
}
