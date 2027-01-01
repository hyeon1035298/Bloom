using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// 내 명령: scripts, snippets and chains as results, their view and the form that makes and edits them. Host.Mine runs them.
internal sealed partial class Engine
{
    private static readonly string[] KindsOrder = { "ai", "script", "snippet", "chain" };

    private static string KindName(string kind) => kind switch
    {
        "snippet" => Tr("상용구", "Snippets"), // the clipboard view's 상용구 tab is the same list
        "chain" => Tr("묶음", "Batch"),
        "ai" => Tr("AI 명령", "AI Command"),
        _ => Tr("스크립트", "Script"),
    };

    private static char KindGlyph(string kind) => kind switch
    {
        "snippet" => G.Paste,
        "chain" => G.Bolt,
        "ai" => G.Sparkle,
        _ => G.Code,
    };

    /// Runs a command from its row; a value it can't pass on safely becomes Host.RunMine's notice that says which
    /// character to remove, and nothing runs.
    private void RunMine(UserCommand c, string input, bool? show = null, bool admin = false) => host.RunMine(c, input, show, admin);

    public ResultItem FromCommand(UserCommand c, string? input)
    {
        string id = "my:" + c.Id;
        bool needsInput = c.TakesInput && string.IsNullOrWhiteSpace(input);
        bool running = host.IsRunning(c);
        string kind = KindName(c.Kind);
        string? schedule = CommandSchedule(c);
        var item = new ResultItem
        {
            Id = id,
            Kind = ItemKind.Command,
            Title = input is { Length: > 0 } && !needsInput ? $"{c.Name} “{input.Trim()}”" : c.Name,
            Subtitle = running ? Join(kind, Tr("실행 중", "Running")) : schedule is null ? kind : Join(kind, schedule),
            Keyword = c.Keyword,
            Icon = IconSpec.Of(KindGlyph(c.Kind), running),
            Data = c,
            PrimaryLabel = needsInput ? Tr("입력 넣기", "Provide input") : c.Kind switch { "snippet" => Tr("붙여넣기", "Paste"), "chain" => Tr("차례로 실행", "Run in sequence"), _ => Tr("실행", "Run") },
            StayOpen = needsInput,
        };
        item.Run = needsInput
            ? () => host.OpenView(Mode.Root, (c.Keyword is { Length: > 0 } kw ? kw : c.Name) + " ")
            : () =>
            {
                Usage.Touch(id);
                RunMine(c, input ?? "");
            };
        item.MoreActions = () =>
        {
            var list = new List<ActionItem>();
            if (!needsInput && c.Kind == "script")
            {
                list.Add(new ActionItem { Title = c.ShowWindow ? Tr("창 없이 실행", "Run without window") : Tr("창에서 실행", "Run in window"), Keys = "Ctrl+Enter", Glyph = c.ShowWindow ? G.Bell : G.NewWindow, Run = () => RunMine(c, input ?? "", show: !c.ShowWindow) });
                list.Add(new ActionItem { Title = Tr("관리자 권한으로 실행", "Run as administrator"), SideLabel = Tr("관리자로 실행", "Run as admin"), Keys = "Ctrl+Shift+Enter", Glyph = G.Shield, Run = () => RunMine(c, input ?? "", admin: true) });
            }
            if (running) list.Insert(0, new ActionItem { Title = Tr("중지", "Stop"), Glyph = G.Stop, StayOpen = true, Run = () => host.StopMine(c) });
            if (host.LastOutput(c) is { Length: > 0 } output) list.Add(new ActionItem { Title = Tr("마지막 출력 복사", "Copy last output"), Glyph = G.Copy, Run = () => Launch.Copy(output) });
            if (!needsInput && c.Kind == "snippet") list.Add(new ActionItem { Title = Tr("복사만 하기", "Copy only"), Keys = "Ctrl+Enter", Glyph = G.Copy, Run = () => host.CopySnippet(c, input ?? "") });
            if (c.IsAi) list.AddRange(AiCommandActions(c));
            if (c.Kind == "script")
                list.Add(new ActionItem
                {
                    Title = Tr("항상 창에서 실행", "Always run in window"),
                    Glyph = G.NewWindow,
                    On = c.ShowWindow,
                    Group = ActionGroup.Item,
                    StayOpen = true,
                    Run = () =>
                    {
                        c.ShowWindow = !c.ShowWindow;
                        UserCommands.Upsert(c);
                        host.Window.ShowToast(c.ShowWindow ? Tr("창에서 실행", "Run in window") : Tr("창 없이 실행하고 결과는 알림으로 표시합니다", "Run without a window and show output as a notification"));
                    },
                });
            list.Add(new ActionItem { Title = EditTitle(c.Kind), Glyph = G.Pen, Group = ActionGroup.Item, StayOpen = true, Run = () => host.Window.StartForm(CommandForm(c.Kind, c, null)) });
            list.Add(new ActionItem
            {
                Title = c.Kind == "snippet" ? Tr("상용구 삭제", "Delete snippet") : Tr("명령 삭제", "Delete command"),
                Glyph = G.Delete,
                Danger = true,
                StayOpen = true,
                Run = () => host.Window.Confirm(Tr($"‘{c.Name}’ 명령을 삭제합니다", $"Delete command ‘{c.Name}’?"),
                    c.Kind == "script" && Path.IsPathFullyQualified(c.Body.TrimStart('"')) && (PathInput.IsNetwork(c.Body.TrimStart('"')) || UserCommands.SplitFile(c.Body).file is not null)
                        ? Tr("스크립트 파일은 그대로 남습니다.", "The script file stays.") : null, new ActionItem
                        {
                            Title = Tr("삭제", "Delete"),
                            Glyph = G.Delete,
                            Danger = true,
                            StayOpen = true,
                            Run = () =>
                            {
                                UserCommands.Remove(c);
                                host.Window.Refresh(false);
                            },
                        }),
            });
            return list;
        };
        return item;
    }

