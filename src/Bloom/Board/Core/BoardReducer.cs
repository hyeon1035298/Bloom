using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Bloom.Core;

namespace Bloom.Board.Core;

/// Folds BoardOps into a board field by field. Every (target, field) keeps the value of the op with the greatest
/// (Hlc, ActorId), ties broken by the value's JSON, so the same set of ops gives the same board in any order on every
/// peer; an OpId seen before is skipped. An upsert writes each of the entity's fields (a payload object's fields one
/// by one: "sticky" and "sticky.text"); a delete writes the hidden field "$deleted". Not thread-safe: BoardSession locks.
internal sealed class BoardReducer
{
    /// The target of SetTitle and SetOverview, and of SetField on the board's own fields.
    public const string MetaTarget = "board";

    private const string DeletedField = "$deleted";

    /// Fields the reducer sets itself; an op never writes them.
    private static readonly HashSet<string> Derived = new(StringComparer.Ordinal) { "id", "updatedAt", "deletedAt" };

    private readonly Dictionary<string, Entity> entities = new(StringComparer.Ordinal);
    private readonly HashSet<string> seen = new(StringComparer.Ordinal);
    private readonly long baseUpdatedAt;

    /// Starts from a snapshot (board.json), or from an empty board.
    public BoardReducer(BoardDoc? snapshot = null)
    {
        snapshot ??= new BoardDoc();
        snapshot.Meta ??= new BoardMeta();
        BoardId = snapshot.Meta.Id ?? "";
        baseUpdatedAt = Hlc.KnownMillis(snapshot.Meta.UpdatedAt);
        Load(snapshot);
    }

    public string BoardId { get; }

    /// The greatest stamp seen, in the snapshot or in an op.
    public long MaxHlc { get; private set; }

    /// How many ops this reducer has taken: it grows with every op folded in, so a value read from the board can be
    /// cached against it.
    public int AppliedCount => seen.Count;

    /// A snapshot or log still on disk contains a password. Its next save must replace both files.
    public bool RemovedPasswords { get; private set; }

    /// Folds one op in. False when its OpId was seen before or it lacks what every op needs; an op that names a field
    /// the reducer can't take (a derived or malformed one) is taken as seen and changes nothing.
    public bool Apply(BoardOp op) => Apply(op, out _, out _);

    /// A new op can still lose every field to a newer stamp. Only a winning write supersedes an undo.
    internal bool Apply(BoardOp op, out bool changed, out BoardOp accepted)
    {
        changed = false;
        ArgumentNullException.ThrowIfNull(op);
        accepted = op;
        if (!op.IsWellFormed || !seen.Add(op.OpId)) return false;
        if (op.Hlc > MaxHlc) MaxHlc = op.Hlc;
        if (entities.TryGetValue(MetaTarget, out var meta)) meta.Json = null; // its UpdatedAt follows MaxHlc
        BoardEntityKind kind = OpKinds.EntityOf(op.Kind);
        string target = kind == BoardEntityKind.Meta ? MetaTarget : op.TargetId;
        if (target == MetaTarget && kind is not (BoardEntityKind.Meta or BoardEntityKind.Unknown)) return true;
        if (op.Kind == OpKind.UpsertItem || op.Field is BoardUiOps.PayloadField or BoardUiOps.StateField)
        {
            accepted = BoardPasswords.Strip(op, entities.TryGetValue(target, out var existing) ? ProgramOf(existing) : null);
            RemovedPasswords |= !ReferenceEquals(accepted, op);
            op = accepted;
        }
        JsonElement value = Value(op);
        var writes = new List<(string Name, JsonElement Value)>();
        switch (op.Kind)
        {
            case OpKind.SetTitle or OpKind.SetOverview:
                if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return true;
                writes.Add((op.Kind == OpKind.SetTitle ? "title" : "overviewMarkdown", value));
                break;
            case OpKind.SetField:
                if (op.Field is not { } field || !IsField(field)) return true;
                Decompose(field, value, writes);
                break;
            default:
                if (OpKinds.IsUpsert(op.Kind))
                {
                    if (value.ValueKind != JsonValueKind.Object) return true;
                    DecomposeObject(value, writes);
                    writes.Add((DeletedField, BoardJson.False));
                }
                else writes.Add((DeletedField, BoardJson.True));
                break;
        }
        Entity entity = Get(target, kind);
        foreach (var (name, v) in writes) changed |= Write(entity, name, op.Hlc, op.ActorId, v);
        if (changed && writes.Exists(w => w.Name == BoardUiOps.ProgramField)) StripPasswords(entity);
        return true;
    }

