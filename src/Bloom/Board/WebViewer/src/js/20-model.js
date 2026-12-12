// The board's state, folded the way Bloom.Board.Core.BoardReducer folds it: every (target, field) keeps the value of
// the op with the greatest (Hlc, ActorId), ties broken by the value's JSON, so this page converges with the host.
const ENTITY_ORDER = ["Unknown", "Meta", "Item", "Frame", "Stroke", "Stamp", "Comment", "Link"];
const META_TARGET = "board", DELETED = "$deleted";
const DERIVED = new Set(["id", "updatedAt", "deletedAt"]);
const ITEM_KINDS = ["Image", "ColorToken", "Compare", "Typo", "FilePin", "Markdown", "Sticky", "AiTask", "Ui"];
// what the review channel carries: new marks, and marks taken away (a view link only its own; the host checks whose)
const REVIEW_KINDS = new Set(["UpsertComment", "UpsertStamp", "UpsertStroke", "DeleteStamp", "DeleteStroke"]);
const OP_ENTITY = dict({
  UpsertItem: "Item", DeleteItem: "Item", UpsertFrame: "Frame", DeleteFrame: "Frame", UpsertStroke: "Stroke", DeleteStroke: "Stroke",
  UpsertStamp: "Stamp", DeleteStamp: "Stamp", UpsertComment: "Comment", DeleteComment: "Comment", UpsertLink: "Link", DeleteLink: "Link",
  SetOverview: "Meta", SetTitle: "Meta", SetField: "Unknown",
});
const isObj = (v) => v !== null && typeof v === "object" && !Array.isArray(v);

/** A property name that reaches an object's prototype; never a board field (BoardReducer.IsPrototypeKey). */
const isProtoKey = (name) => /^(?:__proto__|prototype|constructor)$/i.test(name);
/** Whether any dot-separated part of a field name is such a key. */
const hasProtoKey = (name) => /(?:^|\.)(?:__proto__|prototype|constructor)(?:\.|$)/i.test(name);

function isField(field) {
  if (typeof field !== "string" || field.length === 0 || field.length > 128 || field.startsWith("$") || hasProtoKey(field)) return false;
  const dot = field.indexOf(".");
  if (dot < 0) return !DERIVED.has(field);
  return dot > 0 && dot < field.length - 1 && !field.slice(dot + 1).includes(".") && !DERIVED.has(field.slice(0, dot));
}
function decompose(name, value, writes) {
  if (!isObj(value) || name.includes(".")) { writes.push([name, value === undefined ? null : value]); return; }
  writes.push([name, {}]);
  for (const [k, v] of Object.entries(value)) if (k.length > 0 && !k.includes(".") && !k.startsWith("$") && !isProtoKey(k)) writes.push([name + "." + k, v]);
}
function decomposeObject(value, writes) {
  for (const [k, v] of Object.entries(value)) if (isField(k) && !k.includes(".")) decompose(k, v, writes);
}

