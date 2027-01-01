using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Bloom.Native;

/// Windows' own SQLite (winsqlite3.dll, no package), for reading another program's database: Windows' notification
/// store (WindowsToasts), T3 Code's list of threads (Ai.T3Threads), a browser's site icons (Browser.ProfileFavicons) and
/// Antigravity's conversations (Ai.AntigravityLog).
/// Read only, never written.
internal static partial class SystemSqlite
{
    private const int OpenReadOnly = 0x01, OpenUri = 0x40;
    private const int Row = 100, Done = 101;
    private const int Busy = 5, Locked = 6; // SQLITE_BUSY, SQLITE_LOCKED (the low byte of an extended code)
    private const string CodeKey = "sqlite"; // Exception.Data: the result code of the call that failed
    private static readonly IntPtr Transient = new(-1); // SQLITE_TRANSIENT: SQLite copies a bound text at once

    /// `read` with the database at `file` open read only, waiting up to `busyMs` while it is busy; false when it can't
    /// be opened. `immutable` reads the file as it is on the disk, taking no lock and leaving its journal alone: for a
    /// database another program holds locked while it runs (a browser's), where a plain open reads nothing.
    public static bool ReadOnly(string file, Action<IntPtr> read, bool immutable = false, int busyMs = 500)
    {
        IntPtr db = Open(file, immutable, busyMs);
        if (db == IntPtr.Zero) return false;
        try
        {
            read(db);
            return true;
        }
        finally
        {
            Close(db);
        }
    }

    /// A connection as ReadOnly opens it, for one that keeps it (SqliteReader); zero when the database can't be opened.
    public static IntPtr Open(string file, bool immutable = false, int busyMs = 500)
    {
        int flags = immutable ? OpenReadOnly | OpenUri : OpenReadOnly;
        if (sqlite3_open_v2(immutable ? ImmutableUri(file) : file, out IntPtr db, flags, IntPtr.Zero) != 0)
        {
            _ = sqlite3_close(db);
            return IntPtr.Zero;
        }
        _ = sqlite3_busy_timeout(db, busyMs);
        return db;
    }

    public static void Close(IntPtr db) => _ = sqlite3_close(db);

