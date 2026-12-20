using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// T3Chats: a Bloom conversation handed over to a new T3 thread. The thread starts with the whole conversation as
/// plain text (who said what, in order, the files by their full paths) and the user's words after it; it runs where
/// and on what the user picked, at full access like any thread Bloom makes, and opens as the window's T3 chat.
internal sealed partial class T3Chats
{
    /// The longest message t3_thread_send and t3_thread_launch take (their `message` maxLength).
    internal const int MaxMessage = 120_000;

    /// A Bloom conversation into a new T3 thread in project `projectId` (null: a new scratch folder) on `modelId` (a T3
    /// model id; HandoffModel picks one), with `extra` (the user's words) after it, titled as the conversation. The chat
    /// of the new thread (shown at once, followed from then on, as Draft's after its first send), and the thread's id,
    /// or why there is none (Launch's; view-only on an Antigravity model). Never on Bloom's own threads list.
    public async Task<(ChatThread Chat, string? ThreadId, string Why)> Handoff(ChatThread bloomThread, string? projectId, string modelId, string extra, JsonArray? options = null)
    {
        var t = new ChatThread
        {
            Id = "t3:new:" + Guid.NewGuid().ToString("N")[..12],
            Title = HandoffTitle(bloomThread),
            Model = modelId,
            T3 = new T3Ref { ProjectId = projectId, Scratch = projectId is null, Options = options },
        };
        if (shutdown) return (t, null, "shutdown");
        if (Barred(t)) return (t, null, T3Agent.ViewOnly);
        var (id, why) = await Launch(t, HandoffText(bloomThread, extra, MaxMessage), t.Title);
        return (t, id, why);
    }

    /// The new thread's title: the conversation's own, else after the words of its first message.
    internal static string HandoffTitle(ChatThread bloomThread) =>
        bloomThread.Title.Trim() is { Length: > 0 } title ? title : TitleOf(bloomThread.Messages.FirstOrDefault(m => m.Role == "user")?.Text ?? "");

    /// The conversation `bloomThread` as plain text for a model to read on from: a line saying where it comes from, each
    /// message in order under who said it with the files it carried by their full paths (an error or an empty message
    /// left out), then `extra`. Longer than `maxChars`: the earliest messages go first, a line at the top saying how
    /// many; the newest one is cut from its front only when it alone is too long, and `extra` only when it alone is.
    internal static string HandoffText(ChatThread bloomThread, string extra, int maxChars)
    {
        string head = Tr("Bloom AI 채팅에서 나눈 대화입니다. 이 대화를 이어서 진행해 주세요.", "This is a conversation from Bloom's AI chat. Please continue from it.");
        var blocks = bloomThread.Messages.Select(Block).OfType<string>().ToList();
        string ask = extra.Trim();
        string tail = ask.Length > 0 ? Gap + Tr("[이어서 할 일]", "[Next]") + "\n" + ask : "";
        // the words asked never push the conversation out entirely: past half the room they are cut at their end
        if (tail.Length > maxChars / 2 && blocks.Count > 0) tail = Cut(tail, maxChars / 2, fromFront: false);

        string Notice(int left) => Tr($"(앞의 메시지 {left}개는 길이 제한으로 생략했습니다)", $"({left} earlier messages were left out to fit the length limit)") + Gap;
        int kept = blocks.Count, used = head.Length + tail.Length + blocks.Sum(b => Gap.Length + b.Length);
        if (used > maxChars)
        {
            // newest first, as many as fit beside the notice of those left out
            kept = 0;
            used = head.Length + tail.Length + Notice(blocks.Count).Length;
            for (int i = blocks.Count - 1; i >= 0 && used + Gap.Length + blocks[i].Length <= maxChars; i--)
            {
                used += Gap.Length + blocks[i].Length;
                kept++;
            }
        }
        bool part = kept == 0 && blocks.Count > 0; // the newest alone is longer than the room: its end goes, which the next turn answers
        var text = new StringBuilder();
        int left = blocks.Count - kept - (part ? 1 : 0);
        if (left > 0) text.Append(Notice(left));
        text.Append(head);
        if (part)
        {
            int room = maxChars - text.Length - Gap.Length - 1 - tail.Length; // 1: the ellipsis
            if (room > 0) text.Append(Gap).Append(Ellipsis).Append(Cut(blocks[^1], room, fromFront: true));
        }
        foreach (string block in blocks.Skip(blocks.Count - kept)) text.Append(Gap).Append(block);
        text.Append(tail);
        return text.Length <= maxChars ? text.ToString() : Cut(text.ToString(), maxChars, fromFront: false);
    }

    private const string Gap = "\n\n";
    private const char Ellipsis = '…';

