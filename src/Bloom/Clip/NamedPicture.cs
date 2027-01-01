using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Bloom.Core;

namespace Bloom.Clip;

/// A picture of the clipboard history as a file for other programs. The history keeps it under its hash, a name that
/// would land in the user's folder; the copy, in a folder of its own beside it, is called as a capture is ("Bloom
/// 2026-12-27 203015.png"). A program may read it long after the drop, or link to it, so it stays as long as its entry.
internal static partial class NamedPicture
{
    /// null when the picture is gone.
    public static string? Of(ClipEntry e)
    {
        string kept = ClipboardHistory.ImagePath(e);
        if (FolderOf(kept) is not { } folder) return null;
        string named = Path.Combine(folder, CaptureFolder.FileName(e.CopiedAt));
        try
        {
            var picture = new FileInfo(kept);
            if (!picture.Exists) return null;
            Directory.CreateDirectory(folder);
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return null;
            var copy = new FileInfo(named);
            if (copy.Exists)
            {
                if (copy.Length == picture.Length && copy.LastWriteTimeUtc == picture.LastWriteTimeUtc) return named;
                named = CaptureFolder.FreeFile(folder, e.CopiedAt); // a program saved its changes there: they stay
            }
            picture.CopyTo(named);
            return named;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException)
        {
            Log.Error("clipboard picture copy", x);
            return null;
        }
    }

    /// The copies of the picture kept at `kept`, which the history no longer has.
    public static void Forget(string kept)
    {
        if (FolderOf(kept) is not { } folder || !Directory.Exists(folder) || (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0) return;
        // Another program can leave a project or a sidecar beside an opened picture. Those are not copies.
        foreach (string file in Directory.EnumerateFiles(folder, "*.png"))
            if (CopyName().IsMatch(Path.GetFileName(file))) File.Delete(file);
        if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
    }

    private static string? FolderOf(string kept) => ClipboardHistory.PictureFile(Path.GetFileName(kept)) ? Path.ChangeExtension(kept, null) : null;

    [GeneratedRegex(@"\ABloom [0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{6}(?: \([0-9]+\))?\.png\z")]
    private static partial Regex CopyName();
}
