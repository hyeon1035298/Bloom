using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Lab;

/// A job's 작업 기록: its steps, marks, the user's words and the replies, in order, kept in the session folder's
/// chat.jsonl one entry a line (a step once it ends). One per session folder (Of), so a run that goes on while its screen
/// is hidden or the window closed writes to the same chat the screen shows when it comes back. Entries are added on any
/// thread; Changed is raised on the UI thread. A session made before this has no file and an empty chat.
internal sealed class LabChat
{
    public const string FileName = "chat.jsonl";

    private static readonly Dictionary<string, LabChat> Open = new(StringComparer.OrdinalIgnoreCase);
    private static readonly JsonSerializerOptions LineOptions = new(Json.Options) { WriteIndented = false };
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly object gate = new();
    private readonly List<LabChatEntry> entries = new();
    private readonly List<LabStep> running = new();
    private readonly string folder, key;
    private bool let;

    private LabChat(string folder, string key)
    {
        this.folder = folder;
        this.key = key;
        entries.AddRange(Load(Path.Combine(folder, FileName)));
    }

    /// Entries were added or a step ended. On the UI thread.
    public event Action? Changed;

    /// The chat of `s` (read from its file the first time).
    public static LabChat Of(LabSession s)
    {
        string key = Path.GetFullPath(s.Folder);
        lock (Open)
        {
            if (!Open.TryGetValue(key, out var chat)) Open[key] = chat = new LabChat(s.Folder, key);
            chat.let = false;
            return chat;
        }
    }

    /// The screen of `s` let it go: the chat leaves memory now, or once its last running step ends.
    public static void Let(LabSession s)
    {
        string key = Path.GetFullPath(s.Folder);
        lock (Open)
        {
            if (!Open.TryGetValue(key, out var chat)) return;
            if (chat.IsRunning) chat.let = true;
            else Open.Remove(key);
        }
    }

    /// The session folder was deleted (Folder null: every session's).
    public static void Forget(string? folder)
    {
        lock (Open)
        {
            if (folder is null) Open.Clear();
            else Open.Remove(Path.GetFullPath(folder));
        }
    }

    /// The entries as they stand, in order (a running step's entry has End null).
    public IReadOnlyList<LabChatEntry> Entries
    {
        get
        {
            lock (gate) return entries.ToList();
        }
    }

    public bool IsRunning
    {
        get
        {
            lock (gate) return running.Count > 0;
        }
    }

    /// The live step of a running entry (null once it ended).
    public LabStep? Live(LabChatEntry entry)
    {
        lock (gate) return running.FirstOrDefault(s => ReferenceEquals(s.Entry, entry));
    }

    /// A step starts: `name` ("쓰기"), `ai` the AI it asks (null: work done here).
    public LabStep Begin(string name, LabAiChoice? ai = null)
    {
        var entry = new LabChatEntry
        {
            Kind = LabChatEntry.StepKind,
            At = DateTime.UtcNow,
            Name = name,
            Model = ai?.Model,
            Effort = ai is null ? null : ai.Effort ?? AiModels.Fit(ai.Model, LabAiChoice.Level),
        };
        var step = new LabStep(this, entry);
        lock (gate)
        {
            entries.Add(entry);
            running.Add(step);
        }
        Raise();
        return step;
    }

    /// LabStep.End: the step is kept.
    internal void Ended(LabStep step)
    {
        bool leave;
        lock (gate)
        {
            running.Remove(step);
            leave = let && running.Count == 0;
        }
        Append(step.Entry);
        if (leave)
            lock (Open)
                if (Open.TryGetValue(key, out var same) && ReferenceEquals(same, this) && let) Open.Remove(key);
        Raise();
    }

    /// A mark between steps ("2회차").
    public void Mark(string text) => Add(new LabChatEntry { Kind = LabChatEntry.MarkKind, At = DateTime.UtcNow, Text = text });

