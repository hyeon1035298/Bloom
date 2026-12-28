using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Bloom.WinKey;

namespace Bloom.Search;

/// The settings file of the embedded Everything (EmbeddedEverything): what Bloom decides is written over the file
/// Everything saved at its last exit, the rest of that file (its window, columns, sort) kept. Everything writes the whole
/// file again when it ends, so this is changed only while it is not running.
internal static class EverythingIni
{
    /// What the instance indexes. With Bloom's service running, every fixed NTFS volume is read through it,
    /// other users' profiles and each volume's System Volume Information left out; without it, NTFS volumes can't be
    /// read and the user's own folder is scanned and watched, AppData left out (the launcher's file rows skip it anyway,
    /// and it holds most of the folder's files).
    internal sealed record Plan(string Instance, bool Service, IReadOnlyList<(string Guid, string Path)> Volumes, IReadOnlyList<string> Folders, IReadOnlyList<string> Excludes);

    public static Plan Folders(string instance, string home) => new(instance, false, [], [home], [Path.Combine(home, "AppData")]);

    /// Folders nobody looks for a file in by its name, which hold half of what a disk with developer tools has: recycle
    /// bins, temporary files, Windows' component store and the stores of package managers, Git and Unity, a great many of
    /// them named by a checksum. One of them deleted at once is also what keeps Everything from answering for minutes.
    /// The launcher's own file rows never came from most of them (NoiseFolders).
    public static IEnumerable<string> Work(IEnumerable<string> volumes, string windows, string local) =>
    [
        .. volumes.Select(v => v + @"\$Recycle.Bin"),
        Path.Combine(windows, "WinSxS"), Path.Combine(windows, "Temp"), Path.Combine(local, "Temp"),
        "node_modules", ".pnpm-store", @"*\.git\objects",
        @"*\Library\PackageCache", @"*\Library\Artifacts", @"*\Library\ShaderCache", @"*\Library\Bee",
    ];

