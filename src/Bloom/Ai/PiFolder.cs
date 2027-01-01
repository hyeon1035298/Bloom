using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Ai;

/// One folder of session files and whose it is, pi's or omp's: the folders the Run Card add-on follows too. omp began as
/// pi and reads the same variables, so a folder one of them names is omp's inside omp's own tree and pi's elsewhere.
internal readonly record struct PiFolder(string Tool, string Folder)
{
    public const string Pi = "pi", Omp = "omp";

    /// Every folder on this PC, there or not yet.
    public static List<PiFolder> All() => Find(Paths.Home, Environment.GetEnvironmentVariable);

    internal static List<PiFolder> Find(string home, Func<string, string?> variable)
    {
        var found = new List<PiFolder>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string tool, string? folder)
        {
            if (Local(folder, home) is { } path && seen.Add(path)) found.Add(new PiFolder(tool, path));
        }
        void Profiles(string config)
        {
            Add(Omp, Path.Combine(config, "agent", "sessions"));
            foreach (string profile in Folders(Path.Combine(config, "profiles"))) Add(Omp, Path.Combine(profile, "agent", "sessions"));
        }
        string standard = Path.Combine(home, ".omp");
        string? named = variable("PI_CONFIG_DIR"); // a name below the home folder, or a whole path
        string? config = string.IsNullOrWhiteSpace(named) ? null
            : Local(named.StartsWith('~') || Path.IsPathRooted(named) ? named : Path.Combine(home, named), home);
        Profiles(standard);
        if (config is not null) Profiles(config);

        void Shared(string? folder)
        {
            if (Local(folder, home) is not { } path) return;
            bool omp = path.Contains(@"\.omp\", StringComparison.OrdinalIgnoreCase)
                || config is not null && path.StartsWith(config + @"\", StringComparison.OrdinalIgnoreCase);
            Add(omp ? Omp : Pi, path);
        }
        foreach (string? agent in new[] { Path.Combine(home, ".pi", "agent"), Local(variable("PI_CODING_AGENT_DIR"), home) })
        {
            if (agent is null) continue;
            Shared(Path.Combine(agent, "sessions"));
            Shared(SessionDir(Path.Combine(agent, "settings.json")));
        }
        Shared(variable("PI_CODING_AGENT_SESSION_DIR"));
        return found;
    }

    /// A whole path on this PC ("~" is the home folder), or null: a path below the folder a CLI was started in can't be
    /// known, and a network folder would hold up every look.
    private static string? Local(string? folder, string home)
    {
        if (string.IsNullOrWhiteSpace(folder) || folder.Contains('\0')) return null;
        string path = folder.Trim();
        if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith(@"~\", StringComparison.Ordinal))
            path = home + path[1..];
        if (!Path.IsPathFullyQualified(path)) return null;
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string root = Path.GetPathRoot(path)!;
        return path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length <= root.Length
            || new DriveInfo(root).DriveType == DriveType.Network ? null : path;
    }

    private static string[] Folders(string parent)
    {
        try
        {
            return Directory.Exists(parent) ? Directory.GetDirectories(parent) : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// The session folder pi's settings name, when they do.
    private static string? SessionDir(string settings)
    {
        try
        {
            if (!File.Exists(settings)) return null;
            using var file = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var doc = JsonDocument.Parse(file);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("sessionDir", out var dir)
                && dir.ValueKind == JsonValueKind.String ? dir.GetString() : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