    /// "bk D:\사진" in the root list: the command with the input, above everything else.
    private Section? TypedCommand(string text)
    {
        if (UserCommands.Typed(text) is not { } t) return null;
        var s = new Section(Tr("사용자 명령", "Custom Commands"));
        s.Items.Add(FromCommand(t.command, t.input));
        return s;
    }

    public List<Section> CommandsView(string text)
    {
        var q = new Query(text);
        string title = Tr("새 명령", "New command");
        void Create(FrameworkElement? near) => host.Window.Choose(title, KindsOrder.Select(k => new ActionItem
        {
            Title = KindName(k),
            Glyph = k == "ai" ? G.Chat : KindGlyph(k), // the menu uses the icon font, not the row's drawn sparkle
            StayOpen = true,
            Run = () => host.Window.StartForm(CommandForm(k, null, null)),
        }).ToList(), near);

        var mine = new Section(Tr("사용자 명령", "Custom Commands"));
        foreach (var c in UserCommands.Current.Items)
        {
            if (!q.IsEmpty && Matcher.Score(q, c.Match) <= 0) continue;
            var item = FromCommand(c, null);
            item.Detail = () => CommandDetail(c, item.Id);
            item.Steps = () => item.MoreActions!().Where(a => a.Keys == "Ctrl+Enter" || a.Title == EditTitle(c.Kind)).ToList();
            mine.Items.Add(item);
        }
        if (mine.Items.Count == 0)
            mine.Empty = new(G.Bolt, q.IsEmpty ? Tr("만든 명령 없음", "No commands yet") : Tr($"‘{text.Trim()}’ 명령 없음", $"No commands match ‘{text.Trim()}’"),
                q.IsEmpty ? Tr("스크립트, 상용구, 묶음, AI 지시를 이름이나 단축어로 실행합니다.", "Run scripts, snippets, batches and AI prompts by name or keyword.") : null,
                Steps: [new() { Title = title, StayOpen = true, Run = () => Create(null) }]);
        else
        {
            mine.Note = Tr($"{mine.Items.Count}개", $"{mine.Items.Count}");
            mine.Choice = () => NewButton(title, Create);
        }
        return [mine];
    }

