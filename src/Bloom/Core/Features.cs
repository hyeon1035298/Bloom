using System;
using Bloom.Search;

namespace Bloom.Core;

/// Bloom's features the user can switch off (설정 > 기능) when they don't use them. One that is off leaves the search
/// results, the command list, the home and the favorites row, and its shortcut is let go; nothing it saved is deleted
/// (timers already set still ring), and switching it on brings everything back. The clipboard history and the work
/// notices keep their own switches (Settings.ClipHistory / Notices), as they run in the background.
internal static class Features
{
    /// key, name, what it is and what leaves with it, glyph — grouped as the settings page shows them.
    public static readonly (string group, string key, string name, string about, char glyph)[] All =
    {
        ("ai", "chat", Tr("AI 채팅", "AI Chat"), Tr("Tab, 대화 창, 검색 끝의 ‘AI에게 묻기’", "Tab, chat window, ‘Ask AI’ at the end of search"), G.Chat),
        ("ai", "lens", "Bloom Lens", Tr("화면을 골라 AI에게 묻기, 번역, 글자 복사와 단축키", "Select a screen region to ask AI, translate, or copy text, with shortcuts"), G.Lens),
        ("ai", "quick", Tr("AI 빠른 동작", "AI Quick Actions"), Tr("선택한 글 요약, 번역, 다듬기와 단축키", "Summarize, translate, or polish selected text, with shortcut"), G.Sparkle),
        ("search", "calc", Tr("계산기, 단위, 환율", "Calculator, units, currency"), Tr("검색줄에 식을 적으면 바로 계산 (12*3, 5km to mi, 100 usd)", "Instant calculations in the search bar (12*3, 5km to mi, 100 usd)"), G.Calculator),
        ("search", "dates", Tr("날짜와 세계 시간", "Dates and world clock"), Tr("‘100일 뒤’ ‘크리스마스까지’ ‘뉴욕 시간’ ‘도쿄 오후 3시’를 바로 계산", "Instant answers for ‘in 100 days’, ‘until Christmas’, ‘New York time’, ‘Tokyo 3pm’"), G.Calendar),
        ("search", "timers", Tr("타이머와 알림", "Timers and reminders"), Tr("‘10분 타이머’, ‘오후 3시 회의’, 홈 타이머 블록, 설정된 타이머 유지", "‘10m timer’, ‘3pm meeting’, Home timer block, active timers keep running"), G.Stopwatch),
        ("search", "calendar", Tr("캘린더", "Calendar"), Tr("월 달력과 홈의 ‘이번 주’ 블록", "Monthly calendar and Home ‘This Week’ block"), G.Calendar),
        ("search", "color", Tr("컬러 피커", "Color Picker"), Tr("화면 색 찍기, 색 코드 검색, 그라데이션 추천과 단축키", "Screen color picker, color code lookup, gradient suggestions, and shortcut"), G.Eyedrop),
        ("search", "emoji", Tr("이모지와 기호", "Emoji and symbols"), Tr("‘하트’ ‘화살표’로 찾아 붙여넣기와 그 단축키", "Search and paste by name like ‘heart’ or ‘arrow’ and its shortcut"), ''),
        ("search", "system", Tr("볼륨과 시스템 조작", "Volume and system controls"), Tr("‘볼륨 30’, 다크 모드, 블루투스 같은 켜고 끄기", "‘volume 30’, toggle dark mode, Bluetooth, and more"), G.Sliders),
        ("search", "quicklinks", Tr("사이트 바로 가기", "Site Shortcuts"), Tr("‘yt 고양이’처럼 단축어로 사이트 검색", "Search websites with keywords like ‘yt cats’"), G.Link),
        ("search", "bookmarks", Tr("브라우저 북마크", "Browser Bookmarks"), Tr("Chrome, Edge, 웨일 같은 브라우저의 북마크를 검색 결과에 표시", "Shows bookmarks from Chrome, Edge, Whale, and other browsers in search results"), G.Bookmark),
        ("search", "mine", Tr("사용자 명령", "Custom Commands"), Tr("직접 만든 스크립트, 글 조각, 연속 실행", "Custom scripts, snippets, and multi-step actions"), G.Bolt),
        ("tools", "board", Tr("보드", "Board"), Tr("레퍼런스, 마크다운, AI를 함께 놓는 실시간 공유 보드 창", "A live shared board for references, Markdown, and AI"), G.Board),
        ("tools", "notes", Tr("메모장과 도구 창", "Notes and tool windows"), Tr("메모, 타이머, 계산기, 클립보드를 런처 옆 창으로 띄우기", "Notes, Timer, Calculator, and Clipboard in windows beside the launcher"), G.Document),
        ("tools", "player", Tr("미니 플레이어", "Mini Player"), Tr("오디오 파일을 직접 재생하거나 JRiver, foobar2000, MusicBee로 보내기", "Plays audio files or sends them to JRiver, foobar2000, or MusicBee"), '\uE8D6'),
        ("tools", "docs", Tr("마크다운 문서 (.md)", "Markdown Documents (.md)"), Tr("탐색기의 ‘연결 프로그램’과 검색 결과에서 .md 파일을 Bloom으로 보기", "Opens .md files in Bloom from File Explorer and search results"), G.Page),
        ("tools", "windows", Tr("창 전환", "Window Switcher"), Tr("열린 창 목록, 검색 결과의 열린 창과 단축키", "Open windows list, matching windows in search results, and shortcut"), G.Windows),
        ("tools", "layout", Tr("창 배치", "Window Layout"), Tr("‘왼쪽 절반’ ‘최대화’ ‘다음 화면으로’처럼 앞의 창 옮기기", "Snap or move the active window like ‘Left Half’, ‘Maximize’, ‘Next Display’"), G.Layout),
        ("tools", "winget", Tr("앱 설치 (winget)", "Install Apps (winget)"), Tr("‘설치 vlc’처럼 찾아서, 확인한 뒤 설치", "Find with ‘install vlc’, confirm, and install"), G.Download),
        ("tools", "processes", Tr("앱 종료", "Quit Apps"), Tr("멈춘 프로그램 찾아서 끄기", "Find and force quit unresponsive apps"), G.Close),
        ("tools", "space", "Bloom Space Cleaner", Tr("디스크를 지도로 보고 큰 파일 정리", "Visualize disk space and clean up large files"), G.Broom),
    };

