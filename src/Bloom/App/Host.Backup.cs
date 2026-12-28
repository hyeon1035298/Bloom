using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// Bloom's own copies (AutoBackup) by hand, from 설정 > 데이터: one made now, and one brought back.
internal sealed partial class Host
{
    /// The day's copy, made from everything as it is now.
    public async Task BackUpNow(Window? owner)
    {
        try
        {
            SaveAll();
            int skipped = await Task.Run(() => AutoBackup.Make());
            if (skipped > 0) Tell(owner, Tr("지금 백업", "Back Up Now"), BackupCopy.SkippedNote(skipped));
        }
        catch (Exception e) when (CopyFailed(e))
        {
            Log.Error("backup", e);
            Tell(owner, Tr("백업 실패", "Backup Failed"), Tr("백업을 만들지 못했습니다. 디스크 공간과 데이터 폴더 권한을 확인하고 다시 시도하세요.", "Could not create the backup. Check disk space and data folder permissions, then try again."));
        }
    }

    /// Asks, makes a copy of how things are now, then puts what `copy` has in place and applies it at once. Notes written
    /// since then and the chats still here stay.
    public async Task RestoreBackup(Window? owner, BackupCopy copy)
    {
        string when = Engine.WhenAt(copy.Made);
        try
        {
            int chats = 0, invalid = 0;
            bool notesOnly = false;
            // Hold the selected copy from the comparison until the last read. A new daily copy
            // can have the very same name. A note open in another window can still change.
            using var selected = File.OpenRead(copy.File);
            while (true)
            {
                Notes.Flush();
                var comparison = await Task.Run(() => SettingsTransfer.CompareNotes(copy.File));
                if (Quitting || BackupRestore.Ask(owner, when, comparison, notesOnly) is not { } only) return;
                notesOnly = only;
                SaveAll();
                if (!SettingsTransfer.NotesCurrent(comparison)) continue;
                if (!await MakeSafetyCopy(owner, notesOnly)) return;
                Notes.Flush();
                if (notesOnly)
                {
                    if (comparison is null) return;
                    if (SettingsTransfer.RestoreNotes(comparison)) break;
                }
                else if (SettingsTransfer.NotesCurrent(comparison)) break;
            }
            if (!notesOnly)
            {
                SaveAll(); // what changed while the copy was written
                SettingsTransfer.Restore(copy.File, () => (chats, invalid) = Chats.BringBack(copy.File));
            }
            selected.Close(); // the selected copy can now be trimmed
            AutoBackup.Trim(beforeRestore: true);
            if (notesOnly) Notes.Load();
            else Reload();
            long skipped = notesOnly ? 0 : (long)copy.SkippedChatFiles + invalid;
            Log.Write(notesOnly ? "notes restored" : $"backup restored ({chats} chats came back, {skipped} chat files skipped)");
            string result = Tr($"{when}에 만든 백업으로 되돌렸습니다. 되돌리기 전 상태는 백업 목록에 있습니다.", $"Restored the backup from {when}. The state before restoring is in the list of backups.");
            if (skipped > 0) result += "\n\n" + BackupCopy.SkippedNote(skipped);
            if (notesOnly) Tell(owner, Tr("메모", "Notes"), result);
            else
            {
                Tell(owner, skipped == 0 ? Tr("되돌리기 완료", "Backup Restored") : Tr("백업에서 되돌리기", "Restore from Backup"), result);
                RestartForLanguage(owner, null);
            }
        }
        catch (Exception e) when (CopyFailed(e))
        {
            Log.Error("backup restore", e);
            Tell(owner, Tr("되돌리기 실패", "Restore Failed"), Tr("백업에서 되돌리지 못했습니다. 디스크 공간과 데이터 폴더 권한을 확인하고 다시 시도하세요.", "Could not restore the backup. Check disk space and data folder permissions, then try again."));
        }
    }

    // Keep the readable files even on a partial attempt. Never trim or replace the selected archive on retry.
    // Bringing back the notes alone changes no chat, so a chat that cannot be read does not stop it.
    internal async Task<bool> MakeSafetyCopy(Window? owner, bool notesOnly = false)
    {
        while (!Quitting)
        {
            int skipped = 0;
            try
            {
                if (SaveForBackup())
                {
                    skipped = await Task.Run(() => AutoBackup.Make(beforeRestore: true));
                    if (Quitting) return false;
                    if ((skipped == 0 || notesOnly) && SaveForBackup()) return true;
                }
            }
            catch (Exception e) when (CopyFailed(e))
            {
                Log.Error("backup before restore", e);
            }
            string reason = skipped > 0 ? BackupCopy.SkippedNote(skipped)
                : Tr("백업을 만들지 못했습니다. 디스크 공간과 데이터 폴더 권한을 확인하고 다시 시도하세요.", "Could not create the backup. Check disk space and data folder permissions, then try again.");
            if (ConfirmWindow.Ask(owner, Tr("되돌리기 중단", "Restore stopped"),
                    Tr("현재 상태를 모두 백업하지 못해 변경한 내용이 없습니다.", "Nothing changed because the current data could not be backed up in full.") + "\n\n" + reason,
                    (Tr("다시 시도", "Retry"), MessageBoxResult.Yes), (Tr("취소", "Cancel"), MessageBoxResult.Cancel)) != MessageBoxResult.Yes) return false;
        }
        return false;
    }

    private static bool CopyFailed(Exception e) => e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException;
}
