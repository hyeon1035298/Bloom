using System;
using System.Collections.Generic;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What one view of the launcher is: the chip in the search line, its hint, the footer's context, how its list
/// is built and how it behaves. A new view is one entry in Launcher.Views() plus its Engine.<View>.cs.
internal sealed class ViewSpec
{
    public Func<string?> Chip = () => null;
    public Func<string> Placeholder = () => "";
    public Func<string> Context = () => "Bloom";
    /// The list for the typed text; null for the views with their own path (Root, Files, Form, Chat).
    public Func<string, List<Section>>? Build;
    public bool Split; // the preview pane on the right
    public bool WideList; // … the narrower one, beside pictures rather than lines (LauncherSpace.WideListShare)
    public bool BothWays; // its items stand side by side too: all four arrow keys choose (the footer says so)
    public bool TwoLines; // its rows say where they come from on a line of their own (Row.TwoLines)
    public bool Stage; // the selected row big over the list, its Cells section under it (Launcher.Stage.cs)
    public bool KeepScroll; // a refresh while it is open keeps the scroll position (lists that tick)
    public bool Live; // data changes (Host.Later) refresh it
    public (string Keys, Func<string> What)? Arrows; // keys of its own while nothing is typed, as the footer says them
    public bool FitsHeight; // drawn smaller in a low window (Launcher.StageSmall), so drawn again as the window crosses that height
    public Func<ITool>? Tool; // a tool's own view in the place of the list (Launcher.HostedTool.cs)
    public bool NoLine; // there is nothing to type: no search line
    public Func<(string Key, string? State)>? Window; // the tool whose own window it can go on in (창으로 열기), and what goes along
}

internal sealed partial class Launcher
{
    private Dictionary<Mode, ViewSpec>? views;
    private static readonly ViewSpec NoView = new();

    private ViewSpec View(Mode m) => (views ??= Views()).TryGetValue(m, out var v) ? v : NoView;

