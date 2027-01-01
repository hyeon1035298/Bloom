using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Addons;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A loose button isn't a pin. The standalone folder command can take only a Start menu shortcut in its place.
internal static class TaskbarShortcut
{
    private static readonly string[] Menus =
    [
        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
    ];

    public static AppEntry? Find(TaskbarPart part, TaskbarState state, IReadOnlyList<AppEntry> apps) =>
        Find(part, state, apps, Menus);

    internal static AppEntry? Find(TaskbarPart part, TaskbarState state, IReadOnlyList<AppEntry> apps, string[] menus)
    {
        string id = part.Name;
        if (part is not { Id: "app", Arrival: > 0 } || string.IsNullOrWhiteSpace(id) ||
            id.StartsWith("TaskbarFolders.", StringComparison.OrdinalIgnoreCase) ||
            state.Pinned.Any(p => Same(p.AppId, id))) return null;
        bool pathId = Path.IsPathFullyQualified(id) || id.StartsWith('{') && id.IndexOf("}\\", StringComparison.Ordinal) == 37;

        // A shared host is not a profile. A named app needs its own id, not the name of the exe or the window.
        bool Matches(AppEntry a)
        {
            if (a.Source != "lnk" || !a.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return false;
            if (!pathId) return a.AppId is not null ? Same(a.AppId, id) : Same(a.Id, "uwp:" + id);
            return a.AppId is null && a.Arguments is null && a.Target is { Length: > 0 } exe &&
                (Same(exe, id) || id.StartsWith('{') && Same(AppIds.Made(exe), id));
        }

        if (apps.Where(a => Matches(a) && menus.Any(m => m.Length > 0 && AppIds.IsInside(a.Path, m)))
            .Take(2).ToArray() is not [var app]) return null;
        if (pathId && apps.Any(a => a.AppId is null && a.Arguments is not null && Same(a.Target, app.Target))) return null;
        string file = app.Path;
        if (state.Pinned.Any(p => Same(p.Path, file)) ||
            state.Items.Values.Any(f => f.Apps.Any(a => Same(a.AppId, id) || Same(a.Path, file) || Same(a.File, Path.GetFileName(file)))))
            return null;

        // The app index survives a rename or replacement until its next rescan. Read only the one candidate.
        try
        {
            if (!Local(file) || app.Target is not { Length: > 0 } target ||
                !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Local(target)) return null;
            using var resolver = new LinkResolver();
            var link = resolver.Read(file);
            return Same(link.Target, target) && Same(link.AppId, app.AppId) && link.Arguments == app.Arguments ? app : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // Match the folder writer's fixed-drive, non-redirected source paths.
    private static bool Local(string path)
    {
        const int MaxPath = 260;
        if (path.Length is <= 3 or >= MaxPath || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            path[2] != '\\' || path.IndexOf(':', 2) >= 0 || !Same(Path.GetFullPath(path), path) ||
            new DriveInfo(path[..3]).DriveType != DriveType.Fixed || !File.Exists(path)) return false;
        for (string? at = path; at is { Length: > 3 }; at = Path.GetDirectoryName(at))
            if ((File.GetAttributes(at) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return false;
        return true;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
