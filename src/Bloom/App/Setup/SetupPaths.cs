using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.App;

/// The normal chat finders win. Also check changes to the two Windows PATH values, not just the process's
/// startup snapshot. A portable install is known to Bloom through its ordinary CLI path setting, not a PATH edit.
internal static class SetupPaths
{
    public static string Root => Path.Combine(Paths.Local, "tools", "ai");

    private static string Binary(string kind) => kind switch
    {
        "claude" => "claude.exe",
        "chatgpt" => "codex.exe",
        "omp" => "omp.exe",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Executable(string root, string kind) =>
        Path.Combine(root, kind, kind == "chatgpt" ? "bin" : "", Binary(kind));

    /// A tool Bloom downloaded is on this PC, in the data folder.
    public static bool AnyInstalled => new[] { "claude", "chatgpt", "omp" }.Any(kind => File.Exists(Executable(Root, kind)));

    private static string? Custom(Settings s, string kind) => kind == "claude" ? s.ClaudePath : kind == "chatgpt" ? s.CodexPath : s.OmpPath;

    /// A tool installed just for Bloom is not added to the terminal's PATH.
    internal static bool UsesPortable(string kind) =>
        string.Equals(Custom(Settings.Current, kind), Executable(Root, kind), StringComparison.OrdinalIgnoreCase);

    private static string? Known(string kind) => kind switch
    {
        "claude" => ClaudeSession.FindCli(Settings.Current.ClaudePath),
        "chatgpt" => CodexSession.FindCli(Settings.Current.CodexPath),
        "omp" => OmpCli.FindCli(),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string? Locate(string kind) => Find(kind, Known(kind), Paths.LocalAppData, Root,
        scope => Environment.GetEnvironmentVariable("PATH", scope));

    internal static string? Find(string kind, string? known, string local, string root, Func<EnvironmentVariableTarget, string?> path)
    {
        if (known is not null && Valid(known)) return known;
        string binary = Binary(kind);
        foreach (var scope in new[] { EnvironmentVariableTarget.Machine, EnvironmentVariableTarget.User })
        {
            foreach (string item in (path(scope) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                string dir = Environment.ExpandEnvironmentVariables(item.Trim().Trim('"'));
                if (dir.Length > 0 && Path.IsPathFullyQualified(dir) && Valid(Path.Combine(dir, binary))) return Path.Combine(dir, binary);
            }
        }
        if (kind == "chatgpt")
        {
            string cli = Path.Combine(local, @"Programs\OpenAI\Codex\bin", binary);
            if (Valid(cli)) return cli;
        }
        if (kind == "omp")
        {
            string cli = Path.Combine(local, "omp", binary);
            if (Valid(cli)) return cli;
        }
        string portable = Executable(root, kind);
        return Valid(portable) ? portable : null;
    }

    private static bool Valid(string file) => Path.IsPathFullyQualified(file) && !file.StartsWith(@"\\", StringComparison.Ordinal)
        && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(file);

    /// Keep a custom choice made in Settings during the download. Save only when chat would not otherwise
    /// see the verified file, for example after an external installer changed the user PATH.
    public static async Task ConnectAsync(string kind, string file, CancellationToken ct)
    {
        var s = Settings.Current;
        string? custom = Custom(s, kind);
        string? current = await Task.Run(() => Known(kind), ct);
        ct.ThrowIfCancellationRequested();
        if (Settings.Current != s || Custom(s, kind) != custom) throw new SetupError(SetupError.Check);
        if (Remember(s, kind, file, current)) Settings.Save();
    }

    /// The same for a tool a look came upon, so that no screen calls one ready that the chat can't find. A path the user
    /// typed stays, even while its file is away.
    public static async Task ConnectFoundAsync(string kind, string file, CancellationToken ct)
    {
        var s = Settings.Current;
        if (!string.IsNullOrWhiteSpace(Custom(s, kind))) return;
        try { await ConnectAsync(kind, file, ct); }
        catch (SetupError) { /* the settings changed or another copy came meanwhile: the next look or a check sees it */ }
    }

    internal static bool Remember(Settings s, string kind, string file, string? current)
    {
        if (!Valid(file)) throw new SetupError(SetupError.Missing);
        if (string.Equals(current, file, StringComparison.OrdinalIgnoreCase)) return false;
        if (current is not null) throw new SetupError(SetupError.Check);
        if (kind == "claude") s.ClaudePath = file;
        else if (kind == "chatgpt") s.CodexPath = file;
        else if (kind == "omp") s.OmpPath = file;
        else throw new ArgumentOutOfRangeException(nameof(kind));
        return true;
    }
}
