using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ai;

/// Antigravity's token use, read the way T3 Code reads it (apps/server/src/provider/Drivers/antigravityUsageReader.ts),
/// so both count the same calls. A conversation is one SQLite file, <uuid>.db (its session), opened read only in one
/// read transaction, never written; its tables gen_metadata (a generation each) and steps (a step each) hold protobuf
/// blobs whose usage message gives the tokens: 1 model id, 2 input not from the cache, 3 output, 4 cache writes, 5 cache
/// reads, 9 reasoning, 10 more output (output is the larger of 3 and 9 + 10), and the call's ids 11, 12, 7. A step and
/// its generation, a retry, or a copy of the conversation in another folder carry the same ids: within a file they are
/// one call (each field at its most, the best-known model and time, as T3 merges them); across files TokenIndex counts
/// the key once. Only the usage, the model and the times are read; no message text.
///
/// A file whose blobs T3 couldn't read either (InvalidDataException) counts nothing; a database with neither table (agy's
/// conversation_summaries.db) is no conversation (null).
internal static partial class AntigravityLog
{
    /// The provider the index keeps Antigravity's calls under (TokenBucket.Provider).
    public const string Provider = "antigravity";

    /// How long a read waits while Antigravity holds the file (T3 waits as long).
    private const int BusyMs = 100;

    /// The folders under ~\.gemini where Antigravity's apps keep their data, as T3 looks for them.
    private static readonly string[] GeminiFolders = ["antigravity", "antigravity-cli", "antigravity-ide", "antigravity-backup"];

    /// The fields read of each message (T3's ROOT_FIELDS, GEN_FIELDS…): a generation's blob holds its metadata in 1, which
    /// holds the model id 3, usage 4, time 9 › 4, retries 17 and the model's names 19, 21; a step's holds its time 8
    /// (else 1), usage 9, model 24 (id 1, names 12, 8) and retries 28; a retry its usage in 2; a time {1 seconds, 2 nanos};
    /// the trajectory's blob its time in 2.
    private static readonly int[] RootFields = [1], GenFields = [3, 4, 9, 17, 19, 21], StepFields = [1, 8, 9, 24, 28], StepModelFields = [1, 8, 12],
        UsageFields = [1, 2, 3, 4, 5, 7, 9, 10, 11, 12], RetryFields = [2], TimeWrapperFields = [4], TimeFields = [1, 2], TrajectoryFields = [2];

    /// The usage fields that name a call, in the order its key is taken from.
    private static readonly int[] IdFields = [11, 12, 7];

    /// The models known by their id from the conversations read (null: two that price differently), the counting
    /// thread's only: a call whose own blob names none takes its id's.
    private static readonly Dictionary<long, string?> learned = [];