    /// `profiles`: the folders beside `home` in the profiles folder (C:\Users\*); Public stays in.
    public static Plan Service(string instance, IReadOnlyList<(string Guid, string Path)> volumes, string home, IReadOnlyList<string> profiles)
    {
        // Even a single account has a profile. No list means the other accounts cannot be excluded.
        if (profiles.Count == 0) return Folders(instance, home);
        var excludes = profiles
            .Where(p => !string.Equals(Path.TrimEndingDirectorySeparator(p), Path.TrimEndingDirectorySeparator(home), StringComparison.OrdinalIgnoreCase)
                && !string.Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(p)), "Public", StringComparison.OrdinalIgnoreCase))
            .Select(Path.TrimEndingDirectorySeparator)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        excludes.AddRange(volumes.Select(v => v.Path + @"\System Volume Information"));
        return new(instance, true, volumes, [], excludes);
    }

    /// The keys Bloom sets, in the order a new file lists them.
    public static List<(string Key, string Value)> Managed(Plan p)
    {
        int v = p.Volumes.Count, f = p.Folders.Count;
        return
        [
            ("app_data", "0"),
            ("run_as_admin", "0"),
            ("allow_http_server", "0"),
            ("allow_etp_server", "0"),
            ("http_server_enabled", "0"),
            ("etp_server_enabled", "0"),
            ("instance_name", p.Instance),
            ("allow_multiple_instances", "0"),
            ("run_in_background", "1"),
            ("show_tray_icon", "0"),
            ("check_for_updates_on_startup", "0"),
            ("beta_updates", "0"),
            ("search_history_enabled", "0"),
            ("run_history_enabled", "0"),
            ("auto_include_fixed_volumes", "0"),
            ("auto_include_removable_volumes", "0"),
            ("auto_include_fixed_refs_volumes", "0"),
            ("auto_include_removable_refs_volumes", "0"),
            ("ntfs_volume_guids", Strings(p.Volumes.Select(x => x.Guid))),
            ("ntfs_volume_paths", Strings(p.Volumes.Select(x => x.Path))),
            ("ntfs_volume_roots", Strings(Enumerable.Repeat("", v))),
            ("ntfs_volume_includes", Numbers(1, v)),
            ("ntfs_volume_load_recent_changes", Numbers(0, v)),
            ("ntfs_volume_include_onlys", Strings(Enumerable.Repeat("", v))),
            ("ntfs_volume_monitors", Numbers(1, v)),
            ("folders", Strings(p.Folders)),
            // each folder watched for changes and rescanned every 6 hours in case a change was missed (Everything's defaults)
            ("folder_monitor_changes", Numbers(1, f)),
            ("folder_buffer_size_list", Numbers(65536, f)),
            ("folder_rescan_if_full_list", Numbers(0, f)),
            ("folder_update_types", Numbers(2, f)),
            ("folder_update_days", Numbers(0, f)),
            ("folder_update_ats", Numbers(3, f)),
            ("folder_update_intervals", Numbers(6, f)),
            ("folder_update_interval_types", Numbers(1, f)),
            // hidden and system files stay in (the index is known to be built once a search finds one of them,
            // EmbeddedEverything.Probe), and the list below applies
            ("exclude_list_enabled", "1"),
            ("exclude_hidden_files_and_folders", "0"),
            ("exclude_system_files_and_folders", "0"),
            ("exclude_folders", Strings(p.Excludes)),
            // Bloom sorts by name and by the time of the last change only. An order kept ready for size and path too, and the
            // list of recent changes, are memory for every file and work at every change; its own window still sorts by them.
            ("fast_size_sort", "0"),
            ("fast_path_sort", "0"),
            ("index_recent_changes", "0"),
            // below normal, not idle: with every core busy at a low priority (a build), an idle thread never gets its turn
            // while it holds the index, and no search is answered until the build is over
            ("db_update_thread_priority", "-1"),
            // Bloom's service's pipe exactly as it names it, unquoted: any other spelling reaches no service and C: stays
            // empty; none (the user folder) lists no NTFS volume to ask a service for
            ("service_pipe_name", p.Service ? EverythingSetup.ServicePipe : ""),
            ("db_location", ""),
        ];
    }

    /// The file to write: `existing` (null: none yet) with every managed key set to Bloom's value where it stands, the
    /// missing ones added at the end of the [Everything] section, every other line as it was. CRLF, as Everything writes.
    public static string Merge(string? existing, Plan p)
    {
        var managed = Managed(p);
        var value = managed.ToDictionary(m => m.Key, m => m.Value, StringComparer.Ordinal);
        var lines = existing is { Length: > 0 }
            ? existing.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n').ToList()
            : ["; Please make sure Everything is not running before modifying this file.", "[Everything]"];
        if (!lines.Exists(l => l.Trim() == "[Everything]")) lines.Add("[Everything]");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        bool inSection = false;
        int end = -1; // the last line of the [Everything] section
        for (int i = 0; i < lines.Count; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith('[')) inSection = t == "[Everything]";
            if (!inSection) continue;
            end = i;
            int eq = lines[i].IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0) continue;
            string key = lines[i][..eq].Trim();
            if (!value.TryGetValue(key, out string? v)) continue;
            if (!seen.Add(key))
            {
                lines.RemoveAt(i--); // a key twice: Bloom's value once
                end = i;
                continue;
            }
            lines[i] = key + "=" + v;
        }
        lines.InsertRange(end + 1, managed.Where(m => !seen.Contains(m.Key)).Select(m => m.Key + "=" + m.Value));
        var sb = new StringBuilder();
        foreach (string l in lines) sb.Append(l).Append("\r\n");
        return sb.ToString();
    }

    /// Everything's list of text values (paths, which hold no quotes): each quoted, a backslash doubled, comma between.
    private static string Strings(IEnumerable<string> items) =>
        string.Join(",", items.Select(s => "\"" + s.Replace(@"\", @"\\", StringComparison.Ordinal) + "\""));

    private static string Numbers(int n, int count) => string.Join(",", Enumerable.Repeat(n.ToString(System.Globalization.CultureInfo.InvariantCulture), count));
}
