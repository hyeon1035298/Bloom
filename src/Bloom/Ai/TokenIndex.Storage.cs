using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Bloom.Ai;

internal sealed partial class TokenIndex
{
    /// Only the final state of a changed row goes in the journal, even when a thousand lines added to it.
    /// Dropping old sessions renumbers the sums, so that checkpoint replaces the summary tables together.
    private sealed class Changes(int models)
    {
        public int Models { get; private set; } = models;
        public readonly HashSet<int> Sessions = [];
        public readonly HashSet<Cell> Cells = [];
        public readonly HashSet<ulong> Open = [];
        public readonly List<ulong> Keys = []; // Add already rejected any key in seen
        public readonly HashSet<string> Files = new(StringComparer.OrdinalIgnoreCase);
        public bool Renumbered;

        public void Reset(int count)
        {
            Models = count;
            Sessions.Clear();
            Cells.Clear();
            Open.Clear();
            Keys.Clear();
            Files.Clear();
            Renumbered = false;
        }
    }

    private Changes? changes;
    private int forgottenBefore;
    internal TokenCatalog? Catalog { get; private set; }
    internal long DeferredBytes { get; set; }

    internal void Track()
    {
        // Never pack unsaved rows: a failed append needs their hours again for the retry.
        if (changes is not null && !Complete && seen.Count >= TokenKeyRun.Minimum)
        {
            TokenKeyRun.Pack(saved, seen);
            seen.Clear();
        }
        // Reuse the scratch tables across checkpoints, but not across completed passes.
        if (changes is not null && !Complete) changes.Reset(models.Count);
        else changes = new Changes(models.Count);
        DeferredBytes = 0;
    }

    internal void FileChanged(string id) => changes?.Files.Add(id);

    internal void RemoveFile(string id)
    {
        Catalog?.Take(id, out _, out _);
        Files.Remove(id);
        FileChanged(id);
    }

    /// A different size, time or path, or a database to join with its -wal: bring just this row into memory.
    /// Return the previous path only if this listing already met it (two copies of a rollout).
    internal TokenFile? Expand(string id)
    {
        if (Catalog is not { } catalog || !catalog.Take(id, out int row, out bool listed)) return null;
        using var reader = new BinaryReader(catalog.Image.Stream, Encoding.UTF8, leaveOpen: true);
        var state = ReadFile(reader, catalog.Open(row));
        Files[id] = state;
        return listed ? state : null;
    }

    internal static TokenIndex ReadBase(TokenImage image, BinaryReader reader)
    {
        var index = new TokenIndex { Complete = reader.ReadBoolean(), forgottenBefore = reader.ReadInt32() };
        index.ReadSummary(reader);
        index.Catalog = new TokenCatalog(image, reader);
        return index;
    }

    internal void WriteBase(BinaryWriter writer)
    {
        writer.Write(Complete);
        writer.Write(forgottenBefore);
        WriteSummary(writer);
        WriteKeys(writer);
        writer.Write(FileCount);
        Catalog?.CopyRows(writer);
        using var row = new MemoryStream();
        using var data = new BinaryWriter(row);
        foreach (var (id, file) in Files)
        {
            row.Position = 0;
            WriteText(data, id);
            WriteText(data, file.Path == id ? "" : file.Path);
            WriteFile(data, file);
            writer.Write((int)row.Position);
            writer.Write(row.GetBuffer(), 0, (int)row.Position);
        }

        static void WriteText(BinaryWriter data, string text)
        {
            var bytes = MemoryMarshal.AsBytes(text.AsSpan());
            data.Write(bytes.Length);
            data.Write(bytes);
        }
    }

    private IEnumerable<TokenCatalog.Entry> Additions()
    {
        foreach (var (key, hour) in seen) yield return new(key, hour);
        foreach (var run in saved)
            foreach (var pair in run.Keys)
                if (pair.Hour >= forgottenBefore) yield return pair;
    }

    /// The base's keys never enter a dictionary. Sort the additions once and merge in key order, dropping
    /// expired pairs on the way. The journal remembers the cutoff until this fold.
    private void WriteKeys(BinaryWriter writer)
    {
        var added = new TokenCatalog.Entry[AddedCount];
        int n = 0;
        foreach (var pair in Additions()) added[n++] = pair;
        Array.Sort(added, static (a, b) => a.Key.CompareTo(b.Key));
        writer.Write(SeenCount);
        int at = 0;
        if (Catalog is not null)
            foreach (var pair in Catalog.Keys)
            {
                if (pair.Hour < forgottenBefore) continue;
                while (at < n && added[at].Key < pair.Key) Write(added[at++]);
                Write(pair);
            }
        while (at < n) Write(added[at++]);

        void Write(TokenCatalog.Entry pair)
        {
            writer.Write(pair.Key);
            writer.Write(pair.Hour);
        }
    }

