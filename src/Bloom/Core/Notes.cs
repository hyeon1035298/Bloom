using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace Bloom.Core;

/// One note of 메모장: its text (the first line with words is its title), pinned or not.
internal sealed class Note : IJsonOnDeserialized
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public bool Pinned { get; set; }
    public long Created { get; set; } // unix ms
    public long Updated { get; set; } // unix ms

    void IJsonOnDeserialized.OnDeserialized() => Json.CheckTime(Updated);

    /// The first line with words, without a Markdown heading's leading #s ("# 장보기" → "장보기").
    [JsonIgnore] public string Title => TitleLine() is ({ Length: > 0 } words, _) ? words : Tr("빈 메모", "Empty Note");

    /// The lines after the title's, the empty ones left out.
    [JsonIgnore] public IEnumerable<string> Body => Text[TitleLine().Next..].Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0);

    /// What the title's line says, and where the line after it starts.
    private (string Words, int Next) TitleLine()
    {
        int at = 0;
        while (at < Text.Length)
        {
            int end = Text.IndexOf('\n', at) is >= 0 and var found ? found : Text.Length;
            if (Heading(Text[at..end].Trim()) is { Length: > 0 } words) return (words, Math.Min(end + 1, Text.Length));
            at = end + 1;
        }
        return ("", Text.Length);
    }

    private static string Heading(string line)
    {
        int marks = line.Length - line.TrimStart('#').Length;
        return marks > 0 && (marks == line.Length || char.IsWhiteSpace(line[marks])) ? line[marks..].Trim() : line;
    }
    [JsonIgnore] public DateTime UpdatedAt => DateTimeOffset.FromUnixTimeMilliseconds(Updated).LocalDateTime;

    /// What the search line matches: the title, and the rest of the text as words.
    [JsonIgnore] public MatchTarget Match => match ??= new MatchTarget(Title, new[] { Text });
    [JsonIgnore] private MatchTarget? match;

    public void Touched() => match = null;
}

/// 메모장's notes (notes.json): every keystroke is kept (saved a moment later), pinned ones first, then the newest.
/// A deleted note goes to the Windows Recycle Bin as a .txt file, so it can still be found there.
internal sealed class Notes
{
    public List<Note> Items { get; set; } = new();

    [JsonIgnore] private static Saver? saver;
    [JsonIgnore] public static Notes Current { get; private set; } = new();

    /// A note was made, changed, pinned or deleted (the note, or null for the list), or the list was read again.
    public static event Action<Note?>? Changed;

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static void Load()
    {
        saver?.Dispose();
        Current = Json.Load<Notes>(Paths.In("notes.json"));
        saver = Saver.ForJson(Paths.In("notes.json"), () => Current);
        Changed?.Invoke(null);
    }

    public static void Flush() => saver?.Flush();

    /// Pinned first, then the most recently changed.
    public static IEnumerable<Note> Ordered => Current.Items.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Updated);

    /// In that order those the typed `line` finds; nothing typed: all of them.
    public static IEnumerable<Note> Matching(string line)
    {
        var query = new Query(line);
        return query.IsEmpty ? Ordered : Ordered.Where(n => Matcher.Score(query, n.Match) > 0);
    }

    public static Note? Find(string id) => Current.Items.Find(n => n.Id == id);

    public static Note New(string text = "")
    {
        var n = new Note { Id = Guid.NewGuid().ToString("N")[..10], Text = text, Created = Now, Updated = Now };
        Current.Items.Add(n);
        Touch(n);
        return n;
    }

    public static void SetText(Note n, string text)
    {
        if (n.Text == text) return;
        n.Text = text;
        n.Updated = Now;
        n.Touched();
        Touch(n);
    }

    public static void SetPinned(Note n, bool pinned)
    {
        n.Pinned = pinned;
        Touch(n);
    }

    /// What sends a note's text file to the Recycle Bin (true: it went there); a test puts in one that takes it or
    /// refuses, so a test never reaches the real Recycle Bin.
    internal static Func<string, bool> ToRecycleBin { get; set; } = file => Native.ShellFiles.Recycle(file, IntPtr.Zero);

    /// The note leaves the list once its text is in the Recycle Bin as "<title>.txt" (an empty note just goes) → whether
    /// it went. When the Recycle Bin did not take the text (the file not written, the shell's warning declined), the note
    /// stays: the Recycle Bin is the only copy a deleted note keeps.
    public static bool Delete(Note n)
    {
        if (n.Text.Trim().Length > 0)
        {
            bool recycled = false;
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "Bloom notes");
                Directory.CreateDirectory(dir);
                string name = string.Concat(n.Title.Take(40).Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
                string file = Path.Combine(dir, (name.Length > 0 ? name : "note") + " " + Guid.NewGuid().ToString("N") + ".txt");
                AtomicFile.WriteText(file, n.Text, durable: true);
                recycled = ToRecycleBin(file);
                if (!recycled) File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("note to the recycle bin", e);
            }
            if (!recycled) return false;
        }
        Current.Items.Remove(n);
        Touch(null);
        return true;
    }

    /// A note that was deleted goes on as it was; its text in the Recycle Bin stays there.
    public static void Restore(Note n)
    {
        if (Find(n.Id) is not null) return;
        Current.Items.Add(n);
        Touch(n);
    }

    /// 설정 > 데이터 > 메모: every note goes as Delete sends one (its text to the Recycle Bin) → how many stayed.
    public static int DeleteAll() => Current.Items.ToList().Count(n => !Delete(n));

    private static void Touch(Note? n)
    {
        saver?.Touch();
        Changed?.Invoke(n);
    }
}
