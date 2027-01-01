using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;

namespace Bloom.Search;

/// What the right-hand pane shows for a row (file search, clipboard history): its name and a line about it, one big
/// preview and a few facts under it.
internal sealed class Detail
{
    public string? Title; // the pane's name for it (null: the row's own)
    public string? About; // the faint line under the name (null: the row's own second line)
    public string? Image; // a picture, fitted
    public string? Video; // played muted, looping; click pauses
    public string? Text; // text (clipboard text, the start of a text file)
    public bool Code; // a script, even if the only line in it is a path
    public string? Shell; // anything else: the shell's large thumbnail or icon
    public bool ShellIcon; // the icon, never a thumbnail: a folder, or a file that is not on this PC
    public bool Folder; // no picture of it, but what is in it (Inside)
    public Section? Inside; // … as rows, null where nothing is or it cannot be read
    public IconSpec? Icon; // when there is nothing to show (a glyph tile)
    public Brush? Fill; // a colour or gradient filling the whole preview
    public ColorShow? Show; // the colour view: what its stage shows (no pane there)
    public string? Symbol; // an emoji or symbol, drawn big
    public bool SymbolIsEmoji;
    public readonly List<(string label, string value)> Meta = new();

    /// A file with nothing in it to show: what stands under its icon instead of Meta (PlainFile). Its thumbnail, when the
    /// shell has one after all, is shown as any other's, with Meta.
    public List<(string label, string value)>? Plain;
    public Func<string?>? Opener; // … asks Windows for the app that opens it, null: none; not there for what runs itself

    public Detail Add(string label, string? value)
    {
        if (string.IsNullOrEmpty(value)) return this;
        Meta.Add((label, value));
        Plain?.Add((label, value));
        return this;
    }