    private static string? ProgramOf(Entity entity) =>
        Current(entity, BoardUiOps.ProgramField) is { ValueKind: JsonValueKind.String } program ? program.GetString() : null;

    private void StripPasswords(Entity entity)
    {
        if (!entity.Fields.TryGetValue(BoardUiOps.StateField, out var state)
            || !BoardPasswords.TryStrip(ProgramOf(entity), state.Value, out var clean)) return;
        state.Value = clean;
        entity.Json = null;
        RemovedPasswords = true;
    }

    /// Folds ops in; returns how many were new.
    public int ApplyAll(IEnumerable<BoardOp> ops)
    {
        ArgumentNullException.ThrowIfNull(ops);
        int applied = 0;
        foreach (var op in ops)
            if (Apply(op)) applied++;
        return applied;
    }

    /// The board as it stands, freshly made (the caller may change it). Lists in (CreatedAt, Id) order, clocks in id
    /// order, so the same state always gives the same JSON.
    public BoardDoc Snapshot()
    {
        var doc = new BoardDoc();
        var hiddenMeta = false;
        foreach (var (id, entity) in entities.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            List<(string Name, JsonElement Value)>? shownFields = null;
            bool shown = Visible(entity) && entity.Kind switch
            {
                BoardEntityKind.Meta => Put<BoardMeta>(id, entity, m => doc.Meta = m, out shownFields),
                BoardEntityKind.Item => Put<BoardItem>(id, entity, doc.Items.Add, out shownFields),
                BoardEntityKind.Frame => Put<BoardFrame>(id, entity, doc.Frames.Add, out shownFields),
                BoardEntityKind.Stroke => Put<BoardStroke>(id, entity, doc.Strokes.Add, out shownFields),
                BoardEntityKind.Stamp => Put<BoardStamp>(id, entity, doc.Stamps.Add, out shownFields),
                BoardEntityKind.Comment => Put<BoardPinComment>(id, entity, doc.Comments.Add, out shownFields),
                BoardEntityKind.Link => Put<BoardLink>(id, entity, doc.Links.Add, out shownFields),
                _ => false,
            };
            if (entity.Kind == BoardEntityKind.Meta && !shown) hiddenMeta = true;
            var clock = new BoardClock { Kind = entity.Kind };
            foreach (var (name, register) in entity.Fields) clock.Fields[name] = new FieldStamp(register.Hlc, register.Actor);
            if (!shown)
            {
                clock.Hidden = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                foreach (var (name, register) in entity.Fields) clock.Hidden[name] = register.Value;
            }
            else if (shownFields is not null)
            {
                var represented = new HashSet<string>(StringComparer.Ordinal);
                foreach (var (name, _) in shownFields) represented.Add(name);
                foreach (var (name, register) in entity.Fields)
                {
                    if (name == DeletedField || name.StartsWith('$') || Derived.Contains(name) || represented.Contains(name)) continue;
                    (clock.Extra ??= new Dictionary<string, JsonElement>(StringComparer.Ordinal))[name] = register.Value;
                }
            }
            doc.Clocks[id] = clock;
        }
        if (hiddenMeta || !entities.ContainsKey(MetaTarget)) doc.Meta = new BoardMeta { Id = BoardId, UpdatedAt = MetaUpdatedAt };
        Order(doc.Items);
        Order(doc.Frames);
        Order(doc.Strokes);
        Order(doc.Stamps);
        Order(doc.Comments);
        Order(doc.Links);
        return doc;
    }

    /// The card as it stands, deleted ones included; null when there is none.
    public BoardItem? FindItem(string id) =>
        entities.TryGetValue(id, out var e) && e.Kind == BoardEntityKind.Item && Visible(e) && TryRead(id, e, out BoardItem? item) ? item : null;

    /// Whether the target is on the board now (not deleted).
    public bool IsLive(string id) => entities.TryGetValue(id, out var e) && IsLive(e);