    /// What stands under a feature's name on 설정 > 기능, where the name alone says too little; null: nothing.
    public static string? Brief(string key) => key switch
    {
        "lens" => Tr("화면을 골라 묻기, 번역, 글자 복사", "Ask about a screen region, translate, or copy its text"),
        "quick" => Tr("선택한 글 요약, 번역, 다듬기", "Summarize, translate, or polish selected text"),
        "mine" => Tr("스크립트, 글 조각, 연속 실행", "Scripts, snippets, and multi-step actions"),
        "board" => Tr("레퍼런스와 AI를 함께 놓는 공유 보드", "A shared board for references and AI"),
        "space" => Array.Find(All, f => f.key == key).about,
        _ => null,
    };

    /// What a feature's line leaves out, for its tooltip, which the settings' filter finds it by too; null: nothing.
    public static string? Tip(string key) => key switch
    {
        "board" => Tr("컬러도 함께 모읍니다. 검색줄의 ‘보드’, Bloom Lens의 ‘보드로 보내기’, 보드 MCP로도 씁니다.", "Holds colors too. Reach it with ‘board’ in search, ‘Send to board’ in Bloom Lens, or the Board MCP."),
        "notes" => Tr("검색줄에서 메모도 찾습니다.", "Notes also turn up in the search bar."),
        "player" => Tr("런처 옆 작은 창에서 대기열을 봅니다. 파일 검색 결과에서 ‘미니 플레이어로 재생’을 고릅니다.", "Shows its queue in a small window beside the launcher. Choose ‘Play in mini player’ in file search results."),
        "docs" => Tr("검색한 .md 파일에 ‘Bloom으로 보기’가 나옵니다.", "Adds ‘View in Bloom’ to .md files in search."),
        "winget" => Tr("Windows winget을 쓰며, 설치할 때마다 확인 창이 뜹니다.", "Uses Windows winget and asks to confirm each time."),
        _ => null,
    };

    public static bool On(string key) => !Settings.Current.FeaturesOff.Contains(key);

    public static void Set(string key, bool on)
    {
        var off = Settings.Current.FeaturesOff;
        if (on) off.Remove(key);
        else if (!off.Contains(key)) off.Add(key);
        Settings.Save();
    }

    /// The feature a command, a favorite or a home block belongs to (null: always there).
    public static string? Of(string id) => id switch
    {
        "cmd:ai" or "cmd:threads" or "threads" or "t3projects" or "cmd:lab" or "ask" => "chat",
        _ when Ui.LabHomeBlocks.Is(id) => "chat", // 디자인 실험실's home blocks, as its command
        "cmd:lens" or "cmd:pin" or "cmd:capture" or "cmd:captures" or "cmd:record" => "lens",
        "cmd:quick" => "quick",
        "cmd:timer" or "timers" => "timers",
        "cmd:calendar" or "week" => "calendar",
        "cmd:color" => "color",
        "cmd:emoji" => "emoji",
        "cmd:system" or Home.SystemKey => "system",
        _ when id.StartsWith("sys:", StringComparison.Ordinal) => "system", // a switch pinned as a favorite
        _ when App.PcPart.OnHome(id) is not null => "system",
        "cmd:quicklinks" => "quicklinks",
        "cmd:commands" => "mine",
        "cmd:notes" or "cmd:tools" or "notes" => "notes",
        "cmd:player" or "player" => "player",
        "cmd:board" or "boards" => "board",
        "cmd:windows" => "windows",
        "cmd:layout" => "layout",
        "cmd:winget" => "winget",
        _ when id.StartsWith("layout:", StringComparison.Ordinal) => "layout", // pinned or given a shortcut
        "cmd:processes" => "processes",
        "cmd:space" => "space",
        _ => null,
    };

    /// The command, favorite or home block shows: it belongs to no feature, or to one that is on (디자인 실험실 and its home
    /// blocks have a switch of their own, Settings.LabOn).
    public static bool Shows(string id) => (!(id == "cmd:lab" || Ui.LabHomeBlocks.Is(id)) || Settings.Current.LabOn)
        && (Of(id) is not { } f || On(f));
}