class Reducer {
  constructor(doc) {
    doc = doc || {};
    this.entities = new Map();
    this.seen = new Set();
    this.maxHlc = 0n;
    this.boardId = str(doc.meta && doc.meta.id);
    this.baseUpdatedAt = num(doc.meta && doc.meta.updatedAt);
    this.version = 0;
    this._view = null;
    this.load(doc);
  }
  load(doc) {
    const clocks = isObj(doc.clocks) ? doc.clocks : {};
    const metaClock = own(clocks, META_TARGET);
    if (!(metaClock && isObj(metaClock.hidden))) this.loadShown(META_TARGET, "Meta", doc.meta || {}, false, clocks);
    for (const item of doc.items || []) if (item && str(item.id)) this.loadShown(item.id, "Item", item, item.deletedAt != null, clocks);
    for (const [list, kind] of [[doc.frames, "Frame"], [doc.strokes, "Stroke"], [doc.stamps, "Stamp"], [doc.comments, "Comment"], [doc.links, "Link"]])
      for (const e of list || []) if (e && str(e.id)) this.loadShown(e.id, kind, e, false, clocks);
    for (const [id, clock] of Object.entries(clocks)) {
      if (!clock || !isObj(clock.hidden) || !id || this.entities.has(id)) continue;
      const entity = { kind: id === META_TARGET ? "Meta" : (ENTITY_ORDER.includes(clock.kind) ? clock.kind : "Unknown"), fields: new Map() };
      for (const [name, value] of Object.entries(clock.hidden)) { const st = stampOf(clock, name); this.write(entity, name, st.h, st.a, value); }
      this.entities.set(id, entity);
    }
    for (const e of this.entities.values()) for (const r of e.fields.values()) if (r.h > this.maxHlc) this.maxHlc = r.h;
  }
  loadShown(id, kind, value, deleted, clocks) {
    const clock = own(clocks, id);
    const entity = { kind, fields: new Map() };
    const writes = [];
    decomposeObject(value, writes);
    for (const [name, v] of writes) { const st = stampOf(clock, name); this.write(entity, name, st.h, st.a, v); }
    if (clock && isObj(clock.extra)) for (const [name, v] of Object.entries(clock.extra)) { const st = stampOf(clock, name); this.write(entity, name, st.h, st.a, v); }
    if (clock && isObj(clock.fields)) for (const name of Object.keys(clock.fields)) if (name !== DELETED && !entity.fields.has(name)) { const st = stampOf(clock, name); this.write(entity, name, st.h, st.a, null); }
    const ds = stampOf(clock, DELETED);
    this.write(entity, DELETED, ds.h, ds.a, !!deleted);
    this.entities.set(id, entity);
  }
  write(entity, name, h, a, v) {
    if (hasProtoKey(name)) return; // also a name a snapshot's clocks carry: it is never kept, so it is never put together
    const held = entity.fields.get(name);
    if (held) {
      const order = h < held.h ? -1 : h > held.h ? 1 : a < held.a ? -1 : a > held.a ? 1 : 0;
      if (order < 0) return;
      if (order === 0) { const x = JSON.stringify(v), y = JSON.stringify(held.v); if (x <= y) return; }
      held.h = h; held.a = a; held.v = v;
    } else entity.fields.set(name, { h, a, v });
  }
  /** Folds one op in; false when it was seen before or is not an op. */
  apply(op) {
    if (!op || !str(op.opId) || !str(op.actorId) || !str(op.targetId) || typeof op.kind !== "string" || !OP_ENTITY[op.kind]) return false;
    const stamp = toBig(op.hlc);
    if (stamp < 0n || stamp > HLC_MAX || this.seen.has(op.opId)) return false;
    this.seen.add(op.opId);
    if (stamp > this.maxHlc) this.maxHlc = stamp;
    this.version++; this._view = null;
    const kind = OP_ENTITY[op.kind];
    const target = kind === "Meta" ? META_TARGET : op.targetId;
    if (target === META_TARGET && kind !== "Meta" && kind !== "Unknown") return true;
    const value = op.value === undefined ? null : op.value;
    const writes = [];
    if (op.kind === "SetTitle" || op.kind === "SetOverview") {
      if (value !== null && typeof value !== "string") return true;
      writes.push([op.kind === "SetTitle" ? "title" : "overviewMarkdown", value]);
    } else if (op.kind === "SetField") {
      if (!isField(op.field)) return true;
      decompose(op.field, value, writes);
    } else if (op.kind.startsWith("Upsert")) {
      if (!isObj(value)) return true;
      decomposeObject(value, writes);
      writes.push([DELETED, false]);
    } else writes.push([DELETED, true]);
    let entity = this.entities.get(target);
    const want = target === META_TARGET ? "Meta" : kind;
    if (!entity) { entity = { kind: want, fields: new Map() }; this.entities.set(target, entity); }
    else if (entity.kind === "Unknown") entity.kind = want;
    else if (want !== "Unknown" && want !== entity.kind) entity.kind = ENTITY_ORDER[Math.min(ENTITY_ORDER.indexOf(entity.kind), ENTITY_ORDER.indexOf(want))];
    for (const [name, v] of writes) this.write(entity, name, stamp, op.actorId, v);
    return true;
  }
  static deleted(e) { const d = e.fields.get(DELETED); return !!d && d.v === true; }
  static live(e) {
    if (e.kind === "Meta" || e.kind === "Unknown") return false;
    if (e.kind === "Item") return e.fields.has("kind") && !Reducer.deleted(e);
    return e.fields.has(DELETED) && !Reducer.deleted(e);
  }
  /** The entity put together from its fields, as BoardReducer.Materialize does: an object field is its {} marker plus
      its "name.part" fields, and a part whose marker is missing or holds something else is left out. Only the
      object's own properties are read or written here, and a payload object has no prototype at all, so no field
      name can reach Object.prototype. */
  materialize(id, e) {
    const out = { id: e.kind === "Meta" ? this.boardId : id };
    let newest = 0n;
    const parts = [];
    for (const [name, r] of e.fields) {
      if (r.h > newest) newest = r.h;
      if (name.startsWith("$") || DERIVED.has(name) || hasProtoKey(name)) continue;
      if (name.includes(".")) parts.push([name, r.v]); else out[name] = isObj(r.v) ? Object.create(null) : r.v;
    }
    for (const [name, v] of parts) {
      const dot = name.indexOf("."), top = name.slice(0, dot);
      if (Object.hasOwn(out, top) && isObj(out[top])) out[top][name.slice(dot + 1)] = v;
    }
    if (e.kind === "Item") out.updatedAt = Number(newest >> 16n);
    return out;
  }
  /** Whether markup stuck to the card `itemId` goes with it: the card was deleted, or the board has no such card
      (BoardMarkupPainter.CardGone). Markup stuck to nothing stays. */
  cardGone(itemId) {
    if (!str(itemId)) return false;
    const e = this.entities.get(itemId);
    return !e || (e.kind === "Item" && Reducer.deleted(e));
  }
  /** The live board: { meta, items, frames, strokes, stamps, comments, links }, lists in (createdAt, id) order. */
  view() {
    if (this._view) return this._view;
    const v = { meta: { id: this.boardId, title: "", overviewMarkdown: "" }, items: [], frames: [], strokes: [], stamps: [], comments: [], links: [], byId: new Map() };
    for (const [id, e] of this.entities) {
      if (e.kind === "Meta") { const m = this.materialize(id, e); v.meta = { id: this.boardId, title: str(m.title), overviewMarkdown: str(m.overviewMarkdown) }; continue; }
      if (!Reducer.live(e)) continue;
      const o = this.materialize(id, e);
      if (e.kind === "Item") {
        if (!ITEM_KINDS.includes(o.kind)) continue;
        o.x = num(o.x); o.y = num(o.y); o.w = clamp(num(o.w, 240), 24, 8000); o.h = clamp(num(o.h, 160), 24, 8000); o.z = num(o.z); o.rotation = num(o.rotation); o.createdAt = num(o.createdAt);
        v.items.push(o); v.byId.set(id, o);
      } else if (e.kind === "Frame") { o.x = num(o.x); o.y = num(o.y); o.w = Math.max(0, num(o.w)); o.h = Math.max(0, num(o.h)); o.createdAt = num(o.createdAt); v.frames.push(o); }
      else if (e.kind === "Stroke") { if (Array.isArray(o.points) && o.points.length) { o.createdAt = num(o.createdAt); v.strokes.push(o); } }
      else if (e.kind === "Stamp") { o.x = num(o.x); o.y = num(o.y); o.w = clamp(num(o.w, 72), 8, 2000); o.h = clamp(num(o.h, 36), 8, 2000); o.createdAt = num(o.createdAt); v.stamps.push(o); }
      else if (e.kind === "Comment") { o.x = num(o.x); o.y = num(o.y); o.createdAt = num(o.createdAt); v.comments.push(o); }
      else if (e.kind === "Link") { if (str(o.fromId) && str(o.toId)) { o.createdAt = num(o.createdAt); v.links.push(o); } }
    }
    v.strokes = v.strokes.filter((k) => !this.cardGone(k.attachedToItemId));
    v.stamps = v.stamps.filter((st) => !this.cardGone(st.attachedToItemId));
    v.comments = v.comments.filter((c) => !this.cardGone(c.targetItemId));
    const order = (a, b) => (a.createdAt !== b.createdAt ? a.createdAt - b.createdAt : a.id < b.id ? -1 : a.id > b.id ? 1 : 0);
    for (const k of ["items", "frames", "strokes", "stamps", "comments", "links"]) v[k].sort(order);
    return (this._view = v);
  }
}
function stampOf(clock, name) {
  const st = clock && isObj(clock.fields) ? own(clock.fields, name) : null;
  return st ? { h: toBig(st.h), a: str(st.a) } : { h: 0n, a: "" };
}