    private static readonly HashSet<string> Pictures = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".ico", ".heic", ".avif", ".jxr" };
    private static readonly HashSet<string> Videos = new(StringComparer.OrdinalIgnoreCase) { ".mp4", ".m4v", ".mov", ".wmv", ".avi", ".mkv", ".webm", ".mpg", ".mpeg", ".3gp" };
    private static readonly HashSet<string> Texts = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".log", ".json", ".xml", ".csv", ".tsv", ".ini", ".cfg", ".conf", ".yaml", ".yml", ".toml", ".cs", ".js", ".ts", ".tsx", ".jsx",
        ".py", ".rs", ".go", ".java", ".c", ".h", ".cpp", ".hpp", ".css", ".scss", ".html", ".htm", ".ps1", ".bat", ".cmd", ".sh", ".sql", ".shader", ".hlsl",
        ".cginc", ".asmdef", ".meta", ".unity", ".prefab", ".mat", ".anim", ".controller", ".gitignore", ".editorconfig", ".srt", ".vtt",
    };

    /// Of those, what people write for people: the others are data and code, whose columns line up in one face.
    private static readonly HashSet<string> Prose = new(StringComparer.OrdinalIgnoreCase) { ".txt", ".md", ".srt", ".vtt" };

    /// No app opens these: they are one, or lead to one.
    private static readonly HashSet<string> Itself = new(StringComparer.OrdinalIgnoreCase) { ".exe", ".com", ".scr", ".lnk", ".url", ".appref-ms" };

    public static bool IsPicture(string path) => Pictures.Contains(Path.GetExtension(path));

    public static bool IsVideo(string path) => Videos.Contains(Path.GetExtension(path));

    /// A file or folder: what it is, where, when it changed, how big.
    public static Detail ForPath(string path, bool folder, long size = -1, DateTime? modified = null)
    {
        var d = new Detail();
        string ext = Path.GetExtension(path);
        bool away = !folder && IsAway(path);
        d.Folder = folder;
        if (folder || away) d.ShellIcon = true;
        else if (Pictures.Contains(ext) && ext is not ".heic" and not ".avif") d.Image = path;
        else if (Videos.Contains(ext)) d.Video = path;
        else if (Texts.Contains(ext)) (d.Text, d.Code) = (Head(path), !Prose.Contains(ext));
        d.Shell = path;
        string name = Path.GetFileName(path.TrimEnd('\\'));
        d.Title = name.Length > 0 ? name : path;
        d.About = folder ? Tr("폴더", "Folder") : ext.Length > 1 ? Tr($"{ext[1..].ToUpperInvariant()} 파일", $"{ext[1..].ToUpperInvariant()} file") : Tr("파일", "File");
        string? place = Path.GetDirectoryName(path.TrimEnd('\\')) is { } dir ? Bloom.App.Engine.Short(dir) : null;
        d.Add(Tr("위치", "Location"), place);
        try
        {
            if (folder)
            {
                var di = new DirectoryInfo(path);
                modified ??= di.Exists ? di.LastWriteTime : null;
            }
            else
            {
                var fi = new FileInfo(path);
                if (fi.Exists)
                {
                    if (size < 0) size = fi.Length;
                    modified ??= fi.LastWriteTime;
                }
            }
        }
        catch
        {
            /* no access: what Everything said stays */
        }
        string? changed = modified is { } m ? Bloom.App.Engine.WhenAt(m) : null, big = !folder && size >= 0 ? Bloom.App.Engine.Size(size) : null;
        d.Add(Tr("고친 때", "Modified"), changed);
        d.Add(Tr("크기", "Size"), big);
        if (folder || (d.Image ?? d.Video ?? d.Text) is not null) return d;
        d.Plain = [(Tr("종류", "File type"), (ext.Length > 1 ? Native.Win32.AssocKind(ext) : null) ?? d.About)];
        if (big is not null) d.Plain.Add((Tr("크기", "Size"), big));
        if (changed is not null) d.Plain.Add((Tr("고친 때", "Modified"), changed));
        if (place is not null) d.Plain.Add((Ui.PlainFile.FolderName, place));
        if (away) d.Add(Tr("상태", "Status"), Tr("아직 이 PC에 없음", "Not on this PC yet"));
        if (!Itself.Contains(ext)) d.Opener = () => ext.Length > 1 ? Native.Win32.AssocApp(ext) : null;
        return d;
    }

    /// Whether what is in the file or folder is not on this PC but with a cloud drive or in an archive: reading any of it
    /// makes Windows fetch it, which a look at a row must not.
    internal static bool IsAway(FileAttributes attributes)
    {
        const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000; // missing in .NET
        return (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;
    }

    internal static bool IsAway(string path)
    {
        try
        {
            return IsAway(File.GetAttributes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false; // gone or not open to Bloom: reading it finds that out too
        }
    }

    /// The first 6 KB of a text file (UTF-8, or the system code page when that fails).
    private static string? Head(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buf = new byte[6 * 1024];
            int n = fs.Read(buf, 0, buf.Length);
            if (Array.IndexOf(buf, (byte)0, 0, n) >= 0) return null; // binary after all
            try
            {
                // a character cut at the 6 KB mark is left off, so it doesn't turn a UTF-8 file into a code page one;
                // a file that ends inside the buffer is read to its last byte, where a broken end is a code page's
                int end = fs.Length > n ? n - Unfinished(buf, n) : n;
                return new System.Text.UTF8Encoding(false, true).GetString(buf, 0, end);
            }
            catch (System.Text.DecoderFallbackException)
            {
                return Bloom.Core.DocFile.Legacy().GetString(buf, 0, n);
            }
        }
        catch
        {
            return null;
        }
    }

    /// How many of the last bytes are the start of a UTF-8 character the end cuts off (0 to 3).
    private static int Unfinished(byte[] buf, int n)
    {
        for (int k = 1; k <= 3 && k <= n; k++)
        {
            byte b = buf[n - k];
            if ((b & 0xC0) == 0x80) continue; // a continuation byte: look further back for the lead
            int length = b >= 0xF0 ? 4 : b >= 0xE0 ? 3 : b >= 0xC0 ? 2 : 1;
            return length > k ? k : 0;
        }
        return 0;
    }
}
