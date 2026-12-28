using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Bloom.Ai;

/// What a session that waits for a yes wants to do, in one line for its card ("npm run build 실행", "settings.css 수정"):
/// from the call its record holds, which is only shown, never logged. Null when the record doesn't tell.
internal static class WaitWords
{
    /// A command or an address longer than this ends in an ellipsis; the card cuts it again at its own edge.
    private const int Most = 120;

    private static readonly string[] Shells = ["bash", "sh", "zsh", "powershell", "pwsh", "cmd"];
    private static readonly string[] ShellFlags = ["-lc", "-c", "-Command", "/c"];

    /// A Claude Code call: a command, a file, a page, a search, else the tool's own name.
    public static string? OfClaude(string tool, JsonElement input) => tool switch
    {
        "Bash" or "PowerShell" => Command(Str(input, "command")),
        "Edit" or "MultiEdit" or "Write" => Files([Str(input, "file_path")]),
        "NotebookEdit" => Files([Str(input, "notebook_path")]),
        "Read" => Name(Str(input, "file_path")) is { } file ? Tr($"{file} 읽기", $"Read {file}") : null,
        "WebFetch" => Line(Str(input, "url")) is { } page ? Tr($"{page} 열기", $"Open {page}") : null,
        "WebSearch" => Line(Str(input, "query")) is { } words ? Tr($"{words} 검색", $"Search for {words}") : null,
        "AskUserQuestion" => Question,
        "ExitPlanMode" => Tr("계획 승인", "Approve the plan"),
        "Task" or "Agent" => null, // what waits is a call of the subagent's, which this record doesn't hold
        _ when tool.StartsWith("mcp__", StringComparison.Ordinal) && tool.Split("__") is { Length: >= 3 } p => Used($"{p[1]} {string.Join("__", p[2..])}"),
        _ => Used(tool),
    };

    /// A Codex request event (`payload` of the log line): the command, the files of a patch, a question, a server's words.
    public static string? OfCodex(string kind, JsonElement payload) => kind switch
    {
        "exec_approval_request" => Command(CodexCommand(payload)),
        "apply_patch_approval_request" => payload.TryGetProperty("changes", out var changes) && changes.ValueKind == JsonValueKind.Object
            ? Files(changes.EnumerateObject().Select(x => (string?)x.Name).ToList()) : null,
        "request_user_input" => Question,
        "elicitation_request" => Line(Str(payload, "message") ?? (payload.TryGetProperty("request", out var asked) ? Str(asked, "message") : null)),
        _ => null,
    };

    private static string Question => Tr("질문", "Question");

    private static string? Used(string tool) => Line(tool) is { } name ? Tr($"{name} 사용", $"Use {name}") : null;

    private static string? Command(string? command) => Line(command) is { } line ? Tr($"{line} 실행", $"Run {line}") : null;

    /// The files a change is for: the first by name, the others counted.
    private static string? Files(List<string?> paths) => Name(paths.FirstOrDefault()) is not { } file ? null
        : paths.Count == 1 ? Tr($"{file} 수정", $"Edit {file}")
        : Tr($"{file} 외 {paths.Count - 1}개 수정", $"Edit {file} and {paths.Count - 1} more");

    /// Codex gives a command as its words; the shell it is handed to is left out.
    private static string? CodexCommand(JsonElement payload)
    {
        if (!payload.TryGetProperty("command", out var c)) return null;
        if (c.ValueKind == JsonValueKind.String) return c.GetString();
        if (c.ValueKind != JsonValueKind.Array) return null;
        var words = c.EnumerateArray().Where(w => w.ValueKind == JsonValueKind.String).Select(w => w.GetString()!).ToList();
        if (words.Count > 2 && Shells.Contains(Path.GetFileNameWithoutExtension(words[0]), StringComparer.OrdinalIgnoreCase))
        {
            int flag = words.FindIndex(w => ShellFlags.Contains(w, StringComparer.OrdinalIgnoreCase));
            if (flag > 0 && flag < words.Count - 1) words.RemoveRange(0, flag + 1);
        }
        return string.Join(' ', words);
    }

    private static string? Name(string? path) => string.IsNullOrWhiteSpace(path) ? null : Line(Path.GetFileName(path.TrimEnd('/', '\\')) is { Length: > 0 } name ? name : path);

    /// On one line with nothing hidden in it (ToolText).
    private static string? Line(string? text) => string.IsNullOrWhiteSpace(text) ? null : ToolText.Line(text.Trim(), Most);

    private static string? Str(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