/** What a card is called in lists, mentions and the work card. */
function cardTitle(item, view) {
  const index = () => { let n = 0; for (const it of view.items) { if (it.kind === item.kind) n++; if (it.id === item.id) break; } return n; };
  const first = (t) => { const line = str(t).split(/\r?\n/).map((x) => x.trim()).find(Boolean) || ""; return Array.from(line).slice(0, 28).join(""); };
  switch (item.kind) {
    case "Markdown": return first(item.markdown && item.markdown.title) || first(item.markdown && item.markdown.text).replace(/^#+\s*/, "") || "마크다운 " + index();
    case "Sticky": return first(item.sticky && item.sticky.text) || "포스트잇 " + index();
    case "FilePin": return first(item.filePin && item.filePin.fileName) || "파일 " + index();
    case "Typo": return first(item.typo && item.typo.fontFamily) || "글꼴 견본 " + index();
    case "ColorToken": return "컬러 토큰 " + (str(item.colorToken && item.colorToken.seedHex).toUpperCase() || index());
    case "Compare": return "비교 " + index();
    case "AiTask": return first(item.aiTask && item.aiTask.summary) || "AI 작업 " + index();
    case "Ui": return first(item.ui && item.ui.title) || "라이브 카드 " + index();
    default: return first(item.image && item.image.caption) || "이미지 " + index();
  }
}
const KIND_LABEL = dict({ Image: "이미지", ColorToken: "컬러 토큰", Compare: "비교", Typo: "글꼴 견본", FilePin: "파일", Markdown: "마크다운", Sticky: "포스트잇", AiTask: "AI 작업", Ui: "라이브 카드" });