    private Dictionary<Mode, ViewSpec> Views() => new()
    {
        [Mode.Root] = new()
        {
            Placeholder = () => Tr("검색하거나 AI에게 묻기", "Search or ask AI"),
            Context = () => box.Text.Trim() == Expressions.Key ? Tr("사용 가능한 표현", "Available expressions") : "Bloom",
            Live = true,
        },
        [Mode.Files] = new()
        {
            Chip = () => Tr("파일", "File"),
            Placeholder = () => Tr("파일 이름, ext:pdf, dm:today", "File name, ext:pdf, dm:today"),
            Context = () => host.Everything.Running ? Tr("파일 검색", "Search Files") : Tr("파일 검색, Everything 꺼짐", "File Search, Everything Off"),
            Split = true,
            TwoLines = true,
        },
        [Mode.Notes] = new()
        {
            Chip = () => Tr("메모", "Notes"),
            Placeholder = () => Tr("메모 찾기 또는 새로 쓰기", "Search or write a new note"),
            Context = () => Tr("메모", "Notes"),
            Build = text => Engine.NotesView(text, notePage?.Written),
            Split = true,
            TwoLines = true,
            KeepScroll = true,
            Window = () => ("notes", notePage?.HandOver()),
        },
        [Mode.Calc] = new()
        {
            Chip = () => Tr("계산기", "Calculator"),
            Placeholder = () => CalcTool.Example,
            Context = () => Tr("계산기", "Calculator"),
            Tool = () => new CalcTool(lineBox) { AnswerChanged = UpdateChrome },
            Window = () => ("calc", lineBox.Text),
        },
        [Mode.Keys] = new()
        {
            Chip = () => Tr("단축키", "Shortcuts"),
            Placeholder = () => Tr("앱 이름 또는 단축키로 찾기", "Search by app name or shortcut"),
            Context = () => Tr("단축키", "Shortcuts"),
            Build = Engine.KeysView,
            KeepScroll = true,
            Live = true,
            Window = () => ("keys", null),
        },
        [Mode.Player] = new()
        {
            Chip = () => Tr("미니 플레이어", "Mini Player"),
            Context = () => Tr("미니 플레이어", "Mini Player"),
            Arrows = ("Space", () => Tr("재생 또는 일시정지", "Play or pause")),
            Tool = () => new PlayerTool(FindMusic, hosted: true),
            NoLine = true,
            Window = () => ("player", hosted?.State),
        },
        [Mode.Threads] = new()
        {
            Chip = () => Tr("AI 채팅", "AI Chat"),
            Placeholder = () => Tr("대화 찾기 또는 새로 묻기", "Search chats or ask a new question"),
            Context = () => Tr("AI 채팅", "AI Chat"),
            Build = Engine.Threads,
            TwoLines = true,
            Live = true,
        },
        [Mode.Clipboard] = new()
        {
            Chip = () => Tr("클립보드", "Clipboard"),
            // 기록 | 상용구 (Launcher.ClipTabs)
            Placeholder = () => OnSnippets ? Tr("상용구 찾기", "Search snippets") : Tr("복사한 내용 찾기", "Search copied items"),
            Context = () => OnSnippets ? Tr("상용구", "Snippets")
                : Settings.Current.ClipHistory ? Tr("클립보드 기록", "Clipboard History")
                : Tr("클립보드 기록 꺼짐", "Clipboard History Off"),
            Build = text => OnSnippets ? Engine.SnippetsView(text) : Engine.ClipboardView(text, clipKind),
            Split = true,
            TwoLines = true,
            Live = true,
        },
        [Mode.Calendar] = new()
        {
            Chip = () => Tr("캘린더", "Calendar"),
            Placeholder = () => Tr("알림 찾기, 내일 9시 업로드", "Find a reminder, tomorrow 9am upload"),
            Context = () => Tr("캘린더", "Calendar"),
            Arrows = ("Left+Right+Up+Down", () => Tr("날짜", "Date")),
            Build = text =>
            {
                var list = Engine.CalendarView(text, calDay);
                month.Show(calDay, calDay, Engine.CalendarMarks(text, calDay));
                return list;
            },
            Live = true,
        },
        [Mode.Quicklinks] = new()
        {
            Chip = () => Tr("사이트 바로 가기", "Site Shortcuts"),
            Placeholder = () => Tr("바로 가기 찾기 또는 주소 입력", "Search shortcuts or enter a URL"),
            Context = () => Tr("사이트 바로 가기", "Site Shortcuts"),
            Build = Engine.QuicklinksView,
            Split = true,
            Live = true,
        },
        [Mode.Commands] = new()
        {
            Chip = () => Tr("사용자 명령", "Custom Commands"),
            Placeholder = () => Tr("명령 찾기", "Search commands"),
            Context = () => Tr("사용자 명령", "Custom Commands"),
            Build = Engine.CommandsView,
            Split = true,
            Live = true,
        },
        [Mode.Inbox] = new()
        {
            Chip = () => Tr("알림 센터", "Notification Center"),
            Placeholder = () => Tr("알림 찾기", "Search notifications"),
            Context = () => Tr($"알림 센터 ({NoticeLog.Current.Items.Count}개)", $"Notification Center ({NoticeLog.Current.Items.Count})"),
            Build = Engine.InboxView,
            Split = true,
            TwoLines = true,
            Live = true,
        },
        [Mode.Processes] = new()
        {
            Chip = () => Tr("앱 종료", "Quit Apps"),
            Placeholder = () => Tr("앱 찾기", "Search apps"),
            Context = () => Tr("앱 종료", "Quit Apps"),
            Build = Engine.ProcessesView,
            KeepScroll = true,
            Live = true,
        },
        [Mode.Ocr] = new()
        {
            Chip = () => Tr("화면 텍스트", "Screen Text"),
            Placeholder = () => Tr("추출한 텍스트로 할 작업 선택", "Choose an action for extracted text"),
            Context = () => host.LastOcr is { } lo ? Tr($"화면 텍스트, {lo.Lines.Count}줄, {lo.Language}", $"Screen text, {lo.Lines.Count} lines, {lo.Language}") : Tr("화면 텍스트", "Screen Text"),
            Build = _ => Engine.OcrView(),
            Split = true,
        },
        [Mode.Lens] = new()
        {
            Chip = () => "Bloom Lens",
            Placeholder = () => Tr("이 영역으로 할 일 찾기", "Search actions for this region"),
            Context = () => host.LastLens is { } ll ? $"Bloom Lens, {ll.Rect.Width}×{ll.Rect.Height}" : "Bloom Lens",
            Build = _ => Engine.LensView(),
            Split = true,
        },
        [Mode.Captures] = new()
        {
            Chip = () => Tr("최근 캡처", "Recent Captures"),
            Placeholder = () => Tr("캡처 찾기", "Search captures"),
            Context = () => "Bloom Lens",
            Build = CaptureList,
            Split = true,
            TwoLines = true,
        },
        [Mode.Timers] = new()
        {
            Chip = () => Tr("타이머", "Timer"),
            Placeholder = () => Engine.TimerExample,
            Context = () => Tr("타이머와 알림", "Timers and reminders"),
            FitsHeight = true,
            Build = Engine.TimersView,
            KeepScroll = true,
            Live = true,
        },
        [Mode.Color] = new()
        {
            Chip = () => Tr("컬러 피커", "Color Picker"),
            Placeholder = () => Tr("색 코드 입력, #ff5a8a", "Enter a color code, #ff5a8a"),
            Context = () => Tr($"컬러 피커, 최근 색 {ColorBook.Current.Recent.Count}개", $"Color picker, {ColorBook.Current.Recent.Count} recent colors"),
            Build = Engine.ColorView,
            Stage = true,
        },
        [Mode.Palette] = new()
        {
            Chip = () => Tr("컬러 팔레트", "Color Palette"),
            Placeholder = () => Tr("색 코드 찾기", "Search colors"),
            Context = () => host.Palette is { Colors.Count: > 0 } p ? p.Saved.Picked ? Tr($"컬러 팔레트, {p.Colors.Count}색, 화면에서 찍음", $"Color Palette, {p.Colors.Count} colors, picked from screen") : Tr($"컬러 팔레트, {p.Colors.Count}색 (PC 안에서 추출)", $"Color palette, {p.Colors.Count} colors (extracted locally)") : Tr("컬러 팔레트", "Color Palette"),
            Build = _ => Engine.PaletteView(),
            Arrows = ("Left+Right", () => Tr("색 고르기", "Select color")),
            KeepScroll = true, // a swatch picked draws the list again where it was
        },
        [Mode.Group] = new()
        {
            Chip = () => groupId is not null && Favorites.Group(groupId) is { } fg ? ClipText(fg.Title, 18) : Tr("폴더", "Folder"),
            Placeholder = () => Tr("폴더 안에서 찾기", "Search in folder"),
            Context = () => Tr("즐겨찾기 폴더", "Favorites folder"),
            Build = text => groupId is null ? new List<Section>() : Engine.GroupView(groupId, text),
            Live = true,
        },
        [Mode.Windows] = new()
        {
            Chip = () => Tr("창 전환", "Window Switcher"),
            Placeholder = () => Tr("창 제목이나 앱 이름", "Window title or app"),
            Context = () => Tr($"창 전환, 열린 창 {OpenWindows.Count}개", $"Switch windows, {OpenWindows.Count} open"),
            Build = Engine.WindowsView,
            Split = true,
            TwoLines = true,
            KeepScroll = true,
            Live = true,
        },
        [Mode.Emoji] = new()
        {
            Chip = () => Tr("이모지", "Emoji"),
            Placeholder = () => Tr("하트, 웃음, 화살표, 단위", "heart, smile, arrow, unit"),
            Context = () => Tr($"이모지와 기호 {Symbols.All.Count}개", $"{Symbols.All.Count} emoji and symbols"),
            Build = Engine.EmojiView,
            Split = true,
            WideList = true,
            BothWays = true,
        },
        [Mode.Recent] = new()
        {
            Chip = () => Tr("최근 파일", "Recent Files"),
            Placeholder = () => Tr("최근에 연 파일과 폴더 찾기", "Search recently opened files and folders"),
            Context = () => Tr("최근 파일 (Windows 최근 항목)", "Recent files (Windows recent items)"),
            Build = Engine.RecentView,
            Split = true,
        },
        [Mode.Layout] = new()
        {
            Chip = () => Tr("창 배치", "Window Layout"),
            Placeholder = () => Tr("왼쪽 절반, 1/3, 최대화, 다음 화면", "Left half, 1/3, Maximize, Next display"),
            Context = () => Tr("창 배치", "Window Layout"),
            Build = Engine.LayoutView,
            BothWays = true,
            KeepScroll = true,
            Live = true, // the window's program is read in the background
        },
        [Mode.Winget] = new()
        {
            Chip = () => Tr("앱 설치", "Install Apps"),
            Placeholder = () => Tr("설치할 앱 이름", "App name to install"),
            Context = () => Tr("앱 설치 (winget)", "Install apps (winget)"),
            Build = Engine.WingetView,
        },
        [Mode.System] = new()
        {
            Chip = () => Tr("시스템", "System"),
            Placeholder = () => Tr("볼륨 30, 음소거, 다크 모드, 블루투스", "Volume 30, mute, dark mode, Bluetooth"),
            Context = () => Tr("시스템", "System"),
            Arrows = ("Left+Right", () => Tr("작게, 크게", "Quieter, louder")),
            FitsHeight = true,
            Build = Engine.SystemView,
            KeepScroll = true,
            Live = true,
        },
        [Mode.Quick] = new()
        {
            Chip = () => Tr("AI 빠른 동작", "AI Quick Actions"),
            Placeholder = () => host.Quick.Result is not null || host.Quick.Busy
                ? Tr("결과로 할 작업 선택", "Choose an action for this result")
                : Tr("동작 선택, 또는 원하는 작업을 적고 Enter", "Choose an action, or type an instruction and press Enter"),
            Context = () => host.Quick.Source.Length > 0
                ? (host.Quick.FromSelection ? Tr($"AI 빠른 동작, 선택한 글 {host.Quick.Source.Length}자", $"AI actions, {host.Quick.Source.Length} selected chars") : Tr($"AI 빠른 동작, 복사한 글 {host.Quick.Source.Length}자", $"AI actions, {host.Quick.Source.Length} copied chars"))
                : Tr("AI 빠른 동작", "AI Quick Actions"),
            Build = Engine.QuickView,
            Split = true,
            Live = true,
        },
    };
}
