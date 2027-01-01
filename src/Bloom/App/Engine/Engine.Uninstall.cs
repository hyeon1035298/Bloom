using System;
using System.Threading.Tasks;
using Bloom.Search;

namespace Bloom.App;

/// 제거… on an app (Ctrl+K / right-click): asked once more in the launcher, then the program's own uninstaller (or, for
/// a Store app, Remove-AppxPackage for this user). Bloom itself and parts of Windows get no such action.
internal sealed partial class Engine
{
    private ActionItem? UninstallAction(AppEntry a)
    {
        string name = a.Original.Length > 0 ? a.Original : a.Name;
        if (a.Source == "url") return null;
        if (a.Source == "uwp")
        {
            if (a.Path.Contains(@"\Microsoft.Windows.", StringComparison.OrdinalIgnoreCase) || a.Path.Contains(@"\windows.", StringComparison.OrdinalIgnoreCase)) return null;
            return Ask(a.Name, Tr("현재 사용자 계정에서만 제거됩니다.", "Removed for this user only."), () => _ = RemoveStore(a));
        }
        // a program's shortcut only (a manual, a readme or a site in its folder is no program to remove)
        if (a.Target is not { } exe || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || IsBloom(exe)) return null;
        if (Uninstalls.For(exe, name) is not { } p) return null;
        // the answer names the program removed (it can be bigger than the shortcut: Acrobat Distiller → Adobe Acrobat)
        return Ask(a.Name, Tr($"‘{p.Name}’ 제거 프로그램이 열립니다.", $"The uninstaller of ‘{p.Name}’ will open."), () => _ = RunUninstaller(p));

        ActionItem Ask(string title, string note, Action remove) => new()
        {
            Title = Tr("제거…", "Uninstall…"),
            Glyph = G.Delete,
            Danger = true,
            StayOpen = true,
            Run = () => host.Window.Confirm(Tr($"‘{title}’ 앱을 제거합니다", $"Uninstall ‘{title}’?"), note, new ActionItem
            {
                Title = Tr("제거", "Uninstall"),
                Glyph = G.Delete,
                Danger = true,
                Run = remove,
            }),
        };
    }

    /// The program's own uninstaller; when it doesn't start, a notice points to Windows app settings.
    private static async Task RunUninstaller(Installed p)
    {
        if (!await Uninstalls.Run(p))
            Notices.Result(false, Tr("앱 제거", "Uninstall app"), Tr($"‘{p.Name}’ 제거 프로그램 실행 실패", $"Failed to start uninstaller for ‘{p.Name}’"), Tr("관리자 권한이 거절되었거나 제거 파일이 없습니다. Windows 앱 설정에서 제거하세요.", "Administrator permission was denied or the uninstaller is missing. Uninstall it from Windows App Settings."), Tr("Windows 앱 설정", "Windows App Settings"), () => Launch.Open("ms-settings:appsfeatures"));
    }

    private async Task RemoveStore(AppEntry a)
    {
        var (ok, error) = await Uninstalls.RemoveStore(a.Path);
        Notices.Result(ok, Tr("앱 제거", "Uninstall app"), ok ? Tr($"‘{Clip(a.Name, 30)}’ 제거 완료", $"Uninstalled ‘{Clip(a.Name, 30)}’") : Tr($"‘{Clip(a.Name, 30)}’ 제거 실패", $"Failed to uninstall ‘{Clip(a.Name, 30)}’"),
            ok ? null : error is "not removable" ? Tr("Windows 기본 앱은 제거할 수 없습니다", "Built-in Windows apps cannot be uninstalled") : Tr("Windows 앱 설정에서 제거하세요", "Uninstall it from Windows App Settings"),
            !ok && error != "not removable" ? Tr("Windows 앱 설정", "Windows App Settings") : null, !ok && error != "not removable" ? () => Launch.Open("ms-settings:appsfeatures") : null);
        if (ok) _ = Task.Run(host.Apps.Rescan); // AppsFolder has no watcher
    }

    /// Bloom's own exe (an installed copy is removed from 설정 › 앱, which runs its uninstall hook).
    private static bool IsBloom(string? target) => target is not null && string.Equals(System.IO.Path.GetFileName(target), "Bloom.exe", StringComparison.OrdinalIgnoreCase);
}