    /// The names T3 gives the model ids when no conversation names them (antigravityUsageReader.ts MODEL_IDS).
    private static readonly Dictionary<long, string> ModelIds = new()
    {
        [246] = "gemini-2.5-pro",
        [312] = "gemini-2.5-flash",
        [313] = "gemini-2.5-flash-thinking",
        [329] = "gemini-2.5-flash-thinking",
        [330] = "gemini-2.5-flash-lite",
        [281] = "claude-sonnet-4",
        [282] = "claude-sonnet-4",
        [290] = "claude-opus-4",
        [291] = "claude-opus-4",
        [333] = "claude-sonnet-4-5",
        [334] = "claude-sonnet-4-5",
        [340] = "claude-haiku-4-5",
        [341] = "claude-haiku-4-5",
        [342] = "gpt-oss-120b-medium",
        [1026] = "claude-opus-4-6",
        [1035] = "claude-sonnet-4-6",
        [1016] = "gemini-3.1-pro",
        [1036] = "gemini-3.1-pro",
        [1037] = "gemini-3.1-pro",
        [1018] = "gemini-3-flash-preview",
        [1084] = "gemini-3-flash-preview",
        [1047] = "gemini-3-flash-preview",
        [1020] = "gemini-3.5-flash-medium",
        [1021] = "gemini-3.1-flash-image",
        [1050] = "gemini-3.1-flash-lite",
        [1071] = "gemini-3.6-flash-high",
        [1072] = "gemini-3.6-flash-medium",
        [1073] = "gemini-3.6-flash-low",
        [1132] = "gemini-3.5-flash-high",
        [1133] = "gemini-3.5-flash-high",
        [1187] = "gemini-3.5-flash-extra-low",
        [1196] = "gemini-3.6-flash",
        [1266] = "gemini-3.6-flash",
        [1298] = "gemini-3.7-flash-high",
        [1299] = "gemini-3.7-flash-medium",
        [1300] = "gemini-3.7-flash-low",
        [1301] = "gemini-3.7-flash-tiered",
        [1318] = "gemini-3.8-flash-high",
        [1319] = "gemini-3.8-flash-medium",
        [1320] = "gemini-3.8-flash-low",
        [1322] = "gemini-3.8-flash-tiered",
        [1402] = "claude-opus-5-5",
        [1417] = "gemini-4-argon",
        [1418] = "gemini-4-argon",
        [1419] = "gemini-4-argon",
        [1427] = "gemini-4-carbon",
        [1437] = "gemini-4-carbon",
        [1525] = "gemini-4-hydrogen",
        [1526] = "gemini-4-hydrogen",
        [1527] = "gemini-4-hydrogen",
        [1532] = "gemini-4-neon",
        [1533] = "gemini-4-neon",
        [1537] = "gemini-pro-orchestrator-neon",
        [1667] = "gemini-pro-orchestrator",
        [1669] = "gemini-4-hydrogen-orchestrator",
        [1681] = "gemini-pro-orchestrator-argon",
    };

