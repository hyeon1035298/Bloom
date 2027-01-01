using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Board.Core;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// Made-up contents for the pictures of the home's blocks (HomePictures), for a block the user has nothing for yet: its
/// picture then shows what it looks like with something in it, and says that it is a sample. Nothing here is ever on the
/// home itself. The engine makes the rows of them that it makes of the user's (Engine.HomeGlance.cs).
internal static class HomeSamples
{
    /// What the rows are called: files and sessions, chats, notes, boards, copied words.
    public static string[] Titles => [Tr("견적서 최종", "Final quote"), Tr("표지 시안", "Cover draft"), Tr("여행 일정", "Trip plan")];
    private static string[] ChatTitles => [Tr("여행 일정 짜기", "Plan the trip"), Tr("매출 표 정리하기", "Tidy the sales table"), Tr("메일 답장 쓰기", "Write an email reply")];
    private static string[] NoteTitles => [Tr("장보기", "Groceries"), Tr("회의에서 정한 것", "Meeting decisions"), Tr("읽을 책", "Books to read")];
    private static string[] BoardTitles => [Tr("봄 캠페인", "Spring campaign"), Tr("이사 준비", "Moving plan")];
    private static string[] CopiedWords => [Tr("오늘 저녁 7시에 만나요", "See you at 7 tonight"), "https://example.com", Tr("3층 회의실", "Meeting room, 3rd floor")];
    /// T3's folders, each with its last chat and when that was.
    public static (string Title, string Chat, DateTime At)[] Projects =>
    [
        (Tr("쇼핑몰 앱", "Shop app"), Tr("결제 화면 검수", "Checkout review"), Before(0)), (Tr("홈페이지", "Website"), Tr("번역 확인", "Check the translation"), Before(1)),
        (Tr("포트폴리오", "Portfolio"), Tr("첫 화면 글자", "Type on the first page"), Before(2)),
    ];

    /// The rows that stand in for a block with nothing in it (App\Engine): the way to make the first one, or to switch on
    /// what fills it.
    private static readonly HashSet<string> StandIns = ["note:add", "board:new", "aiwork:inbox", "t3projects:status", "t3project:" + T3Chats.ScratchKey];
    private const string SettingStandIn = "home:setting:";

    /// The blocks that leave the home while there is nothing to show in them (Engine.RootEmpty).
    private static readonly HashSet<string> Comes = ["usage", "timers", Home.FavoritesKey, Home.MostUsedKey, "recent", "recentfiles", "clipboard", "threads", "commands"];

    /// Whether block `key` can be on and yet not on the home, for having nothing to show now.
    public static bool CanBeAway(string key) => Comes.Contains(key);

    /// Whether the picture of block `key` needs a sample: `built` (null: not even that) is the block as made of what the
    /// user has.
    public static bool Needed(string key, Section? built) => key switch
    {
        "usage" => AiUsage.Accounts.Count == 0,
        "tokens" or "tokenchart" or "tokenmodels" or "tokensessions" => NoTokens,
        "player" => !HomePlayer.Now().Has,
        "timers" => !Core.Timers.Waiting.Any(),
        "week" => false, // its rows are picked as it is laid out: before that it only looks empty
        _ => built is null || built.Widget is null && built.Items.TrueForAll(i => StandIns.Contains(i.Id) || i.Id.StartsWith(SettingStandIn, StringComparison.Ordinal)),
    };

    /// The tokens were never counted, or there are no logs to count: a picture must not start the counting.
    public static bool NoTokens => TokenStats.Counted is null || TokenStats.NoLogs;

    public static List<UsageAccount> Accounts
    {
        get
        {
            DateTime now = DateTime.Now, soon = now.AddHours(3), later = now.AddDays(3);
            UsageLimit Hours(double used) => new(UsageLimit.Window(UsageLimit.SessionMins), used, soon, UsageLimit.SessionMins);
            UsageLimit Week(double used) => new(UsageLimit.Window(UsageLimit.WeekMins), used, later, UsageLimit.WeekMins);
            return
            [
                new("Claude", null, [Hours(32), Week(47)], now) { Id = "sample:claude", Kind = "claude" },
                new("ChatGPT", null, [Hours(18), Week(21)], now) { Id = "sample:chatgpt", Kind = "chatgpt" },
            ];
        }
    }

