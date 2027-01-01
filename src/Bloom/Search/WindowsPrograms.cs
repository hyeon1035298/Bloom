using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Bloom.Core;

namespace Bloom.Search;

/// A program of Windows typed by the name of its file ("sndvol", "lusrmgr.msc"), as Win+R takes it. Only one with a window: a
/// console program would be gone before anyone read it.
internal static class WindowsPrograms
{
    /// From this many letters on, so that a word being typed is not taken for a program at its first letters.
    private const int LeastTyped = 3;

    private const string IdStart = "tool:";
    private static readonly string[] Kinds = [".exe", ".msc", ".cpl"];
    private static readonly string[] Folders = [Environment.SystemDirectory, Environment.GetFolderPath(Environment.SpecialFolder.Windows)];

    /// The program `typed` names, unless one of `listed` starts it or has its name already.
    public static SysEntry? Typed(string typed, IEnumerable<object> listed)
    {
        typed = typed.Trim();
        if (typed.Length < LeastTyped || !typed.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) return null;
        string[] kinds = Kinds.Contains(Path.GetExtension(typed), StringComparer.OrdinalIgnoreCase) ? [""] : Kinds;
        if (kinds.Select(kind => Of(typed + kind)).FirstOrDefault(e => e is not null) is not { } found) return null;
        return listed.Any(other => other switch
        {
            AppEntry a => Same(Path.GetFileName(a.Target), found.Target) || Same(a.Name, found.Title),
            SysEntry s => Same(Path.GetFileName(s.Target), found.Target) || Same(s.Title, found.Title),
            _ => false,
        }) ? null : found;
    }

    /// One kept by its id (a favorite).
    public static SysEntry? Find(string id) => id.StartsWith(IdStart, StringComparison.Ordinal) ? Of(id[IdStart.Length..]) : null;

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static SysEntry? Of(string file)
    {
        if (file != Path.GetFileName(file) || Folders.Select(dir => Path.Combine(dir, file)).FirstOrDefault(File.Exists) is not { } path) return null;
        if (Path.GetExtension(file).Equals(".exe", StringComparison.OrdinalIgnoreCase) && !HasWindow(path)) return null;
        string name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 } about ? about : file;
        return new SysEntry
        {
            Id = IdStart + file.ToLowerInvariant(),
            Title = name,
            Subtitle = name == file ? Tr("Windows 도구", "Windows Tools") : file,
            Kind = "tool",
            Target = file,
            Match = new MatchTarget(name, [file]),
        };
    }

    /// Whether the program is made for a window, as its header says (subsystem 2; 3 is the console).
    private static bool HasWindow(string path)
    {
        const int headerAt = 0x3C, subsystemAt = 4 + 20 + 68, window = 2;
        try
        {
            using var r = new BinaryReader(File.OpenRead(path));
            r.BaseStream.Position = headerAt;
            r.BaseStream.Position = r.ReadInt32() + subsystemAt;
            return r.ReadUInt16() == window;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