    /// The ops that take back `op` from the state as it stands (before `op` is applied), with no OpId, stamp or actor
    /// yet (BoardUndoStack fills them in): a delete for an upsert that created, the earlier values for one that
    /// changed, an upsert of the whole entity for a delete, the earlier value for a field.
    public List<BoardOp> InverseOf(BoardOp op)
    {
        ArgumentNullException.ThrowIfNull(op);
        var inverse = new List<BoardOp>();
        BoardEntityKind kind = OpKinds.EntityOf(op.Kind);
        string target = kind == BoardEntityKind.Meta ? MetaTarget : op.TargetId;
        entities.TryGetValue(target, out Entity? entity);
        switch (op.Kind)
        {
            case OpKind.SetTitle or OpKind.SetOverview:
                inverse.Add(Template(op.Kind, target, null, Current(entity, op.Kind == OpKind.SetTitle ? "title" : "overviewMarkdown")));
                break;
            case OpKind.SetField:
                if (op.Field is { } field && IsField(field)) inverse.Add(Template(OpKind.SetField, target, field, Current(entity, field)));
                break;
            default:
                if (OpKinds.IsUpsert(op.Kind))
                {
                    if (entity is null || !IsLive(entity)) inverse.Add(Template(OpKinds.DeleteOf(kind), target, null, null));
                    else if (Value(op) is { ValueKind: JsonValueKind.Object } value)
                        foreach (var p in value.EnumerateObject())
                            if (IsField(p.Name) && !p.Name.Contains('.')) inverse.Add(Template(OpKind.SetField, target, p.Name, Current(entity, p.Name)));
                }
                else if (entity is not null && IsLive(entity) && entity.Kind == kind)
                    inverse.Add(Template(OpKinds.UpsertOf(kind), target, null, BoardJson.Parse(Materialize(target, entity))));
                break;
        }
        return inverse;
    }

    private long MetaUpdatedAt => Math.Max(baseUpdatedAt, Hlc.Millis(MaxHlc));

    private static BoardOp Template(OpKind kind, string target, string? field, JsonElement? value) => new("", 0, "", null, target, kind, field, value);

    private static JsonElement Value(BoardOp op) => op.Value is { ValueKind: not JsonValueKind.Undefined } v ? v : BoardJson.Null;

    /// A field an op may write: "name" or "payload.name", not derived, not hidden, and no segment a JavaScript reader
    /// would take as the object's prototype ("__proto__", "prototype", "constructor").
    internal static bool IsField(string field)
    {
        if (field.Length is 0 or > 128 || field.StartsWith('$')) return false;
        int dot = field.IndexOf('.');
        if (dot < 0) return !Derived.Contains(field) && !IsPrototypeKey(field);
        return dot > 0 && dot < field.Length - 1 && !field.AsSpan(dot + 1).Contains('.') && !Derived.Contains(field[..dot])
            && !IsPrototypeKey(field[..dot]) && !IsPrototypeKey(field[(dot + 1)..]);
    }

    /// A property name that reaches an object's prototype in JavaScript; never a board field.
    internal static bool IsPrototypeKey(string name) =>
        name.Equals("__proto__", StringComparison.OrdinalIgnoreCase)
        || name.Equals("prototype", StringComparison.OrdinalIgnoreCase)
        || name.Equals("constructor", StringComparison.OrdinalIgnoreCase);

    /// An entity's top-level fields as the reducer keeps them (derived and hidden ones left out).
    private static void DecomposeObject(JsonElement value, List<(string, JsonElement)> writes)
    {
        foreach (var p in value.EnumerateObject())
            if (IsField(p.Name) && !p.Name.Contains('.')) Decompose(p.Name, p.Value, writes);
    }

    /// A top-level field holding an object is kept as the marker {} plus one field per property ("sticky.text"), so
    /// two peers changing different properties of a payload both keep their change.
    private static void Decompose(string name, JsonElement value, List<(string, JsonElement)> writes)
    {
        if (value.ValueKind != JsonValueKind.Object || name.Contains('.'))
        {
            writes.Add((name, value));
            return;
        }
        writes.Add((name, BoardJson.EmptyObject));
        foreach (var p in value.EnumerateObject())
            if (p.Name.Length > 0 && !p.Name.Contains('.') && !p.Name.StartsWith('$') && !IsPrototypeKey(p.Name)) writes.Add((name + "." + p.Name, p.Value));
    }

    private Entity Get(string id, BoardEntityKind kind)
    {
        if (id == MetaTarget) kind = BoardEntityKind.Meta;
        if (!entities.TryGetValue(id, out var entity))
        {
            entity = new Entity(kind);
            entities[id] = entity;
        }
        else if (entity.Kind == BoardEntityKind.Unknown) entity.Kind = kind;
        else if (kind != BoardEntityKind.Unknown && kind != entity.Kind)
            entity.Kind = (BoardEntityKind)Math.Min((int)entity.Kind, (int)kind); // a clash of ids: the same pick on every peer
        return entity;
    }

