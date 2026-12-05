using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Bloom.Native;

/// Windows' own SQLite (winsqlite3.dll, no package), for reading another program's database: Windows' notification
/// store (WindowsToasts), T3 Code's list of threads (Ai.T3Threads) and a browser's site icons (Browser.ProfileFavicons).
/// Read only, never written.
internal static partial class SystemSqlite
{
    private const int OpenReadOnly = 0x01, OpenUri = 0x40;
    private const int Row = 100, Done = 101;
    private static readonly IntPtr Transient = new(-1); // SQLITE_TRANSIENT: SQLite copies a bound text at once

    /// `read` with the database at `file` open read only, waiting up to `busyMs` while it is busy; false when it can't
    /// be opened. `immutable` reads the file as it is on the disk, taking no lock and leaving its journal alone: for a
    /// database another program holds locked while it runs (a browser's), where a plain open reads nothing.
    public static bool ReadOnly(string file, Action<IntPtr> read, bool immutable = false, int busyMs = 500)
    {
        int flags = immutable ? OpenReadOnly | OpenUri : OpenReadOnly;
        if (sqlite3_open_v2(immutable ? ImmutableUri(file) : file, out IntPtr db, flags, IntPtr.Zero) != 0)
        {
            _ = sqlite3_close(db);
            return false;
        }
        try
        {
            _ = sqlite3_busy_timeout(db, busyMs);
            read(db);
            return true;
        }
        finally
        {
            _ = sqlite3_close(db);
        }
    }

    /// `file:///C:/…?immutable=1`, with the characters a URI gives a meaning to escaped (SQLite decodes %HH).
    internal static string ImmutableUri(string file)
    {
        var sb = new StringBuilder("file:///");
        foreach (char c in Path.GetFullPath(file))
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

    /// Each row of `sql`; InvalidDataException with SQLite's words when it doesn't prepare.
    public static void Query(IntPtr db, string sql, Action<IntPtr> row)
    {
        if (sqlite3_prepare_v2(db, sql, -1, out IntPtr s, IntPtr.Zero) != 0) throw new InvalidDataException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
        try
        {
            while (sqlite3_step(s) == Row) row(s);
        }
        finally
        {
            _ = sqlite3_finalize(s);
        }
    }

    /// `sql` prepared once and run for each text given as its ?1, `row` called with that text and each row it gives.
    /// InvalidDataException with SQLite's words when it doesn't prepare or a step fails (busy, locked, damaged).
    public static void Each(IntPtr db, string sql, IEnumerable<string> args, Action<string, IntPtr> row) =>
        Each(db, sql, args, (s, a) => sqlite3_bind_text(s, 1, a, -1, Transient), row);

    /// The same with a number as ?1.
    public static void Each(IntPtr db, string sql, IEnumerable<long> args, Action<long, IntPtr> row) =>
        Each(db, sql, args, (s, a) => sqlite3_bind_int64(s, 1, a), row);

    private static void Each<T>(IntPtr db, string sql, IEnumerable<T> args, Func<IntPtr, T, int> bind, Action<T, IntPtr> row)
    {
        if (sqlite3_prepare_v2(db, sql, -1, out IntPtr s, IntPtr.Zero) != 0) throw new InvalidDataException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
        try
        {
            foreach (var a in args)
            {
                _ = sqlite3_reset(s);
                if (bind(s, a) != 0) throw new InvalidDataException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
                int step;
                while ((step = sqlite3_step(s)) == Row) row(a, s);
                if (step != Done) throw new InvalidDataException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
            }
        }
        finally
        {
            _ = sqlite3_finalize(s);
        }
    }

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
