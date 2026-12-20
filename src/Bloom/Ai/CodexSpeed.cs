using System;
using System.IO;
using System.Threading;

namespace Bloom.Ai;

/// A model can advertise Fast to a CLI that only knows how to save it on the whole thread.
/// The picker checks the selected executable; the actual app-server handshake always has the last word.
internal static class CodexSpeed
{
    private static readonly Version PerTurn = new(0, 151, 0), StringConfig = new(0, 131, 0);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);
    private static readonly object gate = new();
    private static (string Path, DateTime Stamp, Version? Version)? last;

    public static bool TurnTier(Version? version) => version >= PerTurn;
    public static bool DefaultConfig(string exe) => Installed(exe) >= StringConfig;

    // The first token is the server version, e.g. bloom/0.151.0. The trailing client version is Bloom's.
    public static bool TurnTier(string userAgent)
    {
        var first = userAgent.AsSpan().TrimStart();
        int space = first.IndexOf(' ');
        if (space >= 0) first = first[..space];
        int slash = first.IndexOf('/');
        return slash > 0 && Version.TryParse(first[(slash + 1)..], out var version) && TurnTier(version);
    }

    /// Worker only. Some Windows builds have no version resource. Never start the server to inspect a model.
    public static Version? Installed(string? exe)
    {
        if (exe is null) return null;
        try
        {
            lock (gate)
            {
                var stamp = File.GetLastWriteTimeUtc(exe);
                if (last is { } hit && hit.Path == exe && hit.Stamp == stamp) return hit.Version;
                var psi = OneShot.Psi(exe);
                psi.ArgumentList.Add("--version");
                var (code, output, _) = OneShot.RunCli(psi, "", CancellationToken.None, ProbeTimeout).GetAwaiter().GetResult();
                const string prefix = "codex-cli ";
                if (code != 0 || !output.StartsWith(prefix, StringComparison.Ordinal) ||
                    !Version.TryParse(output.AsSpan(prefix.Length).Trim(), out var version)) return null;
                last = (exe, stamp, version);
                return version;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // no verified version: keep ordinary chat available
        }
    }
}