    private void WriteSummary(BinaryWriter writer)
    {
        WriteModels(writer, 0);
        writer.Write(sessions.Count);
        foreach (var s in sessions) WriteSession(writer, s);
        writer.Write(cells.Count);
        foreach (var (cell, counts) in cells)
        {
            WriteCell(writer, cell);
            WriteCounts(writer, counts);
        }
        writer.Write(open.Count);
        foreach (var (key, applied) in open)
        {
            writer.Write(key);
            WriteCell(writer, applied.Cell);
            WriteCounts(writer, applied.Most);
        }
    }

    private void WriteModels(BinaryWriter writer, int first)
    {
        writer.Write(models.Count - first);
        for (int i = first; i < models.Count; i++)
        {
            writer.Write(models[i].Provider);
            writer.Write(models[i].Model);
        }
    }

    private void ReadSummary(BinaryReader reader)
    {
        models.Clear();
        modelIds.Clear();
        sessions.Clear();
        sessionIds.Clear();
        cells.Clear();
        open.Clear();
        ReadModels(reader);
        int count = reader.ReadInt32();
        sessions.EnsureCapacity(count);
        sessionIds.EnsureCapacity(count);
        for (int i = 0; i < count; i++) AddSession(ReadSession(reader));
        count = reader.ReadInt32();
        cells.EnsureCapacity(count);
        for (int i = 0; i < count; i++) cells.Add(ReadCell(reader), ReadCounts(reader));
        count = reader.ReadInt32();
        open.EnsureCapacity(count);
        for (int i = 0; i < count; i++) open.Add(reader.ReadUInt64(), new Applied(ReadCell(reader), ReadCounts(reader)));
    }

    private void ReadModels(BinaryReader reader)
    {
        for (int i = reader.ReadInt32(); i > 0; i--) ModelId(reader.ReadString(), reader.ReadString());
    }

    internal void WriteChanges(BinaryWriter writer)
    {
        var delta = changes!;
        writer.Write(Complete);
        writer.Write(forgottenBefore);
        writer.Write(delta.Renumbered);
        if (delta.Renumbered) WriteSummary(writer);
        else
        {
            WriteModels(writer, delta.Models);
            writer.Write(delta.Sessions.Count);
            foreach (int i in delta.Sessions.Order())
            {
                writer.Write(i);
                WriteSession(writer, sessions[i]);
            }
            writer.Write(delta.Cells.Count);
            foreach (var cell in delta.Cells)
            {
                WriteCell(writer, cell);
                bool kept = cells.TryGetValue(cell, out var counts);
                writer.Write(kept);
                if (kept) WriteCounts(writer, counts);
            }
            writer.Write(delta.Open.Count);
            foreach (ulong key in delta.Open)
            {
                writer.Write(key);
                bool kept = open.TryGetValue(key, out var applied);
                writer.Write(kept);
                if (!kept) continue;
                WriteCell(writer, applied.Cell);
                WriteCounts(writer, applied.Most);
            }
        }
        writer.Write(delta.Keys.Count);
        foreach (ulong key in delta.Keys)
        {
            writer.Write(key);
            writer.Write(seen.GetValueOrDefault(key, -1));
        }
        writer.Write(delta.Files.Count);
        foreach (string id in delta.Files)
        {
            writer.Write(id);
            Files.TryGetValue(id, out var file);
            writer.Write(file is not null);
            if (file is null) continue;
            writer.Write(file.Path);
            WriteFile(writer, file);
        }
    }

    internal void ReadChanges(BinaryReader reader)
    {
        Complete = reader.ReadBoolean();
        forgottenBefore = reader.ReadInt32();
        if (reader.ReadBoolean()) ReadSummary(reader);
        else
        {
            ReadModels(reader);
            for (int i = reader.ReadInt32(); i > 0; i--)
            {
                int id = reader.ReadInt32();
                var value = ReadSession(reader);
                if (id == sessions.Count) AddSession(value);
                else sessions[id] = value;
            }
            for (int i = reader.ReadInt32(); i > 0; i--)
            {
                var cell = ReadCell(reader);
                if (reader.ReadBoolean()) cells[cell] = ReadCounts(reader);
                else cells.Remove(cell);
            }
            for (int i = reader.ReadInt32(); i > 0; i--)
            {
                ulong key = reader.ReadUInt64();
                if (reader.ReadBoolean()) open[key] = new Applied(ReadCell(reader), ReadCounts(reader));
                else open.Remove(key);
            }
        }
        for (int i = reader.ReadInt32(); i > 0; i--)
        {
            ulong key = reader.ReadUInt64();
            int hour = reader.ReadInt32();
            if (hour >= forgottenBefore) seen[key] = hour;
        }
        for (int i = reader.ReadInt32(); i > 0; i--)
        {
            string id = reader.ReadString();
            Catalog!.Take(id, out _, out _);
            if (reader.ReadBoolean()) Files[id] = ReadFile(reader, reader.ReadString());
            else Files.Remove(id);
        }
    }

    internal void DropExpiredKeys()
    {
        foreach (var (key, hour) in seen)
            if (hour < forgottenBefore) seen.Remove(key);
    }
}
