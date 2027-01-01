using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// Settings out to a file and back in (설정 > 정보, the first-run screens, the 설정 내보내기 / 불러오기 commands), and the
/// two ways to start over or go: 초기화 and 삭제.
internal sealed partial class Host
{
    /// Asks where, writes the file and shows it in Explorer. False when cancelled or it failed (the user was told).
    public bool ExportSettings(Window? owner)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = Tr("Bloom 설정 내보내기", "Export Bloom Settings"),
            FileName = SettingsTransfer.SuggestedName(),
            DefaultExt = ".zip",
            Filter = Tr("Bloom 설정 (*.zip)|*.zip", "Bloom Settings (*.zip)|*.zip"),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(owner) != true) return false;
        try
        {
            SaveAll();
            string ver = typeof(Host).Assembly.GetName().Version?.ToString(3) ?? "";
            SettingsTransfer.Export(dlg.FileName, ver);
            Launch.Open("explorer.exe", $"/select,\"{dlg.FileName}\"");
            Log.Write("settings exported");
            return true;
        }
        catch (Exception e)
        {
            Log.Error("export", e);
            Tell(owner, Tr("설정 내보내기 실패", "Export Settings Failed"), Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again."));
            return false;
        }
    }

    /// settings.json can't be read or written (another program holds it, or its permissions): 설정 불러오기 and 설정 기본값으로.
    private static string NoSettingsAccess => Tr("설정 파일에 접근하지 못했습니다. 파일과 데이터 폴더의 권한을 확인하고 다시 시도하세요.", "Could not access the settings file. Check permissions for the file and data folder, then try again.");

    /// Asks for a file, puts its settings in place (what they replace goes to backups\) and applies them at once.
    /// `restartThen` = the argument for the new Bloom when the imported language makes the user restart.
    public bool ImportSettings(Window? owner, string? restartThen = null)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = Tr("Bloom 설정 불러오기", "Import Bloom Settings"),
            Filter = Tr("Bloom 설정 (*.zip)|*.zip", "Bloom Settings (*.zip)|*.zip"),
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(owner) != true) return false;
        try
        {
            SaveAll();
            var files = SettingsTransfer.Import(dlg.FileName, out var counts);
            Reload();
            Log.Write($"settings imported ({files.Count} files)");
            Tell(owner, Tr("설정 불러오기 완료", "Settings Imported"), Tr("기존 설정은 데이터 폴더에 백업되었습니다. AI 권한과 MCP 서버 선택은 이 PC의 설정을 그대로 유지했습니다.", "Your previous settings were backed up in the data folder. AI permissions and MCP server selections on this PC were kept unchanged.") + ImportedLists(counts));
            RestartForLanguage(owner, restartThen);
            return true;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Log.Error("import", e);
            string reason = e.Data["BloomCopy"] as string
                ?? (e is UnauthorizedAccessException
                    ? NoSettingsAccess
                    : Tr("설정 파일을 읽지 못했습니다. Bloom에서 내보낸 파일을 선택하세요.", "Could not read the settings file. Select a file exported from Bloom."));
            Tell(owner, Tr("설정 불러오기 실패", "Import Settings Failed"), reason);
            return false;
        }
    }

    /// The settings that came in may name another language: Bloom starts again when the user says so.
    private void RestartForLanguage(Window? owner, string? then)
    {
        if (Lang.Pending(Settings.Current.Language)
            && ConfirmWindow.Ask(owner, Tr("Bloom 다시 시작", "Restart Bloom"), Tr("불러온 언어를 적용하려면 Bloom을 다시 시작해야 합니다.", "Restart Bloom to apply the imported language setting."),
                (Tr("다시 시작", "Restart"), MessageBoxResult.Yes), (Tr("나중에", "Later"), MessageBoxResult.No)) == MessageBoxResult.Yes)
            Restart(then);
    }

    /// What came in: the notes that joined the ones here, the lists that run things, and that scheduled AI commands wait
    /// paused ("" when none came).
    private static string ImportedLists(ImportCounts c)
    {
        string text = c.Notes == 0 ? "" : "\n\n" + Tr($"메모 {c.Notes}개를 합쳤습니다. 이 PC에 있던 메모는 지우지 않았습니다.", $"Merged {c.Notes} note(s). Notes already on this PC were kept.");
        if (c.Commands + c.Favorites + c.Quicklinks == 0) return text;
        text += "\n\n" + Tr($"불러온 항목: 사용자 명령 {c.Commands}개, 즐겨찾기 {c.Favorites}개, 사이트 바로 가기 {c.Quicklinks}개.", $"Imported: {c.Commands} custom command(s), {c.Favorites} favorite(s), {c.Quicklinks} site shortcut(s).");
        if (c.Paused > 0) text += " " + Tr($"주기 실행이 설정된 AI 명령 {c.Paused}개는 멈춘 상태로 불러왔습니다. 사용자 명령에서 ‘주기 실행 켜기’를 선택하면 다시 실행됩니다.", $"{c.Paused} scheduled AI command(s) were imported in a paused state. Select ‘Enable scheduled run’ in Custom Commands to resume them.");
        return text;
    }

    /// 설정 > 데이터 > Bloom 초기화: asked once (설정 내보내기 후 초기화 · 초기화 · 취소, 취소 the default). Then what Bloom put
    /// outside its folders goes (LeaveOutside: the added accounts sign out, Claude Code's hook, the Win-key helper) and a
    /// new Bloom is started that waits for this one to end, deletes both data folders and starts like a first install
    /// (the first-run screens). Returns false when cancelled or it could not start.
    public void ResetAll(Window? owner) => _ = ResetAllAsync(owner);

    private async System.Threading.Tasks.Task<bool> ResetAllAsync(Window? owner)
    {
        bool helper = WinKeyHelperInstalled;
        string head = Tr("Bloom 초기화", "Reset Bloom");
        string what = Tr("Bloom이 저장한 모든 데이터를 지우고 처음 설정 화면부터 다시 시작합니다. 설정, 즐겨찾기, AI 채팅, 메모, 자동 백업, 클립보드 기록, 추가한 AI 계정 로그인, API 키, 애드온 설정이 포함됩니다. Windows 시작 시 실행은 다시 켜집니다. 되돌릴 수 없습니다.",
                "All data saved by Bloom will be erased and Bloom will restart from the initial setup screen. This includes settings, favorites, AI chats, notes, automatic backups, clipboard history, added AI account sign-ins, API keys, and add-on settings. Launch at Windows startup will be re-enabled. This cannot be undone.")
            + "\n\n" + Tr("설정을 내보내면 설정, 즐겨찾기, 메모, 사용 기록이 파일에 저장됩니다. AI 채팅과 클립보드 기록은 포함되지 않습니다.", "Exporting settings keeps your settings, favorites, notes, and usage history in a file. AI chats and clipboard history are not included.")
            + "\n\n" + Tr("Bloom 프로그램, Claude Code와 Codex의 기본 로그인 및 기록, 이 PC의 다른 파일은 그대로 유지됩니다.", "The Bloom application, default sign-ins and history for Claude Code and Codex, and other files on this PC will remain.")
            + (SetupPaths.AnyInstalled ? "\n\n" + Tr("Bloom에서 설치한 AI 도구도 함께 삭제합니다.", "AI tools installed from Bloom will also be removed.") : "")
            + (helper ? "\n\n" + Tr("관리자 Win 키 도우미도 함께 삭제합니다. 관리자 승인을 요청합니다.", "The administrator Win-key helper will also be removed. Administrator approval will be requested.") : "");
        var pick = ConfirmWindow.Ask(owner, head, what, MessageBoxResult.Cancel,
            (Tr("설정 내보내기 후 초기화", "Export Settings and Reset"), MessageBoxResult.Yes, ButtonTone.Plain),
            (Tr("초기화", "Reset"), MessageBoxResult.OK, ButtonTone.Danger),
            (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain));
        if (pick == MessageBoxResult.Cancel) return false;
        if (pick == MessageBoxResult.Yes && !ExportSettings(owner)) return false;
        if (!DocWindow.SettleAll()) return false; // a document's edits not in its file yet: asked before anything starts
        bool signedOut = AiAccounts.All.Any(a => !a.IsDefault);
        await LeaveOutside(owner, head, helper ? "--remove" : null, WinKeyLeftTitle, Tr("관리자 승인을 받지 못해 도우미가 설치된 상태로 남았습니다. 꺼진 동안에는 동작하지 않습니다. Windows 설정 › 앱에서 ‘Bloom Win-key helper’를 삭제할 수 있습니다.", "The helper remains installed because administrator approval was not granted. It will not run while turned off. You can uninstall ‘Bloom Win-key helper’ in Windows Settings › Apps."));
        if (!StartSuccessor("--reset-from"))
        {
            Tell(owner, Tr("초기화 실패", "Reset Failed"), signedOut
                ? Tr("Bloom을 다시 시작하지 못했습니다. 추가한 AI 계정의 로그아웃 외에는 삭제된 데이터가 없습니다. Bloom을 다시 열고 시도하세요.", "Could not restart Bloom. No data was deleted other than signing out of added AI accounts. Reopen Bloom and try again.")
                : Tr("Bloom을 다시 시작하지 못했습니다. 삭제된 데이터는 없습니다. Bloom을 다시 열고 시도하세요.", "Could not restart Bloom. No data was deleted. Reopen Bloom and try again."));
            return false;
        }
        Log.Write("reset: quitting for the new start"); // which stops the add-on hosts before it deletes anything
        Quit(save: false);
        return true;
    }

    /// 설정 > 데이터 > Bloom 삭제 (never in the search): asked twice (sure? the chats, settings and favorites too?), then a
    /// new Bloom waits for this one to end, deletes the data folders when asked and runs the setup's uninstaller (the
    /// files, the Apps entry, the shortcuts). Deleting the data first clears what Bloom put outside its folders, as the
    /// reset does (LeaveOutside). A copy not installed with the setup (the portable zip) can't remove its own folder: it
    /// stops starting with Windows, takes its hook out of Claude Code (no uninstaller does it) and its folder opens in
    /// Explorer to be deleted.
    public void UninstallBloom(Window? owner) => _ = UninstallBloomAsync(owner);

    private async System.Threading.Tasks.Task<bool> UninstallBloomAsync(Window? owner)
    {
        bool installed = Updates.Uninstaller() is not null;
        string what = installed
            ? Tr("이 PC에서 Bloom과 시작 메뉴 바로 가기를 삭제하고 Windows 시작 시 자동 실행을 해제합니다.", "Uninstall Bloom and its Start menu shortcut from this PC, and disable launch at Windows startup.")
            : Tr("설치 프로그램으로 설치하지 않은 Bloom입니다. Bloom이 종료되고 Windows 시작 시 자동 실행이 해제됩니다. 종료 후 열리는 폴더를 직접 삭제하세요.", "This copy of Bloom was not installed with the installer. Bloom will close and launch at Windows startup will be disabled. Delete the folder that opens after Bloom exits.");
        if (ConfirmWindow.Ask(owner, Tr("Bloom 삭제", "Uninstall Bloom"), what, MessageBoxResult.Cancel,
            (Tr("Bloom 삭제", "Uninstall Bloom"), MessageBoxResult.OK, ButtonTone.Danger), (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain)) != MessageBoxResult.OK) return false;
        // keeping is the accent choice: deleting the data can't be undone
        var data = ConfirmWindow.SavedData(owner).Wait();
        if (data == MessageBoxResult.Cancel) return false;
        bool wipe = data == MessageBoxResult.Yes;
        if (!DocWindow.SettleAll()) return false; // a document's edits not in its file yet: asked before anything starts
        string helperLeft = Tr("관리자 승인을 받지 못해 Win 키 도우미는 삭제되지 않았습니다. Bloom 삭제 후 Windows 설정 › 앱에서 ‘Bloom Win-key helper’를 삭제하세요.", "The Win-key helper was not removed because administrator approval was not granted. After uninstalling Bloom, remove ‘Bloom Win-key helper’ in Windows Settings › Apps.");
        bool signedOut = wipe && AiAccounts.All.Any(a => !a.IsDefault);
        // the Win-key helper and Bloom's Everything service of 모든 드라이브 빠르게 찾기 under one UAC prompt
        var (elevated, leftTitle, left) = UninstallElevated(helperLeft);
        if (wipe) await LeaveOutside(owner, Tr("Bloom 삭제", "Uninstall Bloom"), elevated, leftTitle, left);
        else
        {
            if (!installed) ClaudeHooks.Remove(); // the setup's uninstaller takes it out of an installed copy
            if (elevated is not null) await RemoveElevated(owner, elevated, leftTitle, left);
        }
        if (!StartSuccessor("--uninstall-from", wipe ? new[] { "--wipe" } : Array.Empty<string>()))
        {
            Tell(owner, Tr("삭제 실패", "Delete failed"), signedOut
                ? Tr("Bloom을 다시 시작하지 못했습니다. 추가한 AI 계정의 로그아웃 외에는 삭제된 데이터가 없습니다. Bloom을 다시 열고 시도하세요.", "Could not restart Bloom. No data was deleted other than signing out of added AI accounts. Reopen Bloom and try again.")
                : Tr("Bloom을 다시 시작하지 못했습니다. 삭제된 데이터는 없습니다. Bloom을 다시 열고 시도하세요.", "Could not restart Bloom. No data was deleted. Reopen Bloom and try again."));
            return false;
        }
        Autostart.Set(false);
        LogonTask.Remove(); // the new start (--uninstall-from) stops the add-on hosts before anything is deleted
        FileAssoc.Set(false); // a copy without the setup has no uninstaller to do it (Program: the setup's own step)
        if (!installed) Launch.Open("explorer.exe", $"/select,\"{Environment.ProcessPath}\"");
        Log.Write("uninstall: quitting" + (wipe ? ", the data goes too" : ""));
        Quit(save: !wipe);
        return true;
    }

    /// A new Bloom that waits for this one to end (`--reset-from` / `--restart-from` / `--uninstall-from`), with the same
    /// dev options.
    private bool StartSuccessor(string flag, params string[] extra)
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            foreach (string a in SuccessorArgs(Opt, flag, extra)) psi.ArgumentList.Add(a);
            Bloom.Ai.ChildProcess.Spawn(psi);
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Error(flag, e);
            return false;
        }
    }

    /// StartSuccessor's arguments.
    internal static List<string> SuccessorArgs(Options opt, string flag, string[] extra)
    {
        var args = new List<string> { flag, Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        if (Paths.IsDev) args.AddRange(new[] { "--data", Paths.Data });
        if (opt.NoHook) args.Add("--no-hook");
        if (opt.NoTray) args.Add("--no-tray");
        if (Native.Unattended.On) args.Add("--unattended"); // the next one never takes the foreground either
        args.AddRange(extra);
        return args;
    }

    /// A new language (and anything else read once per run) takes effect in a fresh Bloom; `then` = --settings / --show.
    public void Restart(string? then = null)
    {
        if (!DocWindow.SettleAll()) return; // 취소 on a document's unwritten edits: no restart
        if (!SaveForRestart()) return;
        if (!StartSuccessor("--restart-from", then is null ? Array.Empty<string>() : new[] { then })) return;
        Log.Write("restart");
        Restarting = true;
        Quit();
    }

    /// A restart is under way: the windows closing now are not being closed by the user.
    public bool Restarting { get; private set; }

    public void ReloadForQa() => Reload();

    /// Everything that was read from the data folder, read again and applied (look, keys, names, lists).
    private void Reload()
    {
        foreach (var store in DataStores.Travelling) store.Load?.Invoke(); // the settings first, as at the start
        Settings.Current.Onboarded = true;
        Settings.Current.TutorialSeen ??= [.. TutorialSteps.Before]; // a file from before the ids: the pages it had are seen
        Settings.Save();
        if (!Paths.IsDev) Autostart.Set(Settings.Current.Autostart);
        LogonTask.SyncLater();
        FileAssoc.Repair(); // the 마크다운 문서 switch brought in
        if (!Opt.Demo && Opt.CaptureDir is null)
        {
            // the notices brought in run as they say, as the notices page of Settings would make them (a recording or a
            // capture never started them)
            Notices.Apply();
            WindowsToasts.Apply(ui);
            T3Lines.Changed();
        }
        tour?.SettingsReplaced(); // an open tutorial reads its pages' state and the home again, before it is drawn again
        Theme.Apply(Settings.Current.Theme);
        Motion.Refresh();
        ApplyHotkeys();
        AppsChanged();
        Window.DataChanged();
        settingsWindow?.Refresh();
    }

    private static void Tell(Window? owner, string title, string text) => ConfirmWindow.Tell(owner, title, text);
}
