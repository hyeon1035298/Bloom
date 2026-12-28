using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// Which conversations the new page offers to go on with, and what it says of each.
internal static class ResumeChats
{
    public const int Most = 3;

    /// The most of a conversation's last words a card is given; it cuts them to its own lines.
    private const int WordsMost = 240;

    /// One that waits on the user, one that works, then the latest of the others, at most Most of them.
    public static List<ResumeChat> Pick(IEnumerable<ResumeChat> chats)
    {
        var rest = chats.OrderByDescending(c => c.Updated).ToList();
        var picked = new List<ResumeChat>();
        Take(rest.Find(c => c.Waits));
        Take(rest.Find(c => c.Works && !c.Waits));
        while (picked.Count < Most && rest.Count > 0) Take(rest[0]);
        return picked;

        void Take(ResumeChat? chat)
        {
            if (chat is null) return;
            picked.Add(chat);
            rest.Remove(chat);
        }
    }

    /// What a conversation said last: the question it waits on, else the last paragraph of its last answer (the last
    /// message, before one), as plain words; null when it has none.
    public static string? LastWords(ChatThread chat)
    {
        var last = chat.Messages.LastOrDefault();
        if (last?.Question is { } question && WordsOf(question) is { } asked) return asked;
        for (int i = chat.Messages.Count - 1; i >= 0; i--)
            if (Plain(chat.Messages[i].Text) is { } words)
                return words;
        return null;
    }

    /// The same of a T3 thread's items: the last of its messages that has words. One handed over cut short ends where it was
    /// cut, which is said.
    public static string? LastWords(IReadOnlyList<T3Item> items)
    {
        for (int i = items.Count - 1; i >= 0; i--)
            if (items[i].Type is "assistant_message" or "user_message" && Plain(items[i].Text) is { } words)
                return items[i].Truncated ? words + "…" : words;
        return null;
    }

    public static string? WordsOf(T3Question question) => question.Items.Count > 0 ? Plain(question.Items[^1].Text) : null;

    /// The last line of words in a Markdown text, without its marks: code blocks, tables, headings and rules are no words.
    internal static string? Plain(string markdown)
    {
        string? found = null;
        bool code = false;
        foreach (string raw in markdown.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                code = !code;
                continue;
            }
            if (code || line.Length == 0 || line[0] is '|' or '#' || line.All(c => c is '-' or '*' or '_' or ' ')) continue;
            string words = Unmarked(line);
            if (words.Length > 0) found = words;
        }
        return found is { Length: > WordsMost } ? found[..WordsMost] : found;
    }

    private static string Unmarked(string line)
    {
        line = line.TrimStart('>', ' ');
        if (line.Length > 2 && line[0] is '-' or '*' or '+' && line[1] == ' ') line = line[2..];
        int number = line.TakeWhile(char.IsDigit).Count();
        if (number > 0 && line.Length > number + 1 && line[number] is '.' or ')' && line[number + 1] == ' ') line = line[(number + 2)..];
        line = System.Text.RegularExpressions.Regex.Replace(line, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
        return line.Replace("**", "").Replace("`", "").Trim();
    }
}
