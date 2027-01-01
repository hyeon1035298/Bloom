using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Bloom.Native;

/// A receipt for one shell operation. Neither a path nor the time and length alone identify a file.
/// A copy across volumes, a merge into another folder or a link can't be followed this way.
internal sealed class FileUndo
{
    private readonly string original, current;
    private readonly Stamp moved;
    private readonly Identity parent;
    private readonly RecycledItem? bin;
    private bool used;

    private FileUndo(string original, string current, Stamp moved, Identity parent, RecycledItem? bin) =>
        (this.original, this.current, this.moved, this.parent, this.bin) = (original, current, moved, parent, bin);

    public static bool Track(string path, string to, Func<bool> change, out FileUndo? undo) =>
        Track(path, to, change, null, out undo);

    public static bool Recycle(string path, out FileUndo? undo, Func<bool>? stillSelected = null)
    {
        var bin = new RecycledItem(stillSelected);
        return Track(path, null, () => bin.Take(path), bin, out undo);
    }

    private static bool Track(string path, string? to, Func<bool> change, RecycledItem? bin, out FileUndo? undo)
    {
        undo = null;
        string original = Path.TrimEndingDirectorySeparator(path);
        if (!Path.IsPathFullyQualified(original) || original.StartsWith(@"\\", StringComparison.Ordinal)
            || Path.GetDirectoryName(original) is not { } folder
            || to is not null && !original.Equals(to, StringComparison.OrdinalIgnoreCase) && Path.Exists(to))
            return change();
        using var before = Open(original);
        using var home = Open(folder);
        var first = Read(before);
        var parent = Read(home);
        if (!change()) return false;
        if (first is null || parent is null) return true;
        // A successful recycle doesn't give a predictable path. Follow the open object, not a name
        // search in the bin, and restore through the exact shell item that the operation returned.
        to ??= bin?.PathOf(before);
        if (to is null || original == to) return true;
        using var now = Open(to);
        if (Read(now) is { } after && after.Id == first.Value.Id && after.Written == first.Value.Written
            && after.Created == first.Value.Created && Read(before) == after)
            undo = new FileUndo(original, to, after, parent.Value.Id, bin);
        return true;
    }

    public bool TryRestore()
    {
        if (used) return false;
        used = true;
        if (!original.Equals(current, StringComparison.OrdinalIgnoreCase) && Path.Exists(original)) return false;
        using var folder = Open(Path.GetDirectoryName(original)!, share: FileShare.ReadWrite);
        if (Read(folder)?.Id != parent) return false;
        // No writer, and for a direct rename no second rename between the check and the move.
        using var file = bin is null ? Open(current, DeleteAccess, FileShare.Read) : Open(current, 0, FileShare.Read | FileShare.Delete);
        if (Read(file) != moved) return false;
        if (bin is null) return Rename(file, original);
        if (!bin.Restore(original)) return false;
        using var restored = Open(original);
        return Read(restored)?.Id == moved.Id;
    }

    internal readonly record struct Stamp(Identity Id, long Created, long Written, long Changed, FileAttributes Attributes);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct Identity(ulong Volume, ulong Low, ulong High);

    [StructLayout(LayoutKind.Sequential)]
    private struct Basic
    {
        public long Created, Accessed, Written, Changed;
        public FileAttributes Attributes;
    }

    private const uint DeleteAccess = 0x10000, ReadAttributes = 0x80, BackupSemantics = 0x02000000, OpenReparsePoint = 0x00200000;

    private static SafeFileHandle Open(string path, uint access = 0, FileShare share = FileShare.ReadWrite | FileShare.Delete) =>
        CreateFileW(path, access | ReadAttributes, share, IntPtr.Zero, FileMode.Open, BackupSemantics | OpenReparsePoint, IntPtr.Zero);

    internal static Stamp? Read(string path)
    {
        using var handle = Open(path);
        return Read(handle);
    }

    internal static unsafe Stamp? Read(SafeFileHandle handle)
    {
        const int FileBasicInfo = 0, FileIdInfo = 18;
        Identity id;
        Basic info;
        if (handle.IsInvalid || !GetFileInformationByHandleEx(handle, FileIdInfo, &id, sizeof(Identity))
            || !GetFileInformationByHandleEx(handle, FileBasicInfo, &info, sizeof(Basic))
            || (info.Attributes & FileAttributes.ReparsePoint) != 0 || id.Low == 0 && id.High == 0) return null;
        return new Stamp(id, info.Created, info.Written, info.Changed, info.Attributes);
    }

    private static unsafe bool Rename(SafeFileHandle file, string to)
    {
        // FILE_RENAME_INFO: ReplaceIfExists stays false, RootDirectory null for the full name.
        const int FileRenameInfo = 3;
        int lengthAt = 2 * IntPtr.Size;
        byte[] info = new byte[lengthAt + sizeof(int) + (to.Length + 1) * sizeof(char)];
        BitConverter.TryWriteBytes(info.AsSpan(lengthAt), to.Length * sizeof(char));
        MemoryMarshal.AsBytes(to.AsSpan()).CopyTo(info.AsSpan(lengthAt + sizeof(int)));
        fixed (byte* data = info) return SetFileInformationByHandle(file, FileRenameInfo, data, info.Length);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, IntPtr security, FileMode disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll")]
    private static extern unsafe bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, void* buffer, int size);

    [DllImport("kernel32.dll")]
    private static extern unsafe bool SetFileInformationByHandle(SafeFileHandle file, int kind, void* buffer, int size);
}
