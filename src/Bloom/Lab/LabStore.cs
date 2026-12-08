using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Core;

namespace Bloom.Lab;

/// 디자인 실험실's sessions on disk: Local\lab\<kind>\<yyyyMMdd-HHmmss>-<id>\ with session.json, in\ (the inputs), out\
/// and rounds\rNN\. Local follows `--data`, so a dev run keeps its own. Deletions go through DataWipe (links are never
/// followed).
internal static class LabStore
{
    public const string SessionFile = "session.json";
    public const string InputsDir = "in";
    public const string OutputsDir = "out";
    public const string RoundsDir = "rounds";

    private const string FolderStamp = "yyyyMMdd-HHmmss";
    private const int IdLength = 8;

    /// Folders of sessions this run made or saved: one of these "running" is alive, any other is a crash's leftover.
    private static readonly HashSet<string> Live = new(StringComparer.OrdinalIgnoreCase);

    /// Sessions were made, saved or removed. Raised on the UI thread.
    public static event Action? Changed;

    public static string Root => Path.Combine(Paths.Local, "lab");

    public static LabSession New(LabKind kind)
    {
        string id = Guid.NewGuid().ToString("N")[..IdLength];
        var now = DateTime.Now;
        string folder = Path.Combine(Root, kind.Key(), $"{now.ToString(FolderStamp)}-{id}");
        foreach (string sub in new[] { InputsDir, OutputsDir, RoundsDir }) Directory.CreateDirectory(Path.Combine(folder, sub));
        var s = new LabSession { Id = id, Kind = kind, Created = now, Folder = folder };
        Save(s);
        return s;
    }

    public static void Save(LabSession s)
    {
        if (s.Folder.Length == 0) throw new ArgumentException("session has no folder", nameof(s));
        lock (Live) Live.Add(Path.GetFullPath(s.Folder));
        Json.Save(Path.Combine(s.Folder, SessionFile), s);
        RaiseChanged();
    }

    /// Every readable session, newest first. A folder without a readable session.json is skipped and logged; a session
    /// left "running" by a run that is gone is set to "stopped" (and saved so).
    public static IReadOnlyList<LabSession> All()
    {
        var found = new List<LabSession>();
        foreach (string folder in SessionFolders())
        {
            var s = Read(folder);
            if (s is null) continue;
            bool live;
            lock (Live) live = Live.Contains(Path.GetFullPath(folder));
            if (s.Status == LabStatus.Running && !live)
            {
                s.Status = LabStatus.Stopped;
                Json.Save(Path.Combine(folder, SessionFile), s);
            }
            found.Add(s);
        }
        return found.OrderByDescending(s => s.Created).ThenByDescending(s => s.Folder, StringComparer.Ordinal).ToList();
    }

    public static void Delete(LabSession s)
    {
        if (s.Folder.Length == 0) return;
        DataWipe.Delete(s.Folder);
        lock (Live) Live.Remove(Path.GetFullPath(s.Folder));
        LabChat.Forget(s.Folder);
        RaiseChanged();
    }

    /// Every session folder goes, readable or not → how many are gone.
    public static int Clear()
    {
        int removed = 0;
        foreach (string folder in SessionFolders())
        {
            DataWipe.Delete(folder);
            if (!Directory.Exists(folder)) removed++;
        }
        lock (Live) Live.Clear();
        LabChat.Forget(null);
        RaiseChanged();
        return removed;
    }

    /// Copies `source` into the session's in\ under a name that is free there ("name (2).ext" beside a taken one) and
    /// lists it in `Inputs` → the path relative to the session folder; the session is saved.
    public static string AddInput(LabSession s, string source)
    {
        string dir = Path.Combine(s.Folder, InputsDir);
        Directory.CreateDirectory(dir);
        string name = Path.GetFileNameWithoutExtension(source), ext = Path.GetExtension(source);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        for (int n = 1; ; n++)
        {
            string file = n == 1 ? name + ext : $"{name} ({n}){ext}";
            string target = Path.Combine(dir, file);
            FileStream output;
            try
            {
                output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(target))
            {
                continue; // the name is taken: the next one
            }
            using (output) input.CopyTo(output);
            string rel = Path.Combine(InputsDir, file);
            s.Inputs.Add(rel);
            Save(s);
            return rel;
        }
    }

    /// The sessions of every kind. Only the kinds' own folders: the lab folder also holds the type-qa engine
    /// (lab\engines) and the headless browser's profile, which are neither listed nor cleared with the sessions.
    private static IEnumerable<string> SessionFolders()
    {
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            string dir = Path.Combine(Root, kind.Key());
            if (!Directory.Exists(dir)) continue;
            foreach (string session in Listed(() => Directory.GetDirectories(dir)))
                yield return session;
        }
    }

    private static string[] Listed(Func<string[]> list)
    {
        try
        {
            return list();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab list", e);
            return Array.Empty<string>();
        }
    }

    private static LabSession? Read(string folder)
    {
        string file = Path.Combine(folder, SessionFile);
        try
        {
            var s = Json.Deserialize<LabSession>(Json.ReadRetrying(() => File.ReadAllBytes(file)));
            if (s is null || s.Id.Length == 0) throw new InvalidDataException("no session id");
            s.Folder = folder;
            return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {
            Log.Error("lab session " + Path.GetFileName(folder), e);
            return null;
        }
    }

    private static void RaiseChanged()
    {
        var changed = Changed;
        if (changed is null) return;
        var ui = Application.Current?.Dispatcher;
        if (ui is null || ui.CheckAccess()) changed();
        else ui.BeginInvoke(changed);
    }
}
