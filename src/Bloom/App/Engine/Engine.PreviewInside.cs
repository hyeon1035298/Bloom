using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// What is inside one of Bloom's own tools now, for the preview of its command: the notes, the latest clips, the timers
/// that run. The rows are the tool's own, so a click does what it does there. A tool with nothing in it, or whose
/// contents would have to be read first, says what it is for instead. Under that, what one can type for it, the keys that
/// start it from anywhere, or a step that gives it some.
internal sealed partial class Engine
{
    /// At most this many things of a tool: as many as stand over its keys in the launcher's own height.
    private const int InsideRows = 6, InsideNotes = 5;

    /// With more in it than this a tool shows no examples.
    private const int LittleInside = 2;

    private void CommandPreview(ResultPreview p, SysEntry command, ResultItem item)
    {
        string? about = CommandAbout.Of(command.Id);
        Inside(p, command.Id);
        int inside = p.Cards.Count + p.Inside.Sum(s => s.Items.Count);
        if (about is not null)
        {
            if (inside > 0) p.About = about;
            else (p.About, p.Words) = (null, about); // room for the sentence whole, and nothing said twice
        }
        if (inside <= LittleInside && ExamplesOf(command.Id) is { } kind && Expressions.On().Find(k => k.Id == kind) is { } examples)
            Put(p, Tr("입력 예", "Examples"), Examples(examples));
        if (command.Id == "cmd:record" && !Demo.On) p.Coming = () => Task.Run(() => FolderLook.Of(Paths.ScreenRecordings, InsideRows) is { } kept ? Latest(kept, Tr("최근 녹화", "Recent Recordings")) : null);
        p.FactsLast = true;
        bool ends = command.Id is "cmd:restart" or "cmd:shutdown";
        if (ends) p.Fact(Tr("켜진 시간", "Uptime"), Timers.DurationText(TimeSpan.FromMilliseconds(Environment.TickCount64)));
        if (KeysOf(command.Id) is { } keys) p.Fact(Tr("단축키", "Shortcut"), Hotkeys.Label(keys));
        else if (!ends && command.Id != "cmd:quit") p.Steps = ItemKeyActions(item).Take(1).ToList();
    }

    /// The keys that start one of Bloom's commands from anywhere: those given to it alone, else those 설정 has for its
    /// tool. Null: it has none, or another app holds them.
    private string? KeysOf(string command)
    {
        var s = Settings.Current;
        var (name, keys) = ItemKeys.For(command) is { } own ? ("item:" + command, own) : command switch
        {
            "cmd:clipboard" => ("clipboard", s.ClipHistory ? s.ClipHotkey : "off"),
            "cmd:color" => ("color", s.ColorHotkey),
            "cmd:lens" => ("lens", s.LensHotkey),
            "cmd:capture" => ("capture", s.CaptureHotkey),
            "cmd:record" => ("record", s.RecordHotkey),
            "cmd:windows" => ("windows", s.WindowsHotkey),
            "cmd:emoji" => ("emoji", s.EmojiHotkey),
            "cmd:quick" => ("quick", s.QuickHotkey),
            "cmd:ai" => ("chat", s.ChatHotkey),
            "cmd:board" => ("board", s.BoardHotkey),
            _ => ("", "off"),
        };
        return keys == "off" || host.Shortcuts?.Status(name) == "taken" ? null : keys;
    }

