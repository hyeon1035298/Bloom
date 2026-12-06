using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Bloom.Lab;

/// Which Chromium browser the headless service drives: the first of Edge, Chrome, Brave and Chromium that is installed.
/// Each is looked for by its registered App Paths entry (machine and user), then in its usual folders in Program Files and
/// the user's local programs.
internal static class BrowserLocator
{
    private const string AppPaths = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";

    /// A browser to look for: its name, its exe, and the folders (below a Program Files or Local folder) that hold it.
    /// A folder ending in `\*` holds one folder per version, the newest used.
    private sealed record Kind(string Name, string Exe, string[] Folders);

    // Edge first: it ships with Windows. The others only when no Edge is installed.
    private static readonly Kind[] Kinds =
    [
        new("Microsoft Edge", "msedge.exe", [@"Microsoft\Edge\Application", @"Microsoft\EdgeCore\*"]),
        new("Google Chrome", "chrome.exe", [@"Google\Chrome\Application"]),
        new("Brave", "brave.exe", [@"BraveSoftware\Brave-Browser\Application"]),
        new("Chromium", "chrome.exe", [@"Chromium\Application"]),
    ];

    private static readonly Lazy<BrowserInfo?> Found = new(Search);

    /// A browser name that restricts the search to it (for checking one browser at a time); null: the usual order.
    internal static string? Only { get; set; }

    /// The browser to drive, or null when this PC has none of them. Looked for once (unless `Only` is set).
    public static BrowserInfo? Find() => Only is null ? Found.Value : Search();

    private static BrowserInfo? Search()
    {
        foreach (var kind in Kinds.Where(k => Only is null || k.Name.Contains(Only, StringComparison.OrdinalIgnoreCase)))
            if (Candidates(kind).FirstOrDefault(File.Exists) is { } exe) return new BrowserInfo(kind.Name, exe);
        return null;
    }

    private static IEnumerable<string> Candidates(Kind kind)
    {
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            if (Registered(hive, view, kind.Exe) is { } registered) yield return registered;
        foreach (var root in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.LocalApplicationData })
            foreach (string folder in kind.Folders)
                foreach (string dir in Expand(Path.Combine(Environment.GetFolderPath(root), folder)))
                    yield return Path.Combine(dir, kind.Exe);
    }

    private static string? Registered(RegistryHive hive, RegistryView view, string exe)
    {
        try
        {
            using var key = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(AppPaths + exe);
            return key?.GetValue(null) as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// `folder` itself, or for one ending in `\*` its version folders, the highest version first.
    private static IEnumerable<string> Expand(string folder)
    {
        if (!folder.EndsWith(@"\*", StringComparison.Ordinal)) return [folder];
        string root = folder[..^2];
        if (!Directory.Exists(root)) return [];
        return Directory.EnumerateDirectories(root)
            .Select(dir => (dir, version: Version.TryParse(Path.GetFileName(dir), out var v) ? v : null))
            .Where(e => e.version is not null)
            .OrderByDescending(e => e.version)
            .Select(e => e.dir);
    }
}