    /// One message as the hand-off writes it; null for one with nothing to hand over.
    private static string? Block(ChatMessage m)
    {
        if (m.Error) return null;
        var files = new List<string>(m.Files ?? []);
        if (m.Image is { Length: > 0 } image) files.Add(image);
        string text = m.Text.Trim();
        if (text.Length == 0 && files.Count == 0) return null;
        bool user = m.Role == "user";
        var b = new StringBuilder(user ? Tr("[사용자]", "[User]") : "[AI]");
        if (text.Length > 0) b.Append('\n').Append(text);
        if (files.Count > 0)
        {
            b.Append('\n').Append(user ? Tr("[첨부한 파일]", "[Attached files]") : Tr("[AI가 만든 파일]", "[Files the AI made]"));
            foreach (string f in files) b.Append("\n- ").Append(f);
        }
        return b.ToString();
    }

    /// `s` cut to `max` characters, keeping its end (`fromFront`) or its start, never half a surrogate pair.
    private static string Cut(string s, int max, bool fromFront)
    {
        if (s.Length <= max) return s;
        if (max <= 0) return "";
        if (fromFront)
        {
            int start = s.Length - max;
            if (char.IsLowSurrogate(s[start])) start++;
            return s[start..];
        }
        int end = max;
        if (char.IsHighSurrogate(s[end - 1])) end--;
        return s[..end];
    }

    /// The family of a Claude model of Bloom's: the listed model's ("default" → "opus", "claude-fable-5-2[1m]" → "fable"),
    /// else an alias itself; "" when it names none.
    private static string ClaudeFamily(string model) => ClaudeCatalog.Find(model) is { Family.Length: > 0 } listed ? listed.Family
        : Array.IndexOf(ClaudeCatalog.Aliases, model) >= 0 ? model
        : model.StartsWith(ClaudeModel.Prefix, StringComparison.Ordinal) ? model[ClaudeModel.Prefix.Length..].Split('-')[0] : "";

    /// The T3 model a Bloom conversation on `bloomModel` goes on: a Claude chat (opus, fable, …: its model's family) on the
    /// newest Claude model of that name T3 has (`claude-opus-…`, T3's own claudeAgent instance first), a ChatGPT chat
    /// (`chatgpt:<slug>`) on that slug (T3's own codex instance first); else `projectDefault`, else the first of
    /// `t3Models` (T3 model ids). Never an Antigravity one (view-only); null when there is none at all.
    internal static string? HandoffModel(string bloomModel, IReadOnlyList<string> t3Models, string? projectDefault)
    {
        var usable = t3Models.Where(m => AiModels.T3Parts(m) is not null && !T3Threads.AntigravityModel(m)).ToList();
        if (AiModels.IsT3(bloomModel) && usable.Contains(bloomModel)) return bloomModel;
        if (AiModels.Provider(bloomModel) == "claude" && ClaudeFamily(bloomModel) is { Length: > 0 } family)
        {
            string name = ClaudeModel.Prefix + family;
            var same = usable.Select(m => (Id: m, Parts: AiModels.T3Parts(m)!.Value))
                .Where(m => m.Parts.Model == name || m.Parts.Model.StartsWith(name + "-", StringComparison.Ordinal))
                .OrderByDescending(m => m.Parts.Instance == ClaudeInstance)
                .ThenByDescending(m => m.Parts.Model[name.Length..], VersionOrder.Instance)
                .FirstOrDefault();
            if (same.Id is not null) return same.Id;
        }
        else if (AiModels.GptSlug(bloomModel) is { Length: > 0 } slug)
        {
            var same = usable.Where(m => AiModels.T3Parts(m)!.Value.Model == slug).OrderByDescending(m => AiModels.T3Parts(m)!.Value.Instance == CodexInstance).FirstOrDefault();
            if (same is not null) return same;
        }
        if (projectDefault is not null && usable.Contains(projectDefault)) return projectDefault;
        return usable.FirstOrDefault();
    }

    /// T3's own provider instances of Claude Code and Codex (an added account has a name of its own).
    private const string ClaudeInstance = "claudeAgent", CodexInstance = "codex";

    /// Model id endings by their version numbers ("-5-5" after "-5", "-5-5" after "-4-6"); words between count as nothing.
    private sealed class VersionOrder : IComparer<string>
    {
        public static readonly VersionOrder Instance = new();

        public int Compare(string? a, string? b)
        {
            var x = Numbers(a ?? "");
            var y = Numbers(b ?? "");
            for (int i = 0; i < Math.Max(x.Count, y.Count); i++)
            {
                int c = (i < x.Count ? x[i] : -1).CompareTo(i < y.Count ? y[i] : -1);
                if (c != 0) return c;
            }
            return 0;
        }

        private static List<int> Numbers(string s) => s.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(p => int.TryParse(p, out int n) ? n : -1).Where(n => n >= 0).ToList();
    }
}
