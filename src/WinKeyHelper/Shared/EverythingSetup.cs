using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Bloom.WinKey;

/// The embedded Everything as Bloom and its elevated helper both know it: the voidtools exe Bloom ships (its SHA-256 and
/// signer), and Bloom's own Windows service of '모든 드라이브 빠르게 찾기' (its name, the copy it runs, its pipe). Compiled
/// into both, so the hash, the folder and the service have one owner (tools\package.ps1 reads ExeSha256 from here too).
internal static unsafe class EverythingSetup
{
    public const string ExeName = "Everything.exe";

    /// third_party\Everything\Everything.exe, Everything 1.4.1.1032 x64 as voidtools publishes it.
    public const string ExeSha256 = "f191f756996a14a11e5445fa7103d302efd510cf2fbf920e6c0c8ed51d512e36";

    /// third_party\Everything\License.txt, voidtools.com/License.txt byte for byte (tools\package.ps1 checks the copy
    /// it ships against this).
    public const string LicenseSha256 = "50fea29fabe12533c4e43407e12f549b8c3a2d250fe13b961623147acb1c25b2";

    /// The Authenticode signer (the certificate's simple name) of every Everything release.
    public const string Signer = "voidtools PTY LTD";

    /// Bloom's service, known by this name alone: Everything's own `-svc` (what the standard "Everything" service runs)
    /// from Bloom's copy, answering on a pipe of its own, so a separately installed Everything and its "Everything"
    /// service never meet it and are never touched.
    public const string ServiceName = "BloomEverything";

    public const string ServiceDisplayName = "Bloom Everything";

    public const string ServiceDescription = "Allows Bloom's built-in Everything to read all fixed NTFS drives for fast search.";

    /// Bloom's service's pipe, the full name as Everything spells its default (`\\.\PIPE\Everything Service`, the name
    /// CreateNamedPipe takes): `-svc-pipe-name` gives it to the service, the embedded one's ini (service_pipe_name) to
    /// the client, which then asks no other service.
    public const string ServicePipe = @"\\.\PIPE\Bloom Everything Service";

    /// A separately installed Everything's service: only ever looked at (Host.UserHasEverything), never used or changed.
    public const string UserServiceName = "Everything";

    /// The helper's verbs: copy the shipped exe to InstallDir, create (or set again) Bloom's service and start it;
    /// remove Bloom's service and the folder.
    public const string InstallArg = "--install-everything";
    public const string RemoveArg = "--remove-everything";

    /// SERVICE_AUTO_START: Windows starts it at boot, as Everything's own service.
    public const uint AutoStart = 2;

    /// Beside Bloom.exe (and the helper) in the install folder.
    public static string Shipped(string appDir) => Path.Combine(appDir, "Everything", ExeName);

    /// The copy the service runs: under Program Files it inherits the admin-only access, so what was checked there stays
    /// what runs.
    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Bloom", "Everything");

    /// Bloom's service as the helper creates it: automatic start, LocalSystem (Account null, as CreateService reads it),
    /// the copy in `installDir` hosting the service on Bloom's pipe.
    public static ServiceDefinition Definition(string installDir) =>
        new(ServiceName, ServiceDisplayName, ServiceDescription, AutoStart, null, $"\"{Path.Combine(installDir, ExeName)}\" -svc -svc-pipe-name \"{ServicePipe}\"");

    /// `file` is the exe Bloom ships: its bytes hash to ExeSha256 and Windows finds a valid signature by voidtools.
    public static bool Verify(string file) => HashMatches(file) && SignedBy(file) == Signer;

