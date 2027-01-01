using System;
using System.Globalization;
using System.IO;

namespace Bloom.Core;

/// One of Bloom's own copies (AutoBackup). Its name says what it is: a day's copy has the day, one made before a copy was
/// brought back the second it was made in.
internal sealed record BackupCopy(string File, DateTime Made, bool BeforeRestore, int SkippedChatFiles = 0)
{
    private const string DayName = "yyyy-MM-dd", MomentName = "yyyy-MM-dd HHmmss";
    private const string Partial = ".partial-";

    public static string NameOf(DateTime made, bool beforeRestore) =>
        made.ToString(beforeRestore ? MomentName : DayName, CultureInfo.InvariantCulture) + ".zip";

    // Keep the count with the copy without opening every archive on the settings page. A partial
    // copy never replaces a complete one made earlier the same day.
    internal static string WithSkipped(string path, int skipped) =>
        skipped == 0 ? path : Path.ChangeExtension(path, Partial + skipped.ToString(CultureInfo.InvariantCulture) + ".zip");

    public static string SkippedNote(long count) => count == 1
        ? Tr("AI 채팅 파일 1개를 읽지 못해 건너뛰었습니다", "Skipped 1 AI chat file that could not be read")
        : Tr($"AI 채팅 파일 {count}개를 읽지 못해 건너뛰었습니다", $"Skipped {count} AI chat files that could not be read");

    public string? Note
    {
        get
        {
            string? before = BeforeRestore ? Tr("되돌리기 전 상태", "Before restoring") : null;
            return SkippedChatFiles == 0 ? before : (before is null ? "" : before + "  ") + SkippedNote(SkippedChatFiles);
        }
    }

    /// The copy behind a file; null for a file with any other name.
    public static BackupCopy? Of(FileInfo file)
    {
        string name = Path.GetFileNameWithoutExtension(file.Name);
        int skipped = 0;
        int marker = name.IndexOf(Partial, StringComparison.Ordinal);
        if (marker >= 0)
        {
            if (!int.TryParse(name.AsSpan(marker + Partial.Length), NumberStyles.None, CultureInfo.InvariantCulture, out skipped) || skipped <= 0) return null;
            name = name[..marker];
        }
        if (DateTime.TryParseExact(name, MomentName, CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)) return new(file.FullName, moment, true, skipped);
        if (!DateTime.TryParseExact(name, DayName, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        // the time of the day it was written at, unless the file came from somewhere else with another date
        return new(file.FullName, file.LastWriteTime.Date == day ? file.LastWriteTime : day, false, skipped);
    }
}
