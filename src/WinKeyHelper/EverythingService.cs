using System;
using System.Diagnostics;
using System.IO;

namespace Bloom.WinKey;

/// '모든 드라이브 빠르게 찾기' (elevated, one UAC prompt): the "Everything" service, run from Bloom's own copy of the voidtools exe,
/// reads every NTFS volume for Bloom's embedded Everything (and any other Everything on the PC). Never touches a service
/// that runs another program: a separately installed Everything keeps its own.
///   --install-everything   copy the exe shipped beside this helper to Program Files\Bloom\Everything, check it again
///                          there (the copy is what the service runs), install and start the service from it; Bloom's
///                          own service found stopped is started again
///   --remove-everything    the service gone when it runs that copy, then the folder
internal static class EverythingService
{
    /// Exit codes past 0: 3 = the exe is not the one Bloom ships, 4 = the service belongs to another Everything,
    /// 5 = the service did not come up.
    public static int Install()
    {
        var now = EverythingSetup.Service();
        string dir = EverythingSetup.InstallDir, exe = Path.Combine(dir, EverythingSetup.ExeName);
        if (now.Installed)
        {
            if (!EverythingSetup.IsOurs(now.ImagePath, dir)) return 4;
            if (!EverythingSetup.Verify(exe)) return 3;
            if (!now.Running) Run(exe, "-start-service");
            return EverythingSetup.Service().Running ? 0 : 5;
        }
        string shipped = EverythingSetup.Shipped(Path.GetDirectoryName(Environment.ProcessPath!)!);
        if (!EverythingSetup.Verify(shipped)) return 3;
        Directory.CreateDirectory(dir);
        File.Copy(shipped, exe, true);
        // checked where it now stays: Bloom's folder could have changed between the check and the copy
        if (!EverythingSetup.Verify(exe))
        {
            File.Delete(exe);
            return 3;
        }
        Run(exe, "-install-service");
        if (!EverythingSetup.Service().Running) Run(exe, "-start-service");
        var after = EverythingSetup.Service();
        return after.Running && EverythingSetup.IsOurs(after.ImagePath, dir) ? 0 : 5;
    }

    public static int Remove()
    {
        var now = EverythingSetup.Service();
        string dir = EverythingSetup.InstallDir, exe = Path.Combine(dir, EverythingSetup.ExeName);
        if (now.Installed && EverythingSetup.IsOurs(now.ImagePath, dir))
        {
            if (!File.Exists(exe)) return 1;
            Run(exe, "-uninstall-service");
            if (EverythingSetup.Service().Installed) return 1;
        }
        Program.RemoveFolder(dir);
        return 0;
    }

    /// Everything's own service command, waited for (it ends once the service is in or out). Its settings file named
    /// beside the copy: whatever this elevated run keeps stays in Bloom's folder, never in an Everything's of the user.
    private static void Run(string exe, string arg)
    {
        string dir = Path.GetDirectoryName(exe)!;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = dir };
        psi.ArgumentList.Add("-config");
        psi.ArgumentList.Add(Path.Combine(dir, "Everything.ini"));
        psi.ArgumentList.Add(arg);
        using var p = Process.Start(psi);
        if (p is not null && !p.WaitForExit(30_000)) throw new TimeoutException(arg);
    }
}
