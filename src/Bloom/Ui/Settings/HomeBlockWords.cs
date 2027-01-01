using System;
using System.Linq;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// What 설정 › 런처 › 홈 블록 says of a block: under its name what it still needs, and the rest in its tooltip.
internal static class HomeBlockWords
{
    /// What the block still needs before it shows anything; else what it shows, which only the searches read. `looks`: the
    /// PC may be looked through for the programs it needs.
    public static LineWords Line(string key, bool looks = true) => Needs(key, looks) is { } needed ? needed : new LineWords(null, null, key switch
    {
        "usage" => Tr("5시간과 주간 한도", "5-hour and weekly limits"),
        "tokens" => Tr("환산액, 토큰, 호출", "Est. cost, tokens, calls"),
        "tokenchart" => Tr("날짜별 막대그래프", "Bar chart by date"),
        "tokenmodels" => Tr("많이 쓴 모델과 비율", "Top models and their share"),
        "tokensessions" => Tr("토큰을 많이 쓴 세션", "Sessions with the most tokens"),
        "timers" => Tr("진행 중인 타이머와 알림", "Active timers and reminders"),
        "week" => Tr("오늘부터 7일 알림", "Reminders for the next 7 days"),
        Home.FavoritesKey => Tr("Ctrl+1부터 9까지", "Ctrl+1 through 9"),
        Home.MostUsedKey => Tr("Bloom에서 자주 여는 앱", "Apps you open most from Bloom"),
        "recent" => Tr("최근에 연 앱과 파일", "Recently opened apps and files"),
        "recentfiles" => Tr("Windows에서 연 파일", "Files opened in Windows"),
        "clipboard" => Tr("클립보드 기록", "Clipboard History"),
        "threads" => Tr("이어 가기 좋은 대화", "Recent AI chats to continue"),
        "aiwork" => Tr("답을 기다리는 작업부터", "Tasks waiting for you first"),
        "t3projects" => Tr("누르면 최근 대화로", "Click to continue the latest chat"),
        "notes" => Tr("최근 메모와 새 메모", "Recent notes and a new note"),
        "player" => Tr("지금 재생 중인 곡", "Track playing now"),
        "boards" => Tr("최근 보드와 새 보드", "Recent boards and a new board"),
        Home.SystemKey => Tr("볼륨, 마이크, 다크 모드", "Volume, microphone, dark mode"),
        "commands" => Tr("Bloom의 기능 목록", "List of Bloom features and commands"),
        LabHomeBlocks.Lab => Tr("도구와 최근 작업", "Tools and recent jobs"),
        _ when LabHomeBlocks.Is(key) => Tr("새 작업과 최근 작업", "New and recent jobs"),
        _ when PcPart.OnHome(key) is not null => Home.Name(Home.SystemKey),
        _ => Home.About(key),
    });

    /// What has to be switched on or installed first; null: nothing.
    private static string? Needs(string key, bool looks)
    {
        var s = Settings.Current;
        if (Features.Of(key) is { } feature && !Features.On(feature)) return SettingsView.FeatureOff;
        return key switch
        {
            "usage" when looks && !AiUsage.Available => Tr("Claude Code와 Codex가 없습니다", "Claude Code and Codex not found"),
            "aiwork" when !s.Notices => Tr("작업 알림을 켜야 합니다", "Turn on Task Notifications first"),
            "t3projects" when !s.T3Link => Tr("T3 Code 연결을 켜야 합니다", "Turn on T3 Code Connection first"),
            "clipboard" when !s.ClipHistory => Tr("클립보드 기록을 켜야 합니다", "Turn on Clipboard History first"),
            _ => null,
        };
    }

    /// All there is to know of the block, the memory and the first reading it takes included; null: its name says it.
    public static string? Tip(string key) => Home.About(key) + (key == "usage" ? "\n" + Tr("켜면 메모리 약 +2 MB부터", "Uses ~2 MB+ of memory when enabled") : "") is { Length: > 0 } tip ? tip : null;

    public static char Glyph(string key) => PcPart.OnHome(key) is { } pc ? pc.Glyph
        : Array.Find(Home.Kinds, k => k.key == key).glyph;
}