    /// The folders Antigravity keeps its conversations in, as T3 counts them: ~\.gemini\antigravity, -cli, -ide,
    /// -backup and ~\.config\antigravity, and with `t3` ('T3 Code 연결' on) each of T3's Antigravity profiles
    /// (userdata\providers\antigravity\<profile>\antigravity-acp); of each its conversations folder when there is one,
    /// else the folder itself. Some may not be there (TokenScan.Roots keeps those that are, once each).
    public static List<string> Folders(bool t3)
    {
        var roots = GeminiFolders.Select(f => Path.Combine(Paths.Home, ".gemini", f)).Append(Path.Combine(Paths.Home, ".config", "antigravity")).ToList();
        if (t3)
            try
            {
                foreach (string profile in Directory.GetDirectories(Path.Combine(T3Settings.UserData, "providers", "antigravity")))
                    roots.Add(Path.Combine(profile, "antigravity-acp"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                /* no profile */
            }
        return roots.Select(r => Path.Combine(r, "conversations") is var c && Directory.Exists(c) ? c : r).ToList();
    }

    /// The calls of the conversation at `path`, its file name its session; null when it is no conversation. Throws
    /// IOException when it can't be opened, InvalidDataException when SQLite or its blobs can't be read (SystemSqlite.InUse:
    /// Antigravity holds it, try again).
    public static List<TokenCall>? Read(string path)
    {
        string session = Path.GetFileNameWithoutExtension(path);
        long written = new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeMilliseconds(); // T3's last fallback time
        List<Metadata> gens = [], steps = [];
        long? trajectory = null;
        bool store = true;
        if (!SystemSqlite.ReadOnly(path, db =>
        {
            SystemSqlite.Query(db, "BEGIN", static _ => { }); // one snapshot for every table
            var tables = new HashSet<string>(StringComparer.Ordinal);
            SystemSqlite.Query(db, "SELECT name FROM sqlite_master WHERE type = 'table'", row =>
            {
                if (SystemSqlite.Text(row, 0) is { } name) tables.Add(name);
            });
            if (!tables.Contains("gen_metadata") && !tables.Contains("steps"))
            {
                store = false;
                return;
            }
            if (tables.Contains("gen_metadata"))
                SystemSqlite.Query(db, "SELECT idx, data FROM gen_metadata ORDER BY idx", row => gens.Add(Decode(SystemSqlite.BlobSpan(row, 1), SystemSqlite.Int64(row, 0), step: false)));
            if (tables.Contains("trajectory_metadata_blob"))
                SystemSqlite.Query(db, "SELECT data FROM trajectory_metadata_blob", row =>
                {
                    if (trajectory is not null) return; // the first one with a time, as T3 takes it
                    var blob = SystemSqlite.BlobSpan(row, 0);
                    trajectory = Ms(ProtoFields.Read(blob, TrajectoryFields).Nested(blob, 2, TimeFields, out _));
                });
            if (tables.Contains("steps"))
                SystemSqlite.Query(db, "SELECT idx, metadata FROM steps WHERE metadata IS NOT NULL ORDER BY idx", row => steps.Add(Decode(SystemSqlite.BlobSpan(row, 1), SystemSqlite.Int64(row, 0), step: true)));
        }, busyMs: BusyMs)) throw new IOException("antigravity: not opened");
        if (!store) return null;
        foreach (var m in gens.Concat(steps))
            if (m.ModelId > 0 && Concrete(m.Model)) Remember(learned, m.ModelId, m.Model);
        return Calls(session, gens, steps, trajectory, written);
    }

    /// One generation's or step's metadata (T3's `metadata`).
    private sealed record Metadata(long Idx, string Model, long ModelId, long? TimeMs, List<Usage> Usages);

    /// One usage message, copied out of its blob (the blob is SQLite's, valid only while its row is read).
    private sealed record Usage(byte[] Bytes, ProtoFields Fields)
    {
        public static Usage Of(ReadOnlySpan<byte> bytes)
        {
            byte[] copy = bytes.ToArray();
            return new Usage(copy, ProtoFields.Read(copy, UsageFields));
        }

        public long Number(int field) => Fields.Number(field);

        public string Text(int field) => Fields.Text(Bytes, field);
    }

    private static Metadata Decode(ReadOnlySpan<byte> blob, long idx, bool step)
    {
        var root = ProtoFields.Read(blob, step ? StepFields : RootFields);
        ReadOnlySpan<byte> dataBytes = blob;
        var data = root;
        if (!step)
        {
            if (!root.Bytes(blob, 1, out dataBytes)) throw new InvalidDataException("antigravity: a generation without metadata");
            data = ProtoFields.Read(dataBytes, GenFields);
        }
        ReadOnlySpan<byte> modelBytes = dataBytes;
        var model = step ? data.Nested(dataBytes, 24, StepModelFields, out modelBytes) : data;
        Usage? primary = data.Bytes(dataBytes, step ? 9 : 4, out var usage) ? Usage.Of(usage) : null;
        var usages = primary is null ? new List<Usage>() : [primary];
        foreach (var (start, length) in data.All(step ? 28 : 17))
        {
            if (length < 0) throw new InvalidDataException("antigravity: retry metadata");
            var retry = dataBytes.Slice(start, length);
            if (ProtoFields.Read(retry, RetryFields).Bytes(retry, 2, out var retryUsage)) usages.Add(Usage.Of(retryUsage));
        }
        string[] names = [ModelName(model.Text(modelBytes, step ? 12 : 19)), ModelName(model.Text(modelBytes, step ? 8 : 21))];
        string name = names.FirstOrDefault(Concrete) ?? names.FirstOrDefault(n => n.Length > 0 && !Placeholder().IsMatch(n)) ?? "";
        long id = model.Number(step ? 1 : 3);
        if (id == 0) id = primary?.Number(1) ?? 0;
        long? time;
        if (step) time = Ms(data.Nested(dataBytes, 8, TimeFields, out _)) ?? Ms(data.Nested(dataBytes, 1, TimeFields, out _));
        else time = Ms(data.Nested(dataBytes, 9, TimeWrapperFields, out var wrapper).Nested(wrapper, 4, TimeFields, out _));
        return new Metadata(idx, name, id, time, usages);
    }

    /// A {seconds, nanos} time in Unix milliseconds; null when it has no seconds.
    private static long? Ms(ProtoFields time) => time.Number(1) is > 0 and var seconds ? seconds * 1000 + time.Number(2) / 1_000_000 : null;

    /// One call as it is merged (T3's UsageCandidate in its union-find): Parent, Size and Owner (the first one met) of
    /// its group; the qualities say which model and time win (model: 4 named in its blob, 3 learned, 2 T3's table, 1 a
    /// name that is no model, 0 none; time: 2 its own, 1 the conversation's, 0 the file's).
    private sealed class Candidate
    {
        public required string Key;
        public required string Model;
        public required int ModelQuality;
        public required long TimeMs;
        public required int TimeQuality;
        public required TokenCounts Counts;
        public required List<string> Keys;
        public int Parent, Size = 1, Owner;
    }

    private static List<TokenCall> Calls(string session, List<Metadata> gens, List<Metadata> steps, long? trajectory, long written)
    {
        var genAt = new Dictionary<long, Metadata>();
        foreach (var g in gens) genAt[g.Idx] = g;
        var groups = new List<Candidate>();
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (source, entries) in new[] { ("step", steps), ("generation", gens) })
            foreach (var entry in entries)
                for (int u = 0; u < entry.Usages.Count; u++)
                {
                    var usage = entry.Usages[u];
                    long id = usage.Number(1) is var own && own != 0 ? own : entry.ModelId;
                    var generation = source == "step" ? genAt.GetValueOrDefault(entry.Idx) : null;
                    bool Matches(Metadata m) => id == 0 || m.ModelId == id; // a retry may run on another model
                    string model = Matches(entry) && entry.Model.Length > 0 ? entry.Model : generation is not null && Matches(generation) ? generation.Model : "";
                    var counts = new TokenCounts(1, usage.Number(2), Math.Max(usage.Number(3), usage.Number(9) + usage.Number(10)), usage.Number(5), usage.Number(4), 0);
                    if (counts.Total == 0) continue;
                    var keys = new List<string>(IdFields.Length);
                    foreach (int f in IdFields)
                        if (usage.Text(f) is { Length: > 0 } text) keys.Add($"antigravity:{f}:{text}");
                    int quality = Concrete(model) ? 4 : model.Length > 0 ? 1 : 0;
                    bool known = learned.TryGetValue(id, out string? taught);
                    string? table = known && taught is null ? null : ModelIds.GetValueOrDefault(id);
                    string resolved = (quality == 4 ? model : null) ?? taught ?? table ?? (model.Length > 0 ? model : id > 0 ? $"antigravity-model-{id}" : "antigravity-unknown");
                    var c = new Candidate
                    {
                        // a call that names no id: by its place in the file (its row's idx), stable as the file grows
                        Key = keys.Count > 0 ? keys[0] : $"antigravity:{session}:{source}:{entry.Idx}:{u}",
                        Model = resolved,
                        ModelQuality = quality == 4 ? 4 : taught is not null ? 3 : table is not null ? 2 : quality,
                        TimeMs = entry.TimeMs ?? trajectory ?? written,
                        TimeQuality = entry.TimeMs is not null ? 2 : trajectory is not null ? 1 : 0,
                        Counts = counts,
                        Keys = keys,
                        Parent = groups.Count,
                        Owner = groups.Count,
                    };
                    groups.Add(c);
                    int at = groups.Count - 1;
                    foreach (string key in keys)
                    {
                        if (ids.TryGetValue(key, out int other)) Merge(groups, at, other);
                        ids[key] = at;
                    }
                }
        var calls = new List<TokenCall>();
        for (int i = 0; i < groups.Count; i++)
        {
            var g = groups[i];
            if (g.Parent != i) continue;
            ulong hash = LogJson.Hash(LogJson.Hash(LogJson.Start, "a|"u8), Encoding.UTF8.GetBytes(g.Key));
            calls.Add(new TokenCall(hash, Time(g.TimeMs, written), Provider, string.Intern(g.Model), TokenVariant.None, g.Counts, session, Own: true));
        }
        return calls;
    }

    /// A Unix-milliseconds time as UTC; one out of DateTime's range takes the file's.
    private static DateTime Time(long ms, long written) =>
        ms is >= 0 and <= MaxMs ? DateTime.UnixEpoch.AddMilliseconds(ms) : DateTime.UnixEpoch.AddMilliseconds(written);

    private const long MaxMs = 253_402_300_799_999; // 9999-12-31T23:59:59.999Z

    private static int Find(List<Candidate> groups, int i)
    {
        int root = i;
        while (groups[root].Parent != root) root = groups[root].Parent;
        while (i != root)
        {
            int up = groups[i].Parent;
            groups[i].Parent = root;
            i = up;
        }
        return root;
    }

    /// Two groups of one call made one (T3's `merge`): the first met's key, the better model and time, each field at its most.
    private static void Merge(List<Candidate> groups, int left, int right)
    {
        int a = Find(groups, left), b = Find(groups, right);
        if (a == b) return;
        if (groups[a].Size < groups[b].Size) (a, b) = (b, a);
        Candidate target = groups[a], source = groups[b];
        var first = target.Owner < source.Owner ? target : source;
        var bestModel = source.ModelQuality == target.ModelQuality ? first : source.ModelQuality > target.ModelQuality ? source : target;
        var bestTime = source.TimeQuality > target.TimeQuality || (source.TimeQuality == target.TimeQuality && source.TimeMs < target.TimeMs) ? source : target;
        TokenCounts x = target.Counts, y = source.Counts;
        (target.Key, target.Model, target.ModelQuality, target.TimeMs, target.TimeQuality, target.Owner) =
            (first.Key, bestModel.Model, bestModel.ModelQuality, bestTime.TimeMs, bestTime.TimeQuality, first.Owner);
        target.Counts = new TokenCounts(1, Math.Max(x.Input, y.Input), Math.Max(x.Output, y.Output), Math.Max(x.CacheRead, y.CacheRead), Math.Max(x.CacheWrite, y.CacheWrite), 0);
        target.Size += source.Size;
        source.Parent = a;
    }

    /// A model kept for an id: a second one that prices differently makes it unknown (null).
    private static void Remember(Dictionary<long, string?> models, long id, string model)
    {
        if (!models.TryGetValue(id, out string? had)) models[id] = model;
        else if (had != model && (had is null || TokenPrices.AntigravityRate(had) != TokenPrices.AntigravityRate(model))) models[id] = null;
    }

    /// A model's name as Antigravity shows it, made a log name (T3's `modelName`): "Gemini 4 Argon (High)" →
    /// "gemini-4-argon-high", "Claude 4.6 Opus (Thinking)" → "claude-opus-4-6-thinking".
    internal static string ModelName(string name)
    {
        if (name.Length == 0) return "";
        string n = Spaces().Replace(ParenTail().Replace(name.ToLowerInvariant(), "-$1", 1), "-");
        return n.StartsWith("claude-", StringComparison.Ordinal) ? ClaudeOrder().Replace(n, "claude-$2-$1", 1).Replace('.', '-') : n;
    }

    /// A name of a model one can price (T3's `isConcreteModel`): gemini-<n>…, claude-<family>-<n>…, gpt-…, but not one
    /// of Gemini 3 Flash's routing names.
    internal static bool Concrete(string model) => ConcreteName().IsMatch(model) && !FlashRouting().IsMatch(model);

    [GeneratedRegex(@"\s*\(([^)]*)\)\s*\z")]
    private static partial Regex ParenTail();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"^claude-([0-9]+(?:\.[0-9]+)?)-(sonnet|opus|haiku)")]
    private static partial Regex ClaudeOrder();

    [GeneratedRegex(@"^(?:gemini-[0-9]|claude-(?:sonnet|opus|haiku)-[0-9]|gpt-)")]
    private static partial Regex ConcreteName();

    /// Gemini 3 Flash's routing names (T3 prices them as Gemini 3.5 Flash).
    [GeneratedRegex(@"^gemini-3-flash-(?:agent(?:-[ab])?|[ab])\z")]
    internal static partial Regex FlashRouting();

    [GeneratedRegex(@"^model[_-]")]
    private static partial Regex Placeholder();
}