    private static FrameworkElement NewButton(string title, Action<FrameworkElement?> create)
    {
        FrameworkElement? button = null;
        button = Section2.Adder(title, title, () => create(button));
        if (button is InvokeBorder hit) hit.TakeKeyboard();
        return button;
    }

    private static string? CommandSchedule(UserCommand c) =>
        c.Every is { } every ? AiSchedule.Name(every) + (c.Paused ? Tr(" (멈춤)", " (Paused)") : "") : null;

    private static (string token, string label)[] ChangingParts(bool snippet) =>
    [
        ("{date}", Tr("날짜", "Date")), ("{time}", Tr("시간", "Time")),
        ("{clipboard}", Tr("복사한 내용", "Copied text")), ("{input}", Tr("입력", "Input")),
        .. (snippet ? [("{selection}", Tr("선택한 글", "Selected text")), ("{cursor}", Tr("커서 자리", "Cursor position")), ("{date:yyyyMMdd}", Tr("날짜 8자리", "8-digit date"))] : Array.Empty<(string, string)>()),
    ];

    /// A look at a snippet never brings a private copy or the selected text into the launcher.
    private static string SnippetExample(string body)
    {
        var line = UserCommands.Snippet(body, Tr("입력", "Input"), () => Tr("복사한 내용", "Copied text"), Tr("선택한 글", "Selected text"));
        if (!body.Contains("{cursor}", StringComparison.OrdinalIgnoreCase)) return line.Text;
        int[] starts = System.Globalization.StringInfo.ParseCombiningCharacters(line.Text);
        return line.Text.Insert(line.Left == 0 ? line.Text.Length : starts[^line.Left], "│");
    }

    private Detail CommandDetail(UserCommand c, string id)
    {
        var parts = ChangingParts(c.Kind == "snippet").Where(p => (!c.IsAi || p.token != "{clipboard}") && c.Body.Contains(p.token, StringComparison.OrdinalIgnoreCase));
        var d = new Detail
        {
            About = KindName(c.Kind),
            Text = c.Kind switch
            {
                "snippet" => SnippetExample(c.Body),
                "ai" => UserCommands.SnippetText(c.Body),
                _ => c.Body,
            },
            Code = c.Kind == "script",
        };
        d.Add(Tr("단축어", "Keyword"), c.Keyword)
            .Add(Tr("바뀌는 부분", "Changing parts"), string.Join(", ", parts.Select(p => p.label)));
        if (c.IsAi) d.Add(Tr("입력", "Input"), AiInput.Name(c.Input));
        return d.Add(Tr("예약", "Schedule"), CommandSchedule(c))
            .Add(Tr("마지막 출력", "Last output"), host.LastOutput(c) is { Length: > 0 } output ? Cut(output) : null)
            .Add(Tr("마지막 사용", "Last used"), LastUsed(id, brief: true));
    }

    /// What a chain step runs: a command typed with its input, else the first answer the root search gives the line
    /// in the default section order, whatever order 설정 sets for the launcher (not the AI / web / file fallbacks, not a
    /// view that waits for more). `depth` stops chains inside chains; `secret`: the step's words stay out of clipboard
    /// histories, and so does a text a command makes of them.
    public Func<Task>? StepAction(string step, int depth, bool secret = false) => Step(step, depth, secret).run;

    /// What the step would run, by its result's title ("메모장", "볼륨 30%").
    public string? StepTitle(string step) => Step(step, 0).title;

    private (Func<Task>? run, string? title) Step(string step, int depth, bool secret = false)
    {
        if (UserCommands.Typed(step) is { } typed) return (() => host.RunMineAsync(typed.command, typed.input, depth: depth + 1, secretInput: secret), typed.command.Name);
        foreach (var s in Root(step, ordered: false, lookup: true, secret: secret))
        {
            if (s.Fallback) continue;
            foreach (var item in s.Items)
            {
                if (item.Run is not { } run || item.StayOpen) continue;
                if (item.Data is UserCommand c) return (() => host.RunMineAsync(c, "", depth: depth + 1), c.Name);
                return (() => { run(); return Task.CompletedTask; }, item.Title);
            }
        }
        return (null, null);
    }