    /// `file:///C:/…?immutable=1` (a share's `\\server\share\…` as `file:////server/share/…`, the one form SQLite opens),
    /// with the characters a URI gives a meaning to escaped (SQLite decodes %HH).
    internal static string ImmutableUri(string file)
    {
        string path = Path.GetFullPath(file);
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) path = @"\\" + path[8..]; // long-path forms: the plain path
        else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
        var sb = new StringBuilder(path.StartsWith(@"\\", StringComparison.Ordinal) ? "file://" : "file:///");
        foreach (char c in path)
            sb.Append(c switch
            {
                '\\' => "/",
                '%' => "%25",
                '?' => "%3f",
                '#' => "%23",
                _ => c.ToString(),
            });
        return sb.Append("?immutable=1").ToString();
    }

    /// Each row of `sql`; InvalidDataException with SQLite's words when it doesn't prepare or a step fails (busy, locked,
    /// damaged: the rows given so far are not all there are).
    public static void Query(IntPtr db, string sql, Action<IntPtr> row)
    {
        if (sqlite3_prepare_v2(db, sql, -1, out IntPtr s, IntPtr.Zero) is var rc and not 0) throw Failed(db, rc);
        try
        {
            int step;
            while ((step = sqlite3_step(s)) == Row) row(s);
            if (step != Done) throw Failed(db, step);
        }
        finally
        {
            _ = sqlite3_finalize(s);
        }
    }

    /// `sql` prepared once and run for each text given as its ?1, `row` called with that text and each row it gives.
    /// InvalidDataException with SQLite's words when it doesn't prepare or a step fails (busy, locked, damaged; InUse
    /// tells the first two apart).
    public static void Each(IntPtr db, string sql, IEnumerable<string> args, Action<string, IntPtr> row) =>
        Each(db, sql, args, (s, a) => sqlite3_bind_text(s, 1, a, -1, Transient), row);

    /// The same with a number as ?1.
    public static void Each(IntPtr db, string sql, IEnumerable<long> args, Action<long, IntPtr> row) =>
        Each(db, sql, args, (s, a) => sqlite3_bind_int64(s, 1, a), row);

    private static void Each<T>(IntPtr db, string sql, IEnumerable<T> args, Func<IntPtr, T, int> bind, Action<T, IntPtr> row)
    {
        if (sqlite3_prepare_v2(db, sql, -1, out IntPtr s, IntPtr.Zero) is var rc and not 0) throw Failed(db, rc);
        try
        {
            foreach (var a in args)
            {
                _ = sqlite3_reset(s);
                if (bind(s, a) is var bound and not 0) throw Failed(db, bound);
                int step;
                while ((step = sqlite3_step(s)) == Row) row(a, s);
                if (step != Done) throw Failed(db, step);
            }
        }
        finally
        {
            _ = sqlite3_finalize(s);
        }
    }

    /// The failure of a call that gave `rc`: SQLite's words, and the code for InUse.
    private static InvalidDataException Failed(IntPtr db, int rc)
    {
        var e = new InvalidDataException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
        e.Data[CodeKey] = rc;
        return e;
    }

    /// Whether a failure of Query or Each was another connection holding the database (busy or locked), not a file that
    /// isn't such a database or is damaged.
    public static bool InUse(InvalidDataException e) => e.Data[CodeKey] is int rc && (rc & 0xFF) is Busy or Locked;

    public static long Int64(IntPtr row, int col) => sqlite3_column_int64(row, col);

    public static string? Text(IntPtr row, int col) => sqlite3_column_text(row, col) is var p && p != IntPtr.Zero ? Marshal.PtrToStringUTF8(p) : null;

    /// A blob column read as UTF-8 text ("" when empty).
    public static string BlobText(IntPtr row, int col)
    {
        int size = sqlite3_column_bytes(row, col);
        IntPtr blob = sqlite3_column_blob(row, col);
        return size > 0 && blob != IntPtr.Zero ? Marshal.PtrToStringUTF8(blob, size) : "";
    }

    /// A blob column's bytes; null when it is empty or longer than `max`.
    public static byte[]? Blob(IntPtr row, int col, int max)
    {
        IntPtr blob = sqlite3_column_blob(row, col);
        int size = sqlite3_column_bytes(row, col); // after the blob: asking its size first may convert it
        if (blob == IntPtr.Zero || size <= 0 || size > max) return null;
        var bytes = new byte[size];
        Marshal.Copy(blob, bytes, 0, size);
        return bytes;
    }

    /// A blob column's bytes where SQLite keeps them, not copied (a conversation's blobs run to megabytes): valid only
    /// inside the row callback; empty for NULL or an empty blob.
    public static unsafe ReadOnlySpan<byte> BlobSpan(IntPtr row, int col)
    {
        IntPtr blob = sqlite3_column_blob(row, col);
        int size = sqlite3_column_bytes(row, col);
        return blob == IntPtr.Zero || size <= 0 ? [] : new ReadOnlySpan<byte>((void*)blob, size);
    }

    [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)] private static partial int sqlite3_open_v2(string file, out IntPtr db, int flags, IntPtr vfs);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_close(IntPtr db);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_busy_timeout(IntPtr db, int ms);
    [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)] private static partial int sqlite3_prepare_v2(IntPtr db, string sql, int bytes, out IntPtr stmt, IntPtr tail);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_step(IntPtr stmt);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_reset(IntPtr stmt);
    [LibraryImport("winsqlite3.dll", StringMarshalling = StringMarshalling.Utf8)] private static partial int sqlite3_bind_text(IntPtr stmt, int index, string text, int bytes, IntPtr destructor);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_bind_int64(IntPtr stmt, int index, long value);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_finalize(IntPtr stmt);
    [LibraryImport("winsqlite3.dll")] private static partial long sqlite3_column_int64(IntPtr stmt, int col);
    [LibraryImport("winsqlite3.dll")] private static partial IntPtr sqlite3_column_text(IntPtr stmt, int col);
    [LibraryImport("winsqlite3.dll")] private static partial IntPtr sqlite3_column_blob(IntPtr stmt, int col);
    [LibraryImport("winsqlite3.dll")] private static partial int sqlite3_column_bytes(IntPtr stmt, int col);
    [LibraryImport("winsqlite3.dll")] private static partial IntPtr sqlite3_errmsg(IntPtr db);
}