    private static bool Write(Entity entity, string name, long hlc, string actor, JsonElement value)
    {
        if (entity.Fields.TryGetValue(name, out var held))
        {
            int order = Hlc.Compare(hlc, actor, held.Hlc, held.Actor);
            if (order < 0 || (order == 0 && string.CompareOrdinal(value.GetRawText(), held.Value.GetRawText()) <= 0)) return false;
            held.Hlc = hlc;
            held.Actor = actor;
            held.Value = value;
        }
        else entity.Fields[name] = new Register(hlc, actor, value);
        entity.Json = null;
        return true;
    }

    private static bool IsDeleted(Entity entity) => entity.Fields.TryGetValue(DeletedField, out var d) && d.Value.ValueKind == JsonValueKind.True;

    /// In the snapshot's lists: the board; a card once its kind arrived (deleted ones stay, with DeletedAt); anything
    /// else while not deleted.
    private static bool Visible(Entity entity) => entity.Kind switch
    {
        BoardEntityKind.Meta => true,
        BoardEntityKind.Item => entity.Fields.ContainsKey("kind"),
        BoardEntityKind.Unknown => false,
        _ => entity.Fields.ContainsKey(DeletedField) && !IsDeleted(entity),
    };

    private static bool IsLive(Entity entity) => entity.Kind != BoardEntityKind.Meta && Visible(entity) && !IsDeleted(entity);