    public static bool HashMatches(string file)
    {
        try
        {
            using var f = File.OpenRead(file);
            return Convert.ToHexString(SHA256.HashData(f)).Equals(ExeSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// The signer's simple name when WinVerifyTrust finds the file's Authenticode signature valid (no revocation look-up);
    /// null when it is unsigned, tampered with or can't be read. Off the network unless `fetch`, which lets Windows get a
    /// certificate of the chain this PC does not have yet.
    public static string? SignedBy(string file, bool fetch = false)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
        fixed (char* path = file)
        {
            var info = new WintrustFileInfo { Size = (uint)sizeof(WintrustFileInfo), Path = path };
            var data = new WintrustData
            {
                Size = (uint)sizeof(WintrustData),
                UiChoice = 2, // WTD_UI_NONE
                RevocationChecks = 0, // WTD_REVOKE_NONE
                UnionChoice = 1, // WTD_CHOICE_FILE
                File = &info,
                StateAction = 1, // WTD_STATEACTION_VERIFY
                ProvFlags = 0x10u | (fetch ? 0u : 0x1000u), // WTD_REVOCATION_CHECK_NONE | WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            try
            {
                if (WinVerifyTrust(new IntPtr(-1) /* INVALID_HANDLE_VALUE: no UI */, &action, &data) != 0) return null;
                IntPtr provider = WTHelperProvDataFromStateData(data.State);
                IntPtr signer = provider == IntPtr.Zero ? IntPtr.Zero : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
                if (signer == IntPtr.Zero) return null;
                // CRYPT_PROVIDER_SGNR: cbStruct, sftVerifyAsOf, csCertChain, then pasCertChain at 16 (both bitnesses);
                // CRYPT_PROVIDER_CERT: cbStruct, then pCert at the next pointer slot. The first certificate is the signer's.
                if (Marshal.ReadInt32(signer, 12) < 1) return null;
                IntPtr chain = Marshal.ReadIntPtr(signer, 16);
                IntPtr cert = chain == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(chain, IntPtr.Size);
                if (cert == IntPtr.Zero) return null;
                char* name = stackalloc char[256];
                uint len = CertGetNameStringW(cert, 4 /* CERT_NAME_SIMPLE_DISPLAY_TYPE */, 0, IntPtr.Zero, name, 256);
                return len > 1 ? new string(name, 0, (int)len - 1) : null;
            }
            finally
            {
                data.StateAction = 2; // WTD_STATEACTION_CLOSE
                _ = WinVerifyTrust(new IntPtr(-1), &action, &data);
            }
        }
    }

    /// A service (Bloom's unless named): installed and running, asked of the Service Control Manager with read-only
    /// access. One that can't be opened for another reason than its absence counts as installed.
    public static ServiceState Service(string name = ServiceName)
    {
        IntPtr scm = OpenSCManagerW(null, null, 0x0001 /* SC_MANAGER_CONNECT */);
        if (scm == IntPtr.Zero) return default;
        try
        {
            IntPtr svc = OpenServiceW(scm, name, 0x0004 /* SERVICE_QUERY_STATUS */);
            if (svc == IntPtr.Zero) return new ServiceState(Marshal.GetLastPInvokeError() != 1060 /* ERROR_SERVICE_DOES_NOT_EXIST */, false);
            try
            {
                ServiceStatus status;
                return new ServiceState(true, QueryServiceStatus(svc, &status) && status.CurrentState == 4 /* SERVICE_RUNNING */);
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustFileInfo
    {
        public uint Size;
        public char* Path;
        public IntPtr File;
        public Guid* KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustData
    {
        public uint Size;
        public IntPtr PolicyCallbackData, SipClientData;
        public uint UiChoice, RevocationChecks, UnionChoice;
        public WintrustFileInfo* File;
        public uint StateAction;
        public IntPtr State;
        public IntPtr UrlReference;
        public uint ProvFlags, UiContext;
        public IntPtr SignatureSettings;
    }

    /// SERVICE_STATUS (the helper's service calls use it too).
    [StructLayout(LayoutKind.Sequential)]
    internal struct ServiceStatus
    {
        public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint;
    }

    [DllImport("wintrust.dll")] private static extern int WinVerifyTrust(IntPtr hwnd, Guid* action, WintrustData* data);
    [DllImport("wintrust.dll")] private static extern IntPtr WTHelperProvDataFromStateData(IntPtr state);
    [DllImport("wintrust.dll")] private static extern IntPtr WTHelperGetProvSignerFromChain(IntPtr provider, uint signer, bool counterSigner, uint counterSignerIndex);
    [DllImport("crypt32.dll")] private static extern uint CertGetNameStringW(IntPtr cert, uint type, uint flags, IntPtr typePara, char* name, uint size);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] internal static extern IntPtr OpenSCManagerW(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] internal static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true)] internal static extern bool QueryServiceStatus(IntPtr svc, ServiceStatus* status);
    [DllImport("advapi32.dll")] internal static extern bool CloseServiceHandle(IntPtr handle);
}

/// A service as the Service Control Manager tells it (default: not installed).
internal readonly record struct ServiceState(bool Installed, bool Running);

/// What CreateService is given for Bloom's service (EverythingSetup.Definition); Account null is LocalSystem.
internal readonly record struct ServiceDefinition(string Name, string DisplayName, string Description, uint StartType, string? Account, string Command);