    /// The mark of a repeating run's `n`th 회차.
    public void Round(int n) => Mark(Tr($"{n}회차", $"Round {n}"));

    /// A run starts: after an earlier run's entries, the mark 다시 하기 (they stay above it).
    public void NewRun()
    {
        lock (gate)
            if (entries.Count == 0) return;
        Mark(RunAgain);
    }

    private static string RunAgain => Tr("다시 하기", "Run again");

    /// The steps of the run under way or the last one: those after its 다시 하기 mark or the user's last words.
    public IReadOnlyList<LabChatEntry> RunSteps
    {
        get
        {
            lock (gate)
            {
                int from = entries.FindLastIndex(e => e.Kind == LabChatEntry.UserKind || (e.Kind == LabChatEntry.MarkKind && e.Text == RunAgain)) + 1;
                return entries.Skip(from).Where(e => e.Kind == LabChatEntry.StepKind).ToList();
            }
        }
    }

    /// The user's words from the composer and the files sent with them.
    public void User(string text, IEnumerable<string> files)
    {
        var names = files.Select(Path.GetFileName).OfType<string>().ToList();
        Add(new LabChatEntry { Kind = LabChatEntry.UserKind, At = DateTime.UtcNow, Text = text, Files = names.Count > 0 ? names : null });
    }

    /// The screen's reply to the user's words or what a run ended with (nothing for none); `failed` when it says
    /// something failed. Words the last step failed with or the last reply said are not said again.
    public void Reply(string? text, bool failed = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        lock (gate)
        {
            if (entries.LastOrDefault(e => e.Kind == LabChatEntry.StepKind) is { Error: { } said } && said == text) return;
            if (entries.LastOrDefault() is { Kind: LabChatEntry.ReplyKind } last && (last.Error ?? last.Text) == text) return;
        }
        Add(failed
            ? new LabChatEntry { Kind = LabChatEntry.ReplyKind, At = DateTime.UtcNow, Error = text }
            : new LabChatEntry { Kind = LabChatEntry.ReplyKind, At = DateTime.UtcNow, Text = text });
    }

    /// The steps still running end so (a run that failed or stopped outside a step's own end).
    public void EndOpen(string end, string? error = null)
    {
        List<LabStep> open;
        lock (gate) open = running.ToList();
        foreach (var step in open) step.End(end, error);
    }

    private void Add(LabChatEntry entry)
    {
        lock (gate) entries.Add(entry);
        Append(entry);
        Raise();
    }

    /// One entry as one line at the end of the file; nothing is written for a session folder that is gone (deleted
    /// while its run ended).
    private void Append(LabChatEntry entry)
    {
        string line = JsonSerializer.Serialize(entry, LineOptions);
        lock (gate)
        {
            if (!Directory.Exists(folder)) return;
            try
            {
                Json.AppendLine(Path.Combine(folder, FileName), line);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Error("lab chat", e);
                StoreIssue.Report(Path.Combine(folder, FileName), writing: true);
            }
        }
    }

    /// The entries of a chat file in the order they happened (a step is written when it ends, so the file has it after
    /// what came while it ran); a line that can't be read is skipped.
    public static List<LabChatEntry> Load(string file)
    {
        var found = new List<LabChatEntry>();
        if (!File.Exists(file)) return found;
        try
        {
            foreach (string line in File.ReadLines(file, Utf8))
            {
                if (line.Length == 0) continue;
                try
                {
                    if (JsonSerializer.Deserialize<LabChatEntry>(line, LineOptions) is { Kind.Length: > 0 } entry) found.Add(entry);
                }
                catch (JsonException)
                {
                    /* a line cut short */
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab chat", e);
        }
        return found.OrderBy(e => e.At).ToList();
    }

    private void Raise()
    {
        var changed = Changed;
        if (changed is null) return;
        var ui = Application.Current?.Dispatcher;
        if (ui is null || ui.CheckAccess()) changed();
        else ui.BeginInvoke(changed);
    }
}
