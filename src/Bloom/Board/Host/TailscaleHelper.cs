using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Bloom.Board.Host;

/// The share panel's Tailscale Serve toggle: publishes the host's port to the user's own tailnet over HTTPS
/// (`tailscale serve --bg`), and takes it down again. Only when Tailscale is installed; nothing is installed for it.
internal static class TailscaleHelper
{
    public const int DefaultServeHttpsPort = 8443;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(20);

    /// tailscale.exe where Tailscale's installer puts it, or on PATH; null when neither.
    public static string? FindExe()
    {
        string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe");
        if (File.Exists(installed)) return installed;
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(dir.Trim().Trim('"'), "tailscale.exe");
                if (Path.IsPathFullyQualified(candidate) && File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // a PATH entry that is not a path
            }
        }
        return null;
    }

    public static bool IsAvailable() => FindExe() is not null;

    /// Serves http://127.0.0.1:<localPort> on a dedicated tailnet HTTPS port (DefaultServeHttpsPort) so existing :443
    /// tailscale serve rules of the user are left alone. Returns null when Tailscale is missing, offline or refused.
    public static async Task<Uri?> StartServeAsync(int localPort, CancellationToken ct, int httpsPort = DefaultServeHttpsPort)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(localPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(localPort, 65535);
        ArgumentOutOfRangeException.ThrowIfLessThan(httpsPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(httpsPort, 65535);
        if (FindExe() is not { } exe) return null;
        var (statusCode, json) = await TunnelRunner.RunToEndAsync(exe, new[] { "status", "--json" }, CommandTimeout, ct).ConfigureAwait(false);
        if (statusCode != 0 || ParseTailnetUrl(json) is not { } baseUrl) return null;
        var url = httpsPort == 443 ? baseUrl : new UriBuilder(baseUrl) { Port = httpsPort }.Uri;
        // Once serve begins, wait for its bounded answer: cancellation must still learn about
        // a successful --bg route so that the transport can take it down.
        ct.ThrowIfCancellationRequested();
        var (code, _) = await TunnelRunner.RunToEndAsync(exe, new[] { "serve", "--bg", $"--https={httpsPort}", $"http://127.0.0.1:{localPort}" },
            CommandTimeout, CancellationToken.None).ConfigureAwait(false);
        return code == 0 ? url : null;
    }

    /// Takes the dedicated tailnet HTTPS serve port down again without touching other user serve handlers.
    public static async Task<bool> StopServeAsync(int localPort, CancellationToken ct, int httpsPort = DefaultServeHttpsPort)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(localPort, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(httpsPort, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(httpsPort, 65535);
        if (FindExe() is not { } exe) return false;
        var (code, _) = await TunnelRunner.RunToEndAsync(exe, new[] { "serve", $"--https={httpsPort}", "off" }, CommandTimeout, ct).ConfigureAwait(false);
        return code == 0;
    }

    /// https://<machine>.<tailnet>.ts.net from `tailscale status --json` (Self.DNSName); null when it names none.
    internal static Uri? ParseTailnetUrl(string json)
    {
        int start = json.IndexOf('{', StringComparison.Ordinal);
        if (start < 0) return null;
        try
        {
            using var doc = JsonDocument.Parse(json.AsMemory(start));
            if (!doc.RootElement.TryGetProperty("Self", out var self) || !self.TryGetProperty("DNSName", out var dns)) return null;
            string host = (dns.GetString() ?? "").TrimEnd('.');
            if (host.Length == 0 || !host.EndsWith(".ts.net", StringComparison.OrdinalIgnoreCase)) return null;
            return Uri.TryCreate("https://" + host, UriKind.Absolute, out var url) && url.HostNameType == UriHostNameType.Dns ? url : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
