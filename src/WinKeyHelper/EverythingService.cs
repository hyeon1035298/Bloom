using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Bloom.WinKey;

/// '모든 드라이브 빠르게 찾기' (elevated, one UAC prompt): Bloom's own service (EverythingSetup.Definition), Everything's
/// `-svc` run from Bloom's copy of the voidtools exe on Bloom's pipe, reads every NTFS volume for the embedded Everything.
/// Made through the Service Control Manager under Bloom's service name, so a separately installed Everything and its
/// "Everything" service are never touched.
///   --install-everything   the exe shipped beside this helper copied to Program Files\Bloom\Everything when the copy
///                          there isn't it, checked again there (the copy is what the service runs), the service created
///                          (or set back to Bloom's definition) and started
///   --remove-everything    the service stopped and deleted, then the folder
internal static unsafe class EverythingService
{
    private const uint ScManagerConnect = 0x0001, ScManagerCreateService = 0x0002;
    private const uint ServiceChangeConfig = 0x0002, ServiceQueryStatus = 0x0004, ServiceStart = 0x0010, ServiceStop = 0x0020, Delete = 0x10000;
    private const uint OwnProcess = 0x10, ErrorIgnore = 0, ConfigDescription = 1, ControlStop = 1;
    private const uint StateStopped = 1, StateRunning = 4;
    private const int ServiceExists = 1073, AlreadyRunning = 1056, DoesNotExist = 1060, MarkedForDelete = 1072;

    /// How long a start or a stop is waited for.
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);

    /// Exit codes past 0: 3 = the exe is not the one Bloom ships, 5 = the service could not be made, or did not come up and was removed again.
    public static int Install()
    {
        string dir = EverythingSetup.InstallDir, exe = Path.Combine(dir, EverythingSetup.ExeName);
        if (!EverythingSetup.Verify(exe))
        {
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
        }
        IntPtr scm = EverythingSetup.OpenSCManagerW(null, null, ScManagerConnect | ScManagerCreateService);
        if (scm == IntPtr.Zero) return 5;
        try
        {
            IntPtr svc = Make(scm, EverythingSetup.Definition(dir));
            if (svc == IntPtr.Zero) return 5;
            try
            {
                if (Start(svc)) return 0;
                // a service that is there but never runs would hold every Bloom start in its wait for it: gone again
                Remove();
                return 5;
            }
            finally
            {
                EverythingSetup.CloseServiceHandle(svc);
            }
        }
        finally
        {
            EverythingSetup.CloseServiceHandle(scm);
        }
    }

    public static int Remove()
    {
        IntPtr scm = EverythingSetup.OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero) return 1;
        try
        {
            IntPtr svc = EverythingSetup.OpenServiceW(scm, EverythingSetup.ServiceName, ServiceStop | ServiceQueryStatus | Delete);
            if (svc == IntPtr.Zero)
            {
                if (Marshal.GetLastPInvokeError() != DoesNotExist) return 1;
            }
            else
            {
                try
                {
                    Stop(svc); // its exe in use until it ends: the folder below goes only then
                    if (!DeleteService(svc) && Marshal.GetLastPInvokeError() != MarkedForDelete) return 1;
                }
                finally
                {
                    EverythingSetup.CloseServiceHandle(svc);
                }
            }
        }
        finally
        {
            EverythingSetup.CloseServiceHandle(scm);
        }
        Program.RemoveFolder(EverythingSetup.InstallDir);
        return 0;
    }

    /// Bloom's service created, or, when it is there already, set to `def` again (its name is all that marks it as
    /// Bloom's; ChangeServiceConfig leaves the account as it is). Its handle, Zero when neither worked.
    private static IntPtr Make(IntPtr scm, ServiceDefinition def)
    {
        const uint access = ServiceChangeConfig | ServiceQueryStatus | ServiceStart;
        IntPtr svc = CreateServiceW(scm, def.Name, def.DisplayName, access, OwnProcess, def.StartType, ErrorIgnore, def.Command, null, IntPtr.Zero, null, def.Account, null);
        if (svc == IntPtr.Zero)
        {
            if (Marshal.GetLastPInvokeError() != ServiceExists) return IntPtr.Zero;
            svc = EverythingSetup.OpenServiceW(scm, def.Name, access);
            if (svc == IntPtr.Zero) return IntPtr.Zero;
            if (!ChangeServiceConfigW(svc, OwnProcess, def.StartType, ErrorIgnore, def.Command, null, IntPtr.Zero, null, def.Account, null, def.DisplayName))
            {
                EverythingSetup.CloseServiceHandle(svc);
                return IntPtr.Zero;
            }
        }
        fixed (char* text = def.Description)
        {
            char* description = text; // SERVICE_DESCRIPTIONW: the one pointer
            _ = ChangeServiceConfig2W(svc, ConfigDescription, &description); // only the line in services.msc
        }
        return svc;
    }

    /// Started (one running already counts) and waited for until it runs.
    private static bool Start(IntPtr svc)
    {
        if (!StartServiceW(svc, 0, IntPtr.Zero) && Marshal.GetLastPInvokeError() != AlreadyRunning) return false;
        return Reaches(svc, StateRunning);
    }

    /// Asked to stop and waited for until it has (one not running: nothing to wait for).
    private static void Stop(IntPtr svc)
    {
        EverythingSetup.ServiceStatus status;
        if (ControlService(svc, ControlStop, &status)) Reaches(svc, StateStopped);
    }

    private static bool Reaches(IntPtr svc, uint state)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            EverythingSetup.ServiceStatus status;
            if (!EverythingSetup.QueryServiceStatus(svc, &status)) return false;
            if (status.CurrentState == state) return true;
            if (clock.Elapsed > Wait || (state == StateRunning && status.CurrentState == StateStopped && clock.Elapsed > TimeSpan.FromSeconds(1))) return false;
            Thread.Sleep(200);
        }
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateServiceW(IntPtr scm, string name, string displayName, uint access, uint type, uint start, uint errorControl, string binaryPath, string? loadOrderGroup, IntPtr tagId, string? dependencies, string? account, string? password);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfigW(IntPtr svc, uint type, uint start, uint errorControl, string binaryPath, string? loadOrderGroup, IntPtr tagId, string? dependencies, string? account, string? password, string displayName);

    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool ChangeServiceConfig2W(IntPtr svc, uint level, void* info);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool StartServiceW(IntPtr svc, uint argc, IntPtr argv);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool ControlService(IntPtr svc, uint control, EverythingSetup.ServiceStatus* status);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool DeleteService(IntPtr svc);
}