    public static List<TimerEntry> Timers
    {
        get
        {
            var now = DateTimeOffset.Now;
            var today = new DateTimeOffset(now.Date.AddDays(1).AddHours(10), now.Offset);
            return
            [
                new() { Id = "sample:1", Label = Tr("쉬는 시간", "Break"), Started = now.AddMinutes(-4).ToUnixTimeMilliseconds(), Due = now.AddMinutes(11).ToUnixTimeMilliseconds() },
                new() { Id = "sample:2", Kind = "reminder", Label = Tr("주간 회의", "Weekly meeting"), Due = today.ToUnixTimeMilliseconds() },
                new() { Id = "sample:3", Kind = "reminder", Label = Tr("치과", "Dentist"), Due = today.AddDays(1).AddHours(5).ToUnixTimeMilliseconds() },
            ];
        }
    }

    public static NowPlaying.Song Song => new(null, "", Tr("한낮의 정원", "Midday Garden"), "Bloom Ensemble", true, true, true, true, true, null);

    public static List<ResultItem> Files
    {
        get
        {
            var (names, types, glyphs) = (Titles, new[] { ".pdf", ".png", ".xlsx" }, new[] { G.Document, '\uEB9F', G.Document });
            return [.. names.Select((name, i) => new ResultItem { Id = "sample:" + name, Kind = ItemKind.File, Title = name + types[i], Accessory = Engine.Ago(Before(i)), Icon = IconSpec.Of(glyphs[i]) })];
        }
    }

    public static IEnumerable<ClipEntry> Copied => CopiedWords.Select((words, i) => new ClipEntry { Id = "sample:" + i, Text = words, Copied = Ms(Before(i)) });

    public static IEnumerable<ChatThread> Chats => ChatTitles.Select((title, i) => new ChatThread { Id = "sample:" + i, Title = title, Updated = Ms(Before(i)) });

    public static IEnumerable<Note> Notes => NoteTitles.Select((title, i) => new Note { Id = "sample:" + i, Text = title, Updated = Ms(Before(i)) });

    public static IEnumerable<BoardIndexEntry> Boards => BoardTitles.Select((title, i) => new BoardIndexEntry { Id = "sample:" + i, Title = title, ItemCount = 8 - 3 * i, UpdatedAt = Ms(Before(i)) });

    /// A PC that has all that `parts` can show. Nothing runs for it.
    public static PcState Pc(IEnumerable<PcPart> parts)
    {
        var pc = new PcState(MadeUpPc.WithAll(), new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        pc.Want(parts.SelectMany(p => p.Wants)).Dispose(); // what was read stays
        return pc;
    }

    /// How many icons stand in for a row of them.
    private const int IconsShown = 6;

    /// The commands that stand in for what block `key` has: the first ones, but for the most opened apps the ones after
    /// those, so that they differ from the favorites beside them.
    public static IEnumerable<SysEntry> Commands(string key) =>
        SystemItems.Commands.Where(e => Features.Shows(e.Id)).Skip(key == Home.MostUsedKey ? IconsShown : 0).Take(IconsShown);

    public static AgentTask[] Work =>
    [
        new("sample:1", "Claude Code", Tr("로그인 화면 고치기", "Fix the sign-in screen"), null, true, DateTime.UtcNow.AddMinutes(-3)),
        new("sample:2", "Codex", Tr("번역 확인", "Check the translation"), null, false, DateTime.UtcNow.AddMinutes(-12)),
        new("sample:3", "Claude Code", Tr("테스트 다시 돌리기", "Run the tests again"), null, false, DateTime.UtcNow.AddMinutes(-41)),
        new("sample:4", "Claude Code", Tr("소개 글 다듬기", "Polish the introduction"), null, false, DateTime.UtcNow.AddHours(-1)),
        new("sample:5", "Codex", Tr("표 정리하기", "Tidy the table"), null, false, DateTime.UtcNow.AddHours(-2)),
    ];

    private static DateTime Before(int i) => DateTime.Now - (i switch { 0 => TimeSpan.FromMinutes(10), 1 => TimeSpan.FromHours(1), _ => TimeSpan.FromDays(1) });

    private static long Ms(DateTime at) => new DateTimeOffset(at).ToUnixTimeMilliseconds();
}