    /// New (or changed) command: what it does, its name and the keyword it can take input with.
    public FormSpec CommandForm(string kind, UserCommand? edit, string? body)
    {
        // started from the clipboard view (its 상용구 tab, the history's 상용구로 저장) it goes back there
        var back = host.Window.Mode == Mode.Clipboard ? Mode.Clipboard : Mode.Commands;
        var f = new FormSpec { Title = edit is null ? NewTitle(kind) : EditTitle(kind), Back = back };
        // The preview uses the exact matches the check found, without searching again for each step.
        string? checkedBatch = null;
        string batchPreview = "";
        (f.PreviewTitle, f.Preview) = kind switch
        {
            "snippet" => (Tr("붙여넣을 모습", "What will be pasted"), (Func<string, string>)SnippetExample),
            "chain" => (Tr("실행 순서", "Run order"), text => text == checkedBatch ? batchPreview : BatchExample(UserCommands.Steps(text), out _)),
            "ai" => (Tr("프롬프트", "Prompt"), UserCommands.SnippetText),
            _ => (Tr("실행할 것", "Target"), text => text),
        };
        f.Code = kind == "script";
        f.Fields.Add(kind switch
        {
            "ai" => new FormField
            {
                Label = Tr("프롬프트", "Prompt"),
                Hint = Tr("핵심 3줄로 요약 >> 영어로 번역", "Summarize in 3 lines >> Translate to English"),
                Lines = 5,
                Value = edit?.Body ?? body ?? "",
                Check = v => AiCommandRun.Split(v).Count > 0 ? (string.Join(" " + AiCommandRun.StepMark + " ", AiCommandRun.Split(v)), null) : (null, Tr("AI에게 시킬 일을 입력하세요", "Enter instructions for AI")),
            },
            "snippet" => new FormField
            {
                Label = Tr("내용", "Content"),
                Hint = Tr("붙여넣을 글", "Text to paste"),
                Lines = 5,
                Inserts = ChangingParts(snippet: true),
                Value = edit?.Body ?? body ?? "",
                Check = v => v.Length > 0 ? (v, null) : (null, Tr("붙여넣을 글을 입력하세요", "Enter text to paste")),
            },
            "chain" => new FormField
            {
                Label = Tr("단계", "Steps"),
                Hint = Tr("메모장 ; 기다리기 2초 ; yt lofi", "Notepad ; wait 2s ; yt lofi"),
                Value = edit?.Body ?? body ?? "",
                Check = v =>
                {
                    var steps = UserCommands.Steps(v);
                    batchPreview = BatchExample(steps, out var missing);
                    checkedBatch = v;
                    if (steps.Count == 0) return (null, Tr("단계를 하나 이상 입력하세요", "Enter at least one step"));
                    return missing.Count == 0 ? (string.Join(" ; ", steps), null)
                        : (null, Tr($"‘{string.Join(", ", missing)}’ 실행 항목이 없습니다. 앱 이름이나 명령을 확인하세요", $"No runnable item for '{string.Join(", ", missing)}'. Check the app name or command"));
                },
            },
            _ => new FormField
            {
                Label = Tr("실행할 것", "Target"),
                Hint = Tr("파일 경로나 PowerShell 한 줄, 입력 자리는 {input}", "File path or PowerShell command with {input} for input"),
                Value = edit?.Body ?? body ?? "",
                Check = v =>
                {
                    string line = v.Trim();
                    if (line.Length == 0) return (null, Tr("실행할 파일이나 명령을 입력하세요", "Enter a file or command to run"));
                    // a line that starts with a path must start with a file that is there (C:\…, "C:\…", \\server\…)
                    string head = line.TrimStart('"');
                    bool path = head.Length > 2 && (head[1] == ':' && head[2] == '\\' || head.StartsWith(@"\\", StringComparison.Ordinal));
                    if (path && UserCommands.SplitFile(UserCommands.Expand(line, "").Trim()).file is null) return (null, Tr("파일이 없습니다. 경로를 확인하세요.", "File not found. Check the path."));
                    return (line, null);
                },
            },
        });
        f.Fields.Add(new FormField
        {
            Label = Tr("이름", "Name"),
            Hint = Tr("검색에 사용할 이름", "Name used for searching"),
            Value = edit?.Name ?? "",
            Check = v => v.Trim().Length > 0 ? (v.Trim(), null) : (null, Tr("이름을 입력하세요", "Enter a name")),
        });
        bool KeywordRequired() => kind != "ai" && f[0].Contains("{input}", StringComparison.OrdinalIgnoreCase);
        f.Fields.Add(new FormField
        {
            Label = Tr("단축어", "Keyword"),
            Hint = Tr("예) bk", "e.g. bk"),
            Value = edit?.Keyword ?? "",
            KeywordRequired = KeywordRequired,
            Check = v =>
            {
                string k = v.Trim().ToLowerInvariant();
                if (k.Length == 0) return KeywordRequired() ? (null, Tr("{input}을 사용하려면 단축어를 입력하세요", "Enter a keyword to use {input}")) : ("", null);
                if (k.Contains(' ')) return (null, Tr("공백 없는 단축어를 입력하세요", "Enter a keyword without spaces"));
                if (!UserCommands.KeywordFree(k, edit?.Id)) return (null, Tr($"‘{k}’ 단축어가 이미 사용 중입니다. 다른 단축어를 입력하세요", $"Keyword '{k}' is already in use. Enter a different keyword"));
                return (k, null);
            },
        });
        if (kind == "ai") AddAiFields(f, edit);
        f.Prepare = (form, step) =>
        {
            var field = form.Fields[step];
            if (field.Value.Length > 0) return;
            if (step == 1) field.Value = SuggestCommandName(kind, form[0]);
        };
        f.Done = form =>
        {
            var c = edit is null ? UserCommands.New(kind, form[1], form[0], form[2].Length > 0 ? form[2] : null)
                : new UserCommand { Id = edit.Id, Kind = edit.Kind, Name = form[1], Body = form[0], Keyword = form[2].Length > 0 ? form[2] : null, ShowWindow = edit.ShowWindow, Thread = edit.Thread };
            if (kind == "ai") SetAiFields(c, edit, form[3], form[4]);
            UserCommands.Upsert(c);
            host.Window.Go(form.Back);
            host.Window.ShowToast(edit is null ? Tr($"‘{c.Name}’ 명령 추가 완료", $"Added command '{c.Name}'") : Tr("명령 저장 완료", "Command saved"));
        };
        return f;
    }

