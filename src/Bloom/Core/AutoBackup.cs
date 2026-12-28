using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Bloom.Core;

/// Bloom's own copies of what the user made: once a day, at the first quiet minute after something changed, what 설정
/// 내보내기 writes and the AI chats go into backups\auto\<date>.zip on this PC (no sign-in and no API key is in it). The
/// newest seven stay. 설정 > 데이터 brings one back (Host.RestoreBackup), after a copy of what it replaces.
internal static class AutoBackup
{
    /// How many copies stay: of the days', and of those made before one was brought back.
    private const int DaysKept = 7, BeforeRestoreKept = 3;

    /// The start is over by the first look. A look later than the hour finds the PC asleep: a wait until the next day
    /// would not count that time.
    private static readonly TimeSpan FirstLook = TimeSpan.FromMinutes(10), LookEvery = TimeSpan.FromHours(1), QuietFor = TimeSpan.FromMinutes(1);

    private static readonly Lock gate = new();
    private static Timer? timer;
    private static bool looking;

    public static string Folder => Paths.In(Path.Combine("backups", "auto"));

    public static void Start()
    {
        Settings.Saved += Follow;
        Follow();
    }

    /// An unrelated save must not push the next look back. While a copy runs it owns the next wait.
    private static void Follow()
    {
        lock (gate)
        {
            if (!looking) Schedule();
        }
    }

    private static void Schedule(TimeSpan? again = null)
    {
        if (!Settings.Current.AutoBackup)
        {
            timer?.Dispose();
            timer = null;
        }
        else if (timer is null) timer = new Timer(_ => Look(), null, FirstLook, Timeout.InfiniteTimeSpan);
        else if (again is { } wait) timer.Change(wait, Timeout.InfiniteTimeSpan);
    }

    private static void Look()
    {
        lock (gate)
        {
            if (timer is null || looking) return;
            looking = true;
        }
        var again = LookEvery;
        try
        {
            if (!Settings.Current.AutoBackup || !Due(Copies(), DateTime.Now, LastChange)) return;
            if (MemoryTrim.InputIdle() is var idle && idle < QuietFor) again = QuietFor - idle;
            else
            {
                int skipped = Make();
                Log.Write(skipped == 0 ? "daily backup made" : $"daily backup partial ({skipped} chat files skipped)");
            }
        }
        catch (Exception e) // on a pool thread any other one would end Bloom
        {
            Log.Error("daily backup", e);
        }
        finally
        {
            lock (gate)
            {
                looking = false;
                Schedule(again);
            }
        }
    }

    /// A partial copy still needs a retry, even if the unreadable file has not changed since.
    internal static bool Due(IReadOnlyList<BackupCopy> copies, DateTime now, Func<DateTime> lastChange) =>
        copies.FirstOrDefault(c => !c.BeforeRestore && c.Made.Date <= now.Date) is not { SkippedChatFiles: 0 } last
        || last.Made.Date != now.Date && lastChange() > last.Made;

    /// When a file that goes into a copy was last written.
    private static DateTime LastChange() =>
        SettingsTransfer.Files.Select(f => new FileInfo(Paths.In(f))).Where(f => f.Exists).Concat(SettingsTransfer.ChatFiles())
            .Select(f => f.LastWriteTime).DefaultIfEmpty().Max();

    /// The copies there are, the newest first.
    public static List<BackupCopy> Copies()
    {
        try
        {
            var folder = new DirectoryInfo(Folder);
            return folder.Exists ? [.. folder.GetFiles("*.zip").Select(BackupCopy.Of).OfType<BackupCopy>().OrderByDescending(c => c.Made)] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("backups", e);
            return [];
        }
    }

    /// The day's copy from the files as they are now (flush the stores first), in place of an earlier one of that day; or
    /// one of its own, `beforeRestore`. A restore may still need the oldest copy for the settings and the chats.
    public static int Make(bool beforeRestore = false)
    {
        Directory.CreateDirectory(Folder);
        SettingsTransfer.Export(Path.Combine(Folder, BackupCopy.NameOf(DateTime.Now, beforeRestore)), ReleaseNotes.Current, chats: true, overwrite: !beforeRestore, out int skipped);
        if (!beforeRestore) Trim(beforeRestore: false);
        return skipped;
    }

    /// Trim the copies made before a restore only once the selected one has been read successfully.
    public static void Trim(bool beforeRestore)
    {
        // After a clock correction even the copy just made can sort behind all the others.
        var now = DateTime.Now;
        var copies = Copies().Where(c => c.BeforeRestore == beforeRestore).OrderByDescending(c => c.Made <= now);
        // Partial copies age out as usual but never use up a place reserved for a complete one.
        int keep = beforeRestore ? BeforeRestoreKept : DaysKept;
        int all = 0, complete = 0;
        foreach (var copy in copies)
        {
            all++;
            if (copy.SkippedChatFiles == 0) complete++;
            if ((copy.SkippedChatFiles == 0 ? complete : all) > keep) DataWipe.Delete(copy.File);
        }
    }
}
