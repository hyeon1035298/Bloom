using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 데이터: Bloom's own copies (AutoBackup), the switch and the line whose menu brings one back.
internal sealed partial class SettingsView
{
    private void BackupRows(Settings s, IReadOnlyList<BackupCopy> copies, string filter)
    {
        SwitchRow(Tr("자동 백업", "Automatic Backup"), Hover(Tr("설정, 메모, AI 채팅을 하루에 한 번 이 PC에 백업하고 최근 7개를 남깁니다", "Backs up settings, notes, and AI chats on this PC once a day and keeps the last 7")),
            s.AutoBackup, v => s.AutoBackup = v, filter);
        var about = Hover(Tr("백업 하나를 골라 그때의 설정과 메모, 지운 AI 채팅을 되찾습니다", "Pick a backup to get back its settings, notes, and deleted AI chats"),
            copies.Count > 0 && copies[0].SkippedChatFiles > 0 ? copies[0].Note : null);
        MenuRow(Tr("백업에서 되돌리기", "Restore from Backup"), about, null,
            [copies.Count > 0 ? Engine.WhenAt(copies[0].Made) : Tr("없음", "None")],
            end => OpenMenu(BackupChoices(copies), end, copies.Count > 0 ? Tr("되돌릴 백업", "Backup to restore") : null), filter);
    }

    internal List<ActionItem> BackupChoices(IReadOnlyList<BackupCopy> copies)
    {
        var items = new List<ActionItem>();
        foreach (var copy in copies)
            items.Add(new() { Title = Engine.WhenAt(copy.Made), Note = copy.Note, Run = () => Restore(copy) });
        if (copies.Count > 0) items.Add(new());
        items.Add(new() { Title = Tr("지금 백업", "Back Up Now"), Run = BackUpNow });
        if (copies.Count > 0) items.Add(new() { Title = Tr("자동 백업 모두 지우기", "Clear all automatic backups"), Danger = true, Run = ClearAutoBackups });
        return items;
    }

    private void Restore(BackupCopy copy)
    {
        if (!Demo.On) _ = host.RestoreBackup(Window.GetWindow(this), copy);
    }

    private async void BackUpNow()
    {
        if (Demo.On) return;
        await host.BackUpNow(Window.GetWindow(this));
        DataRebuild();
    }

    private void ClearAutoBackups()
    {
        if (Demo.On || !AskData(Tr("자동 백업 모두 지우기", "Clear all automatic backups"), Tr("이 PC에 있는 자동 백업을 모두 지웁니다. 지금 쓰는 설정, 메모, AI 채팅은 남습니다. 되돌릴 수 없습니다.", "Clear every automatic backup on this PC. Your current settings, notes, and AI chats remain. This cannot be undone."),
            Tr("지우기", "Clear"), ButtonTone.Danger)) return;
        Wipe("autobackups", Tr("자동 백업", "Automatic Backup"), false, () => Task.Run(() => DataWipe.Delete(AutoBackup.Folder)));
    }
}