    private string BatchExample(IReadOnlyList<string> steps, out List<string> missing)
    {
        missing = [];
        var lines = new string[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            string step = steps[i];
            string? title = UserCommands.Wait(step) is not null || step.Contains("{input}", StringComparison.OrdinalIgnoreCase)
                ? step : StepTitle(step);
            if (title is null) missing.Add(step);
            lines[i] = title == step ? $"{i + 1}. {step}" : $"{i + 1}. {step} → {title ?? Tr("실행할 항목이 없습니다", "No runnable item")}";
        }
        return string.Join("\n", lines);
    }

    private static string EditTitle(string kind) => kind == "snippet" ? Tr("상용구 편집", "Edit snippet") : Tr("명령 편집", "Edit command");

    /// A name to start from: the script's file name, the chain's first step, the snippet's first words.
    private static string SuggestCommandName(string kind, string body)
    {
        string s = kind switch
        {
            "chain" => UserCommands.Steps(body).FirstOrDefault() ?? "",
            "ai" => UserCommands.SnippetText(AiCommandRun.Split(body).FirstOrDefault() ?? "").Split('\n')[0],
            "snippet" => UserCommands.SnippetText(body).Split('\n')[0],
            _ => UserCommands.SplitFile(body.Trim()).file is { } file ? Path.GetFileNameWithoutExtension(file) : body.Trim().Split(' ')[0],
        };
        return s.Length > 24 ? s[..24].Trim() : s.Trim();
    }
}
