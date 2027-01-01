using System;
using System.Collections.Generic;
using System.IO;
using Bloom.Core;

namespace Bloom.Board.Core;

/// An open board: the reducer holding its state, this peer's clock, op factory and undo stack, and the log. Every op
/// that changes the board is appended to ops.jsonl; every CompactionThreshold ops, on SaveSnapshot and on Close the
/// state is written to board.json and the log started again. A crash between the two only replays ops already in
/// board.json, which changes nothing. Safe to call from any thread.
internal sealed class BoardSession
{
    private readonly object gate = new();
    private readonly BoardStore store;
    private string snapshotHash;
    private DateTime snapshotTime;
    private List<BoardOp>? unlogged;
    private bool superseded;
    private bool passwordsOnDisk;
    private bool closed;

    internal BoardSession(BoardStore store, string dir, BoardDoc doc, IReadOnlyList<BoardOp> tail, string actorId, string snapshotHash)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(actorId);
        this.store = store;
        Dir = Path.GetFullPath(dir);
        this.snapshotHash = snapshotHash;
        snapshotTime = File.GetLastWriteTimeUtc(SnapshotPath);
        ActorId = actorId;
        Reducer = new BoardReducer(doc);
        Reducer.ApplyAll(tail);
        if (Reducer.RemovedPasswords)
        {
            passwordsOnDisk = true;
            store.NotePasswordCleanup(Id);
        }
        PendingOps = tail.Count;
        Clock = new Hlc();
        Clock.Receive(Reducer.MaxHlc);
        Ops = new BoardOpFactory(Clock, actorId);
        History = new BoardUndoStack(Clock, actorId);
    }

    public string Id => Reducer.BoardId;

    public string Dir { get; }

    public string ActorId { get; }

    public Hlc Clock { get; }

    /// Makes this peer's ops (stamped by Clock).
    public BoardOpFactory Ops { get; }

    public BoardUndoStack History { get; }

    /// Read under the session's lock (Snapshot), or from the thread that owns the session.
    public BoardReducer Reducer { get; }

    /// Ops in ops.jsonl not yet in board.json.
    public int PendingOps { get; private set; }

    /// A failed append must be repeatable even if another session compacts before this one can retry.
    public bool Unsaved => unlogged is not null;

    public bool IsClosed
    {
        get
        {
            lock (gate) return closed;
        }
    }

    public string OpsPath => Path.Combine(Dir, BoardStore.OpsFileName);

    private string SnapshotPath => Path.Combine(Dir, BoardStore.BoardFileName);

    /// The board as it stands, a fresh copy.
    public BoardDoc Snapshot()
    {
        lock (gate) return Reducer.Snapshot();
    }

    /// Ops from elsewhere (a peer, a guest, the board MCP): far-future clocks and host-only field writes are filtered,
    /// then applied and logged; not on this peer's undo stack. Returns the ops that were new.
    public List<BoardOp> AppendOps(IEnumerable<BoardOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (gate)
        {
            ThrowIfClosed();
            var applied = new List<BoardOp>();
            foreach (var raw in ops)
            {
                if (raw is null || !raw.IsWellFormed) continue;
                if (!Hlc.IsWithinFutureDrift(raw.Hlc, nowMs))
                {
                    Bloom.Core.Log.Write("[board] remote op dropped: future clock drift from " + raw.ActorId);
                    continue;
                }
                if (BoardAssets.StripInboundOp(raw) is not { } clean) continue;
                if (!Reducer.Apply(clean, out bool changed, out var accepted)) continue;
                if (changed && clean.ActorId != ActorId) History.Supersede(accepted);
                Clock.Receive(clean.Hlc);
                applied.Add(accepted);
            }
            Persist(applied);
            return applied;
        }
    }

    /// This peer's own ops (made with Ops): applied, logged and put on the undo stack, one step per BatchId.
    public List<BoardOp> AppendLocal(IReadOnlyList<BoardOp> ops)
    {
        lock (gate)
        {
            ThrowIfClosed();
            var applied = History.Apply(Reducer, ops);
            Persist(applied);
            return applied;
        }
    }

    /// Takes back this peer's last step; returns the ops that did it (to send to peers).
    public List<BoardOp> Undo()
    {
        lock (gate)
        {
            ThrowIfClosed();
            var done = History.Undo(Reducer);
            Persist(done);
            return done;
        }
    }

    public List<BoardOp> Redo()
    {
        lock (gate)
        {
            ThrowIfClosed();
            var done = History.Redo(Reducer);
            Persist(done);
            return done;
        }
    }

    /// Writes the board to board.json now and starts the log again.
    public void SaveSnapshot()
    {
        lock (gate)
        {
            ThrowIfClosed();
            Compact(requested: true);
        }
    }

    /// Saves what the log holds into board.json; the session can't be used after.
    public void Close()
    {
        lock (gate)
        {
            if (closed) return;
            // The manager releases this opening even on an I/O error. Its copy workers must
            // not publish into a later opening of the same folder.
            closed = true;
            if (PendingOps > 0 || Unsaved || passwordsOnDisk) Compact();
        }
    }

    private void Persist(List<BoardOp> ops)
    {
        if (ops.Count == 0) return;
        if (unlogged is null) unlogged = ops;
        else unlogged.AddRange(ops);
        using (var stream = new FileStream(OpsPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
        {
            var stamp = File.GetLastWriteTimeUtc(SnapshotPath);
            if (stamp != snapshotTime)
            {
                CheckBoard();
                snapshotTime = stamp;
            }
            // Another writer may have stopped partway through a line since our last append.
            Json.AppendLine(stream, string.Join('\n', unlogged.ConvertAll(BoardJson.OpLine)));
        }
        PendingOps += unlogged.Count;
        unlogged = null;
        if (superseded) return;
        if (PendingOps >= store.CompactionThreshold) Compact();
        else if (passwordsOnDisk)
            try { Compact(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The edit itself is in the log. The next one tries to write the old values out again.
                Bloom.Core.Log.Error("board password cleanup", e);
            }
    }

    /// An append can follow another snapshot of this board, never one of a different board.
    private void CheckBoard()
    {
        try { _ = BoardStore.ReadDoc(Dir, Id); }
        catch (InvalidDataException e) { throw new IOException("The board changed on disk.", e); }
    }

    private void Compact(bool requested = false)
    {
        BoardDoc doc;
        // Serialize snapshot publishers even if a backup denies all access to the log. The
        // separate log handle excludes new appends only when the tail can actually be folded.
        using (Json.ReadRetrying(() => new FileStream(SnapshotPath + ".saving", FileMode.CreateNew, FileAccess.Write,
                   FileShare.None, 1, FileOptions.DeleteOnClose)))
        using (var log = LogForSnapshot())
        {
            if (BoardAssets.HashFile(SnapshotPath) != snapshotHash)
            {
                // A different snapshot won. Never replace it with a stale view, nor truncate its
                // log. On this same board only, leave any missed edits for the next opening.
                CheckBoard();
                superseded = true;
                if (unlogged is not null)
                {
                    if (log?.CanWrite != true) throw new IOException("The board log is held.");
                    Json.AppendLine(log, string.Join('\n', unlogged.ConvertAll(BoardJson.OpLine)));
                    log.Flush(flushToDisk: true);
                    PendingOps += unlogged.Count;
                    unlogged = null;
                }
                if (requested) throw new IOException("The board changed on disk.");
                return;
            }
            if (log is not null)
            {
                foreach (var op in BoardStore.ReadOps(Dir, preserveBroken: true))
                {
                    if (!Reducer.Apply(op, out bool changed, out var accepted)) continue;
                    if (changed) History.Supersede(accepted);
                    Clock.Receive(op.Hlc);
                }
            }
            doc = Reducer.Snapshot();
            snapshotHash = BoardStore.WriteDoc(Dir, doc, snapshotHash);
            snapshotTime = File.GetLastWriteTimeUtc(SnapshotPath);
            superseded = false;
            unlogged = null;
            if (log?.CanWrite == true)
            {
                log.SetLength(0);
                passwordsOnDisk = false;
            }
            PendingOps = 0;
        }
        store.UpdateIndex(doc, Dir);
    }

    private FileStream? LogForSnapshot()
    {
        try { return Json.ReadRetrying(HoldLog); }
        catch (Exception e) when (closed && (Unsaved || passwordsOnDisk) && e is IOException or UnauthorizedAccessException)
        {
            // A final edit exists only in memory. Save it against the unchanged snapshot but
            // leave the entire unread log in place for replay, including any other writer's ops.
            return null;
        }
    }

    private FileStream HoldLog()
    {
        try { return new FileStream(OpsPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A backup can let us exclude writers without letting us truncate. Still save edits
            // that never made it into the log; replaying the same ops on the snapshot is safe.
            return new FileStream(OpsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
    }

    internal void PublishAsset(Action publish)
    {
        lock (gate)
        {
            ThrowIfClosed();
            publish();
        }
    }

    private void ThrowIfClosed() => ObjectDisposedException.ThrowIf(closed, this);
}
