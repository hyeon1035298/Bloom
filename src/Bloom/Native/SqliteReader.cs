using System;
using System.IO;
using System.Threading;

namespace Bloom.Native;

/// Another program's database that is asked again and again for a while (T3 Code's state, while an add-on's cards show):
/// opened read only by the first read and kept open for the next ones, because a new connection reads the whole schema
/// first and that takes longer than most of what is asked. Closed once nothing was read for `idleMs`, so its owner finds
/// the file free.
internal sealed class SqliteReader(Func<string> file, int idleMs = 5000)
{
    private readonly Lock gate = new();
    private IntPtr db; // (gate, like the two below)
    private string? opened;
    private Timer? idle;

    /// `read` with the database open, one read at a time; false when it can't be opened (not there among them).
    public bool Read(Action<IntPtr> read)
    {
        lock (gate)
        {
            string now = file();
            if (opened != now) Close();
            if (db == IntPtr.Zero)
            {
                db = SystemSqlite.Open(now);
                if (db == IntPtr.Zero) return false;
                opened = now;
            }
            try
            {
                read(db);
                return true;
            }
            catch (InvalidDataException e) when (!SystemSqlite.InUse(e))
            {
                Close(); // not the tables expected, or damaged: the next read takes the file as it is then
                throw;
            }
            finally
            {
                idle ??= new Timer(static r => ((SqliteReader)r!).CloseIdle(), this, Timeout.Infinite, Timeout.Infinite);
                idle.Change(idleMs, Timeout.Infinite);
            }
        }
    }

    private void CloseIdle()
    {
        lock (gate) Close();
    }

    private void Close()
    {
        if (db != IntPtr.Zero) SystemSqlite.Close(db);
        (db, opened) = (IntPtr.Zero, null);
    }
}