    private void Inside(ResultPreview p, string command)
    {
        switch (command)
        {
            case "cmd:notes":
                var latest = Latest(Notes.Current.Items, InsideNotes, out int notes);
                foreach (var n in latest)
                    p.Cards.Add(new PreviewCard(NoteItem(n, ToolUi.Ago(n.UpdatedAt)), NoteBody(n)));
                p.CardsTitle = Tr($"메모 {notes}개", $"{notes} notes");
                break;
            case "cmd:clipboard" when Settings.Current.ClipHistory: // not recorded, it is not read before its view asks (ClipboardHistory)
                Put(p, Tr("최근 복사", "Recently copied"), host.Clipboard.Items.OrderByDescending(c => c.Copied).Take(InsideRows).Select(FromClip));
                break;
            case "cmd:timer" or "cmd:calendar":
                Put(p, Tr("진행 중", "In progress"), Timers.Waiting.Take(InsideRows).Select(TimerItem));
                break;
            case "cmd:quicklinks":
                Put(p, Tr($"바로 가기 {Quicklinks.Current.Items.Count}개", $"{Quicklinks.Current.Items.Count} shortcuts"), Quicklinks.Current.Items.Take(InsideRows).Select(l => FromQuicklink(l, null)));
                break;
            case "cmd:commands":
                Put(p, Tr($"명령 {UserCommands.Current.Items.Count}개", $"{UserCommands.Current.Items.Count} commands"), UserCommands.Current.Items.Take(InsideRows).Select(c => FromCommand(c, null)));
                break;
            case "cmd:ai" or "cmd:threads":
                Put(p, Tr("최근 대화", "Recent chats"), Threads("").SelectMany(s => s.Items).Where(i => i.Id != "thread:new").Take(InsideRows));
                break;
            case "cmd:windows":
                var windows = OpenWindows.List();
                Put(p, Tr($"열린 창 {windows.Count}개", $"{windows.Count} open windows"), windows.Take(InsideRows).Select(FromWindow));
                break;
            case "cmd:recent":
                Put(p, Tr("최근에 연 항목", "Recently Opened"), RecentFiles.List(InsideRows).Select(FromRecent));
                break;
            case "cmd:inbox":
                Put(p, Tr("승인 대기", "Awaiting approval"), NoticeLog.Waiting.Take(InsideRows).Select(e => FromWaiting(e, OpenWaiting)));
                Put(p, Tr("기록", "History"), NoticeLog.Current.Items.Take(InsideRows).Select(FromNotice));
                break;
            case "cmd:color":
                Put(p, Tr("최근 색", "Recent Colors"), ColorBook.Current.Recent.Take(InsideRows).Select(h => (h, c: ColorBook.Parse(h))).Where(x => x.c is not null).Select(x => FromColor(x.c!.Value, "recent:" + x.h)));
                break;
            case "cmd:layout":
                var target = LayoutTarget();
                Put(p, Tr("배치", "Layouts"), WindowLayout.All.Take(InsideRows).Select(l => LayoutItem(l, target)));
                break;
            case "cmd:processes":
                // only what a look at the programs left here: measuring them takes a while
                Put(p, Tr("메모리를 많이 쓰는 프로그램", "Using the most memory"), host.Processes.Groups.OrderByDescending(g => g.Memory).Take(InsideRows).Select(FromProc));
                break;
            case "cmd:lab":
                // the start of each kind alone: the past experiments are read from the disk
                Put(p, Tr("새 작업", "New job"), LabBlock(new HomeWidget { Key = "lab" }, preparing: true).Items);
                break;
            case "cmd:tools":
                Put(p, Tr("도구", "Tools"), ToolDock.Kinds.Where(k => Features.On(k.key == "player" ? "player" : "notes")).Select(ToolItem));
                break;
        }
    }

    private static void Put(ResultPreview p, string title, IEnumerable<ResultItem> items)
    {
        var s = new Section(title);
        s.Items.AddRange(items);
        if (s.Items.Count > 0) p.Inside.Add(s);
    }

    private ResultItem ToolItem((string key, string name, char glyph) tool) => new()
    {
        Id = "tool:" + tool.key,
        Kind = ItemKind.Command,
        Title = tool.name,
        Icon = IconSpec.Of(tool.glyph),
        StayOpen = true,
        Run = () => host.Tools.Open(tool.key),
    };

    /// A note's text under its title, its empty lines left out.
    private static string NoteBody(Note n) => string.Join('\n', n.Body);
}