    /// A field's value now, an object field put back together from its parts; null when it was never written.
    private static JsonElement Current(Entity? entity, string name)
    {
        if (entity is null || !entity.Fields.TryGetValue(name, out var register)) return BoardJson.Null;
        if (name.Contains('.') || register.Value.ValueKind != JsonValueKind.Object) return register.Value;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            WriteObject(w, entity, name);
        }
        return BoardJson.Parse(stream.ToArray());
    }

    private static void WriteObject(Utf8JsonWriter w, Entity entity, string name)
    {
        string prefix = name + ".";
        w.WriteStartObject();
        foreach (var (sub, register) in entity.Fields)
        {
            if (!sub.StartsWith(prefix, StringComparison.Ordinal)) continue;
            w.WritePropertyName(sub.AsSpan(prefix.Length));
            register.Value.WriteTo(w);
        }
        w.WriteEndObject();
    }

    /// The entity as JSON from its fields (cached until a field changes).
    private byte[] Materialize(string id, Entity entity)
    {
        if (entity.Json is { } cached) return cached;
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteString("id", entity.Kind == BoardEntityKind.Meta ? BoardId : id);
            if (entity.Kind == BoardEntityKind.Meta) w.WriteNumber("updatedAt", MetaUpdatedAt);
            if (entity.Kind == BoardEntityKind.Item)
            {
                long newest = 0;
                foreach (var register in entity.Fields.Values) newest = Math.Max(newest, register.Hlc);
                w.WriteNumber("updatedAt", Hlc.Millis(newest));
                if (IsDeleted(entity)) w.WriteNumber("deletedAt", Hlc.Millis(entity.Fields[DeletedField].Hlc));
            }
            foreach (var (name, register) in entity.Fields)
            {
                if (name.StartsWith('$') || name.Contains('.') || Derived.Contains(name)) continue;
                w.WritePropertyName(name);
                if (register.Value.ValueKind == JsonValueKind.Object) WriteObject(w, entity, name);
                else register.Value.WriteTo(w);
            }
            w.WriteEndObject();
        }
        entity.Json = stream.ToArray();
        return entity.Json;
    }

    private bool Put<T>(string id, Entity entity, Action<T> add, out List<(string Name, JsonElement Value)>? fields) where T : class
    {
        if (!TryRead(id, entity, out T? value))
        {
            fields = null;
            return false;
        }
        add(value!);
        fields = new List<(string Name, JsonElement Value)>();
        DecomposeObject(BoardJson.ToElement(value!), fields);
        return true;
    }

    /// The entity as T; false when its fields don't make one (a value of the wrong type from a peer): it is then kept
    /// hidden, the same on every peer, until a later write fixes it.
    private bool TryRead<T>(string id, Entity entity, out T? value) where T : class
    {
        try
        {
            value = JsonSerializer.Deserialize<T>(Materialize(id, entity), Json.Options);
            return value is not null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            value = null;
            return false;
        }
    }

    private static void Order<T>(List<T> list) where T : IBoardEntity =>
        list.Sort((a, b) => a.CreatedAt != b.CreatedAt ? a.CreatedAt.CompareTo(b.CreatedAt) : string.CompareOrdinal(a.Id, b.Id));

    private void Load(BoardDoc doc)
    {
        var clocks = doc.Clocks ?? new Dictionary<string, BoardClock>();
        // a board whose own fields didn't make a BoardMeta keeps them in its clock's Hidden (loaded below)
        if (!(clocks.TryGetValue(MetaTarget, out var metaClock) && metaClock?.Hidden is not null))
            LoadShown(MetaTarget, BoardEntityKind.Meta, JsonSerializer.SerializeToElement(doc.Meta, BoardJson.Line), false, clocks);
        foreach (var item in doc.Items ?? [])
            if (item is not null && item.Id.Length > 0) LoadShown(item.Id, BoardEntityKind.Item, JsonSerializer.SerializeToElement(item, BoardJson.Line), item.DeletedAt is not null, clocks);
        LoadAll(doc.Frames, BoardEntityKind.Frame, clocks);
        LoadAll(doc.Strokes, BoardEntityKind.Stroke, clocks);
        LoadAll(doc.Stamps, BoardEntityKind.Stamp, clocks);
        LoadAll(doc.Comments, BoardEntityKind.Comment, clocks);
        LoadAll(doc.Links, BoardEntityKind.Link, clocks);
        foreach (var (id, clock) in clocks)
        {
            if (clock?.Hidden is not { } hidden || id.Length == 0) continue;
            var entity = new Entity(id == MetaTarget ? BoardEntityKind.Meta : clock.Kind);
            foreach (var (name, value) in hidden)
            {
                var stamp = Stamp(clock, name);
                Write(entity, name, stamp.Hlc, stamp.ActorId, value);
            }
            entities.TryAdd(id, entity); // a target in the lists already has its fields
        }
        foreach (var entity in entities.Values)
        {
            StripPasswords(entity);
            foreach (var register in entity.Fields.Values) MaxHlc = Math.Max(MaxHlc, register.Hlc);
        }
    }

    private void LoadAll<T>(List<T>? list, BoardEntityKind kind, Dictionary<string, BoardClock> clocks) where T : class, IBoardEntity
    {
        foreach (var entity in list ?? [])
            if (entity is not null && entity.Id is { Length: > 0 } id) LoadShown(id, kind, JsonSerializer.SerializeToElement(entity, BoardJson.Line), false, clocks);
    }

    /// An entity from the snapshot's lists: its fields as the snapshot has them, stamped as its clock says; a field the
    /// clock has but the JSON lacks was null unless preserved in Extra.
    private void LoadShown(string id, BoardEntityKind kind, JsonElement value, bool deleted, Dictionary<string, BoardClock> clocks)
    {
        clocks.TryGetValue(id, out var clock);
        var entity = new Entity(kind);
        var writes = new List<(string Name, JsonElement Value)>();
        DecomposeObject(value, writes);
        foreach (var (name, v) in writes)
        {
            var stamp = Stamp(clock, name);
            Write(entity, name, stamp.Hlc, stamp.ActorId, v);
        }
        if (clock?.Extra is { } extra)
            foreach (var (name, v) in extra)
            {
                var stamp = Stamp(clock, name);
                Write(entity, name, stamp.Hlc, stamp.ActorId, v);
            }
        if (clock?.Fields is { } fields)
            foreach (var (name, stamp) in fields)
                if (name != DeletedField && !entity.Fields.ContainsKey(name)) Write(entity, name, stamp.Hlc, stamp.ActorId ?? "", BoardJson.Null);
        var deletedStamp = Stamp(clock, DeletedField);
        Write(entity, DeletedField, deletedStamp.Hlc, deletedStamp.ActorId, deleted ? BoardJson.True : BoardJson.False);
        entities[id] = entity;
    }

    private static FieldStamp Stamp(BoardClock? clock, string name) =>
        clock?.Fields is { } fields && fields.TryGetValue(name, out var stamp) ? new FieldStamp(stamp.Hlc, stamp.ActorId ?? "") : FieldStamp.Zero;

    /// One target's fields.
    private sealed class Entity(BoardEntityKind kind)
    {
        public BoardEntityKind Kind { get; set; } = kind;

        public SortedDictionary<string, Register> Fields { get; } = new(StringComparer.Ordinal);

        /// The JSON made from Fields, until one changes.
        public byte[]? Json { get; set; }
    }

    /// One field's last write.
    private sealed class Register(long hlc, string actor, JsonElement value)
    {
        public long Hlc { get; set; } = hlc;

        public string Actor { get; set; } = actor;

        public JsonElement Value { get; set; } = value;
    }
}
