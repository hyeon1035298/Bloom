using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Bloom.Board.Core;

/// An open board: the reducer holding its state, this peer's clock, op factory and undo stack, and the log. Every op
/// that changes the board is appended to ops.jsonl; every CompactionThreshold ops, on SaveSnapshot and on Close the
/// state is written to board.json and the log started again. A crash between the two only replays ops already in
/// board.json, which changes nothing. Safe to call from any thread.
internal sealed class BoardSession
{
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly object gate = new();
    private readonly BoardStore store;
    private bool tailChecked;
    private bool closed;

    internal BoardSession(BoardStore store, string dir, BoardDoc doc, IReadOnlyList<BoardOp> tail, string actorId)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrEmpty(actorId);
        this.store = store;
        Dir = Path.GetFullPath(dir);
        ActorId = actorId;
        Reducer = new BoardReducer(doc);
        Reducer.ApplyAll(tail);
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

    public bool IsClosed
    {
        get
        {
            lock (gate) return closed;
        }
    }

    public string OpsPath => Path.Combine(Dir, BoardStore.OpsFileName);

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
                if (!Reducer.Apply(clean)) continue;
                Clock.Receive(clean.Hlc);
                applied.Add(clean);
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
            Compact();
        }
    }

    /// Saves what the log holds into board.json; the session can't be used after.
    public void Close()
    {
        lock (gate)
        {
            if (closed) return;
            if (PendingOps > 0) Compact();
            closed = true;
        }
    }

    private void Persist(List<BoardOp> ops)
    {
        if (ops.Count == 0) return;
        var text = new StringBuilder();
        if (!tailChecked)
        {
            tailChecked = true;
            if (EndsCut()) text.Append('\n'); // a line a crash cut short stays on its own line
        }
        foreach (var op in ops) text.Append(BoardJson.OpLine(op)).Append('\n');
        byte[] bytes = Utf8.GetBytes(text.ToString());
        using (var stream = new FileStream(OpsPath, FileMode.Append, FileAccess.Write, FileShare.Read))
            stream.Write(bytes, 0, bytes.Length); // one write per call, so a crash cuts at most the last line
        PendingOps += ops.Count;
        if (PendingOps >= store.CompactionThreshold) Compact();
    }

    /// The log doesn't end in a line break.
    private bool EndsCut()
    {
        var info = new FileInfo(OpsPath);
        if (!info.Exists || info.Length == 0) return false;
        using var stream = new FileStream(OpsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Seek(-1, SeekOrigin.End);
        return stream.ReadByte() != '\n';
    }

    private void Compact()
    {
        BoardDoc doc = Reducer.Snapshot();
        BoardStore.WriteDoc(Dir, doc);
        if (File.Exists(OpsPath)) File.WriteAllBytes(OpsPath, Array.Empty<byte>());
        PendingOps = 0;
        tailChecked = true;
        store.UpdateIndex(doc, Dir);
    }

    private void ThrowIfClosed() => ObjectDisposedException.ThrowIf(closed, this);
}
