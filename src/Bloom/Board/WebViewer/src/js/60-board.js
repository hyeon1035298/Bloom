// The board: viewport (pan, zoom), frames, links, the nine kinds of card, and the markup drawn over them.
const U = {
  theme: "dark", tool: "select", view: "board", markup: true, chatOpen: false,
  pan: { x: 0, y: 0 }, zoom: 1, sel: null, openPin: null, composer: null, stampKind: "approve", space: false, laserPress: 0,
  filter: new Map(),   // image card id → Normal | ValueL | Protan | Deutan | Tritan | FlipH | FlipV (this screen only)
  cmp: new Map(),      // compare card id → { ratio, diff } (this screen only until an editor lets go of the knob)
};
const ZOOM_MIN = 0.25, ZOOM_MAX = 3;
const D = {};          // the screen's fixed elements, made once in buildApp()
const cache = { frames: new Map(), cards: new Map(), stamps: new Map(), pins: new Map(), cursors: new Map() };
const blobUrl = new Map(); // sha256 → object URL, once loaded
const r2 = (v) => Math.round(v * 100) / 100;

// The built-in stamp pack: the eight Bloom draws, with the same words, tick and hue (BoardMarkupPainter.StampOf).
// `name` is what the stamp is called where its words carry a sign.
const STAMPS = dict({
  approve: { text: "승인", tick: true, color: "var(--stamp-ok)" },
  revise: { text: "수정", color: "var(--stamp-fix)" },
  question: { text: "질문 ?", name: "질문", color: "var(--stamp-ask)" },
  good: { text: "좋음", tick: true, color: "var(--stamp-info)" },
  star: { text: "중요 ★", name: "중요", color: "var(--stamp-ask)" },
  check: { text: "확인", tick: true, color: "var(--stamp-info)" },
  idea: { text: "아이디어", color: "var(--stamp-idea)" },
  hold: { text: "보류", color: "var(--stamp-hold)" },
});
const STAMP_ALIAS = dict({ ok: "approve", approved: "approve", fix: "revise", edit: "revise", ask: "question", checked: "check", like: "good" });
function stampSvg(kind) {
  const name = str(kind), key = STAMPS[name] ? name : STAMP_ALIAS[name];
  const def = STAMPS[key] || { text: Array.from(name || "표시").slice(0, 8).join(""), color: "var(--stamp-hold)" }; // a kind from a newer Bloom shows its name
  const wide = Array.from(def.text).reduce((n, ch) => n + (ch.charCodeAt(0) < 0x2000 ? 0.6 : 1), 0); // Latin letters, digits and signs take about half a Hangul letter
  const w = def.tick ? 92 : Math.max(62, Math.round(26 + wide * 18));
  const svg = s("svg", { viewBox: `0 0 ${w} 32`, width: "100%", height: "100%", preserveAspectRatio: "xMidYMid meet", "data-art": "" });
  svg.style.color = def.color;
  svg.appendChild(s("rect", { x: 1.6, y: 1.6, width: w - 3.2, height: 28.8, rx: 6, stroke: "currentColor", "stroke-width": 2.2 }));
  svg.appendChild(s("rect", { x: 5, y: 5, width: w - 10, height: 22, rx: 3.5, stroke: "currentColor", "stroke-width": 0.9, opacity: 0.7 }));
  const t = s("text", { x: def.tick ? 37 : w / 2 + 1, y: 21.2, "text-anchor": "middle", "font-size": 14, "font-weight": 700, "letter-spacing": 2.5, fill: "currentColor" });
  t.textContent = def.text;
  svg.appendChild(t);
  if (def.tick) svg.appendChild(s("path", { d: "M63 16.5l5 5 10-11", stroke: "currentColor", "stroke-width": 2.6, "stroke-linecap": "round", "stroke-linejoin": "round" }));
  return { svg, w };
}

/* ---- viewport ---- */
function plateRect() { return D.plate.getBoundingClientRect(); }
function toBoard(clientX, clientY) { const r = plateRect(); return { x: (clientX - r.left - U.pan.x) / U.zoom, y: (clientY - r.top - U.pan.y) / U.zoom }; }
function toScreen(x, y) { return { x: U.pan.x + x * U.zoom, y: U.pan.y + y * U.zoom }; }
function applyView(animate) {
  D.world.style.transition = animate ? "transform .28s cubic-bezier(.2,.7,.2,1)" : "";
  D.world.style.transform = `translate(${U.pan.x}px, ${U.pan.y}px) scale(${U.zoom})`;
  D.world.style.setProperty("--inv", String(1 / U.zoom));
  let cell = 24 * U.zoom;
  while (cell < 14) cell *= 2;
  D.grid.style.backgroundSize = `${cell}px ${cell}px`;
  D.grid.style.backgroundPosition = `${U.pan.x - cell / 2 + 4 * U.zoom}px ${U.pan.y - cell / 2 + 4 * U.zoom}px`;
  if (D.zoomLabel) D.zoomLabel.textContent = Math.round(U.zoom * 100) + "%";
  viewMoved(animate);
  placePopovers();
}
function zoomAt(clientX, clientY, zoom, animate) {
  const r = plateRect(), z = clamp(zoom, ZOOM_MIN, ZOOM_MAX);
  const bx = (clientX - r.left - U.pan.x) / U.zoom, by = (clientY - r.top - U.pan.y) / U.zoom;
  U.zoom = z;
  U.pan.x = clientX - r.left - bx * z;
  U.pan.y = clientY - r.top - by * z;
  applyView(animate);
}
function zoomStep(dir) {
  const stops = [0.25, 0.33, 0.5, 0.67, 0.75, 1, 1.25, 1.5, 2, 2.5, 3];
  const next = dir > 0 ? stops.find((x) => x > U.zoom + 0.001) : stops.slice().reverse().find((x) => x < U.zoom - 0.001);
  const r = plateRect();
  zoomAt(r.left + r.width / 2, r.top + r.height / 2, next || (dir > 0 ? ZOOM_MAX : ZOOM_MIN), true);
}
function contentBounds() {
  const v = view();
  if (!v) return null;
  let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
  const add = (x, y, w, hh) => { x0 = Math.min(x0, x); y0 = Math.min(y0, y); x1 = Math.max(x1, x + w); y1 = Math.max(y1, y + hh); };
  for (const f of v.frames) add(f.x, f.y - 26, f.w, f.h + 26);
  for (const it of v.items) add(it.x, it.y, it.w, it.h);
  for (const st of v.stamps) add(st.x, st.y, st.w, st.h);
  for (const c of v.comments) add(c.x - 4, c.y - 30, 34, 34);
  for (const k of v.strokes) for (const p of k.points) if (p && Number.isFinite(p.x) && Number.isFinite(p.y)) add(p.x, p.y, 0, 0);
  return Number.isFinite(x0) ? { x: x0, y: y0, w: x1 - x0, h: y1 - y0 } : null;
}
function fitView(animate) {
  const b = contentBounds(), r = plateRect();
  if (!b || !r.width) { U.zoom = 1; U.pan = { x: 40, y: 40 }; return applyView(animate); }
  const padX = 24, padTop = 28, padBottom = 88;
  const z = clamp(Math.min((r.width - padX * 2) / Math.max(1, b.w), (r.height - padTop - padBottom) / Math.max(1, b.h)), ZOOM_MIN, 1);
  U.zoom = z;
  U.pan.x = Math.round((r.width - b.w * z) / 2 - b.x * z);
  U.pan.y = Math.round(Math.max(padTop, (r.height - padBottom + padTop - b.h * z) / 2) - b.y * z);
  applyView(animate);
}
/** Brings a card to the middle of the board view (zooming out only when it would not fit), selects and flashes it. */
function focusCard(id) {
  const v = view(), it = v && v.byId.get(id);
  if (!it) return false;
  if (U.view !== "board") { U.view = "board"; renderAll(new Set(["layout", "header", "board"])); }
  const r = plateRect();
  const fit = Math.min((r.width - 120) / it.w, (r.height - 200) / it.h);
  U.zoom = clamp(Math.min(Math.max(U.zoom, 0.5), fit), ZOOM_MIN, ZOOM_MAX);
  U.pan.x = Math.round(r.width / 2 - (it.x + it.w / 2) * U.zoom);
  U.pan.y = Math.round((r.height - 60) / 2 - (it.y + it.h / 2) * U.zoom);
  applyView(true);
  select(id);
  requestAnimationFrame(() => { const c = cache.cards.get(id); if (c) { c.el.classList.remove("flash"); void c.el.offsetWidth; c.el.classList.add("flash"); } });
  return true;
}
function select(id) {
  if (U.sel === id) return;
  U.sel = id;
  dirty("sel", "work");
}

/* ---- keyed layers ---- */
function sync(layer, map, list, sigOf, build) {
  const keep = new Set();
  for (const o of list) {
    keep.add(o.id);
    const sig = sigOf(o), had = map.get(o.id);
    if (had && had.sig === sig) continue;
    const el = build(o);
    if (had) { if (had.el !== el) had.el.replaceWith(el); } else layer.appendChild(el); // a live card returns its own element again
    map.set(o.id, { el, sig });
  }
  for (const [id, c] of map) if (!keep.has(id)) { c.el.remove(); map.delete(id); }
}
function renderBoard() {
  const v = view();
  if (!v) return;
  const now = Date.now();
  sync(D.frames, cache.frames, v.frames, (f) => JSON.stringify(f) + "|" + v.items.filter((i) => i.frameId === f.id).length, (f) => buildFrame(f, v));
  const order = v.items.slice().sort((a, b) => a.z - b.z || a.createdAt - b.createdAt || (a.id < b.id ? -1 : 1));
  const edit = canEdit();
  sync(D.cards, cache.cards, v.items, (it) => {
    const lease = S.leases.get(it.id);
    return JSON.stringify(it) + "|" + (U.filter.get(it.id) || "") + "|" + JSON.stringify(U.cmp.get(it.id) || 0) + "|" + (lease && lease.until > now ? lease.nick : "") + "|" + edit;
  }, (it) => buildCard(it, v));
  uiPrune(v);
  order.forEach((it, i) => { const c = cache.cards.get(it.id); if (c) c.el.style.zIndex = String(i + 1); });
  renderLinks(v);
  renderStrokes(v);
  sync(D.stamps, cache.stamps, v.stamps, (o) => JSON.stringify(o), buildStamp);
  sync(D.pins, cache.pins, v.comments, (c) => JSON.stringify(c) + "|" + v.comments.indexOf(c) + "|" + (U.openPin === c.id), (c) => buildPin(c, v.comments.indexOf(c) + 1));
  if (U.sel && !v.byId.has(U.sel)) U.sel = null;
  if (U.openPin && !v.comments.some((c) => c.id === U.openPin)) U.openPin = null;
  renderSelection();
  renderPinPopover();
}
function renderSelection() {
  const v = view();
  for (const [id, c] of cache.cards) {
    const on = id === U.sel;
    c.el.classList.toggle("sel", on);
    const it = v && v.byId.get(id), want = on && canEdit() && it && !it.locked;
    const hd = c.el.querySelector(":scope > .hdl");
    if (want && !hd) c.el.appendChild(h("i.hdl", { data: { act: "resize" }, title: "크기 조절" }));
    else if (!want && hd) hd.remove();
  }
}

/* ---- frames, links ---- */
function buildFrame(f, v) {
  const count = v.items.filter((i) => i.frameId === f.id).length;
  const tag = h("div.ftag", { style: { left: f.x + 4 + "px", top: f.y - 26 + "px" } }, h("i", { style: { background: cssHex(f.colorTag) || null } }), str(f.title) || "이름 없는 프레임", count ? h("span", `카드 ${count}`) : null);
  return h("div", { data: { id: f.id } }, tag, h("div.frame", { style: { left: f.x + "px", top: f.y + "px", width: f.w + "px", height: f.h + "px" } }));
}
function edgePoint(box, tx, ty) {
  const cx = box.x + box.w / 2, cy = box.y + box.h / 2, dx = tx - cx, dy = ty - cy;
  if (!dx && !dy) return { x: cx, y: cy };
  const k = Math.min(dx ? (box.w / 2 + 6) / Math.abs(dx) : Infinity, dy ? (box.h / 2 + 6) / Math.abs(dy) : Infinity);
  return { x: cx + dx * k, y: cy + dy * k };
}
function renderLinks(v) {
  clear(D.links);
  for (const l of v.links) {
    const a = v.byId.get(l.fromId), b = v.byId.get(l.toId);
    if (!a || !b) continue;
    const p = edgePoint(a, b.x + b.w / 2, b.y + b.h / 2), q = edgePoint(b, a.x + a.w / 2, a.y + a.h / 2);
    const dashed = l.style === "DashedAiSource";
    const g = s("g", { "data-id": l.id, style: "color: var(--faint)", opacity: dashed ? 0.8 : 0.95 });
    g.appendChild(s("path", { d: `M${p.x} ${p.y}L${q.x} ${q.y}`, stroke: "currentColor", "stroke-width": 1.4, "stroke-linecap": "round", "stroke-dasharray": dashed ? "3 5" : null }));
    if (dashed) { g.appendChild(s("circle", { cx: p.x, cy: p.y, r: 3.2, fill: "var(--bg)", stroke: "currentColor", "stroke-width": 1.3 })); g.appendChild(s("circle", { cx: q.x, cy: q.y, r: 3.2, fill: "var(--card)", stroke: "currentColor", "stroke-width": 1.3 })); }
    else { const an = Math.atan2(q.y - p.y, q.x - p.x), w = 7; g.appendChild(s("path", { d: `M${q.x} ${q.y}L${q.x - w * Math.cos(an - 0.45)} ${q.y - w * Math.sin(an - 0.45)}M${q.x} ${q.y}L${q.x - w * Math.cos(an + 0.45)} ${q.y - w * Math.sin(an + 0.45)}`, stroke: "currentColor", "stroke-width": 1.4, "stroke-linecap": "round" })); }
    D.links.appendChild(g);
  }
}

/* ---- markup: strokes, stamps, pin comments ---- */
function strokePath(tool, pts) {
  const P = pts.filter((p) => p && Number.isFinite(p.x) && Number.isFinite(p.y));
  if (!P.length) return "";
  const a = P[0], b = P[P.length - 1];
  if (tool === "Rect") return `M${a.x} ${a.y}H${b.x}V${b.y}H${a.x}Z`;
  if (tool === "Ellipse") { const rx = Math.abs(b.x - a.x) / 2, ry = Math.abs(b.y - a.y) / 2, cx = (a.x + b.x) / 2, cy = (a.y + b.y) / 2; return `M${cx - rx} ${cy}a${rx} ${ry} 0 1 0 ${rx * 2} 0a${rx} ${ry} 0 1 0 ${-rx * 2} 0Z`; }
  if (tool === "Line" || tool === "Arrow") {
    let d = `M${a.x} ${a.y}L${b.x} ${b.y}`;
    if (tool === "Arrow") { const an = Math.atan2(b.y - a.y, b.x - a.x), w = 11; d += `M${b.x} ${b.y}L${b.x - w * Math.cos(an - 0.5)} ${b.y - w * Math.sin(an - 0.5)}M${b.x} ${b.y}L${b.x - w * Math.cos(an + 0.5)} ${b.y - w * Math.sin(an + 0.5)}`; }
    return d;
  }
  if (P.length === 1) return `M${a.x} ${a.y}l0.01 0`;
  let d = `M${a.x} ${a.y}`;
  for (let i = 1; i < P.length - 1; i++) d += `Q${P[i].x} ${P[i].y} ${(P[i].x + P[i + 1].x) / 2} ${(P[i].y + P[i + 1].y) / 2}`;
  return d + `L${b.x} ${b.y}`;
}
function strokeEl(k) {
  const hi = k.tool === "Highlighter";
  const opacity = clamp(num(k.opacity, 1), 0.05, 1);
  return s("path", { "data-id": k.id, d: strokePath(str(k.tool, "Pen"), k.points.slice(0, 5000)), stroke: inkHex(k.colorHex, "var(--mark)"), "stroke-width": clamp(num(k.width, 2), 0.5, 64),
    "stroke-linecap": hi ? "butt" : "round", "stroke-linejoin": "round", opacity: hi && opacity > 0.9 ? 0.4 : opacity });
}
/** The strokes of the view; one stuck to a card that is gone is not among them (Reducer.cardGone), as with the stamps and pins. */
function renderStrokes(v) {
  const draft = D.marks.querySelector("[data-draft]");
  clear(D.marks);
  for (const k of v.strokes) D.marks.appendChild(strokeEl(k));
  if (draft) D.marks.appendChild(draft);
}
function buildStamp(o) {
  const el = h("div.stampv", { data: { id: o.id }, style: { left: o.x + "px", top: o.y + "px", width: o.w + "px", height: o.h + "px", transform: `rotate(${num(o.rotation)}deg)` } });
  if (isSha256(o.customAssetHash)) el.appendChild(assetImg(o.customAssetHash, o.customAssetExtension, "스탬프"));
  else el.appendChild(stampSvg(str(o.stampKind)).svg);
  return el;
}
function buildPin(c, index) {
  const done = !!c.resolved;
  return h("div.pinc" + (done ? ".done" : "") + (U.openPin === c.id ? ".open" : ""), { data: { id: c.id }, style: { left: c.x + "px", top: c.y + "px" } },
    h("button", { type: "button", data: { act: "pin" }, "aria-label": `핀 코멘트 ${index}, ${str(c.author)}`, html: done ? ic("check", 12, 3) : "" }, done ? null : String(index)));
}
function placePopovers() {
  const v = view();
  if (D.pinPop && U.openPin && v) {
    const c = v.comments.find((x) => x.id === U.openPin);
    if (c) placeNear(D.pinPop, c.x, c.y);
  }
  if (D.composer && U.composer) placeNear(D.composer, U.composer.x, U.composer.y);
  placeWork();
}
function placeNear(pop, bx, by) {
  const r = plateRect(), p = toScreen(bx, by), w = pop.offsetWidth || 264, hh = pop.offsetHeight || 120;
  pop.style.left = clamp(p.x + 14, 8, Math.max(8, r.width - w - 8)) + "px";
  pop.style.top = clamp(p.y - 6, 8, Math.max(8, r.height - hh - 72)) + "px";
}
function renderPinPopover() {
  if (D.pinPop) { D.pinPop.remove(); D.pinPop = null; }
  const v = view(), c = v && U.openPin ? v.comments.find((x) => x.id === U.openPin) : null;
  if (!c) return;
  const target = c.targetItemId ? v.byId.get(c.targetItemId) : null;
  const pop = h("div.pop.cpop", { role: "dialog", "aria-label": "핀 코멘트" },
    h("div.who", h("i.av.xs", initials(c.author)), h("b.cut", str(c.author) || "이름 없음"), h("span", c.createdAt ? timeFmt.format(new Date(c.createdAt)) : ""), h("span.grow"),
      h("span.chipx", { style: { height: "18px" } }, c.resolved ? "해결됨" : "열림")),
    h("p", str(c.text)),
    h("div.rowb",
      target ? h("button.btn.ghost.sm", { type: "button", html: ic("aim", 12, 1.9), onclick: () => focusCard(target.id) }, h("span.cut", { style: { maxWidth: "110px" } }, cardTitle(target, v))) : null,
      h("span.grow"),
      canEdit() ? h("button.btn.raised.sm", { type: "button", html: ic("check", 12, 2.4), onclick: () => commit("review", [makeOp("UpsertComment", c.id, null, { ...c, resolved: !c.resolved })]) }, c.resolved ? "다시 열기" : "해결") : null,
      h("button.ib.s24", { type: "button", "aria-label": "닫기", html: ic("x", 14), onclick: () => { U.openPin = null; dirty("board"); } })));
  D.plate.appendChild(pop);
  D.pinPop = pop;
  placeNear(pop, c.x, c.y);
}
function openComposer(x, y, targetItemId, preset) {
  closeComposer();
  if (!canReview()) return toast("보기 전용 링크에서는 코멘트를 남길 수 없습니다", "err");
  U.composer = { x, y, targetItemId: targetItemId || null };
  const ta = h("textarea", { placeholder: "코멘트 입력", maxlength: 2000, "aria-label": "코멘트" });
  ta.value = preset || "";
  const submit = () => { const text = ta.value.trim(); if (!text) return ta.focus(); const c = U.composer; closeComposer(); createComment(c.x, c.y, text, c.targetItemId); };
  ta.addEventListener("keydown", (e) => { if (e.key === "Enter" && (e.ctrlKey || e.metaKey)) { e.preventDefault(); submit(); } else if (e.key === "Escape") { e.preventDefault(); closeComposer(); } e.stopPropagation(); });
  D.composer = h("div.pop.cpop", { role: "dialog", "aria-label": "새 핀 코멘트" },
    h("div.who", h("i.av.xs.me", initials(S.nick)), h("b.cut", S.nick), h("span", targetItemId ? "카드에 연결" : "보드에 남김")),
    ta, h("div.rowb", h("span.grow"), h("button.btn.ghost.sm", { type: "button", onclick: closeComposer }, "취소"), h("button.btn.pri.sm", { type: "button", onclick: submit }, "남기기")));
  D.plate.appendChild(D.composer);
  placeNear(D.composer, x, y);
  ta.focus();
}
function closeComposer() { if (D.composer) D.composer.remove(); D.composer = null; U.composer = null; }

function renderCursors() {
  const now = Date.now(), list = [];
  for (const [id, c] of S.cursors) { if (now - c.at > 12000) { S.cursors.delete(id); continue; } list.push({ id, x: c.x, y: c.y, nick: peerNick(id) || "게스트" }); }
  sync(D.cursors, cache.cursors, list, (c) => c.nick, (c) => h("div.cur.mkc", { data: { id: c.id } }, h("div", { html: '<svg width="18" height="18" viewBox="0 0 18 18" aria-hidden="true"><path d="M2 2l5.2 13.2 2-5.6 5.6-2z" stroke-width="1.4" stroke-linejoin="round"/></svg>' }, h("b", c.nick))));
  for (const c of list) { const e = cache.cursors.get(c.id); if (e) e.el.style.transform = `translate(${c.x}px, ${c.y}px)`; }
}
setInterval(() => { if (S.cursors.size) dirty("cursors"); }, 4000);

/* ---- cards ---- */
function assetImg(sha, extension, alt) {
  const img = h("img", { alt: alt || "", draggable: "false", decoding: "async" });
  if (!isSha256(sha)) return img;
  const ready = blobUrl.get(sha);
  if (ready) { img.src = ready; return img; }
  img.hidden = true;
  loadBlob(sha, extension).then((b) => { blobUrl.set(sha, b.url); img.src = b.url; img.hidden = false; }, () => { const ph = h("div.ph", "이미지를 불러오지 못했습니다"); img.replaceWith(ph); });
  return img;
}
const FILTER_CSS = dict({ ValueL: "url(#fx-value)", Protan: "url(#fx-protan)", Deutan: "url(#fx-deutan)", Tritan: "url(#fx-tritan)" });
const FILTER_LABEL = dict({ Normal: "원본", ValueL: "명도", Protan: "적색맹", Deutan: "녹색맹", Tritan: "청색맹", FlipH: "좌우 반전", FlipV: "상하 반전" });
function filterOf(it) { return U.filter.get(it.id) || (FILTER_LABEL[str(it.image && it.image.filter)] ? it.image.filter : "Normal"); }
function applyFilter(img, f) {
  img.style.filter = FILTER_CSS[f] || "";
  img.style.transform = f === "FlipH" ? "scaleX(-1)" : f === "FlipV" ? "scaleY(-1)" : "";
}
function cardShell(it, cls, inner) {
  return h("div.card" + (cls || ""), { data: { id: it.id, kind: it.kind }, style: { left: it.x + "px", top: it.y + "px", width: it.w + "px", height: it.h + "px", transform: it.rotation ? `rotate(${it.rotation}deg)` : null } },
    inner, it.locked ? h("i.lockpin", { title: "고정됨", html: ic("pin", 12, 2) }) : null);
}
function buildCard(it, v) {
  try {
    switch (it.kind) {
      case "Image": return cardImage(it, v);
      case "ColorToken": return cardColor(it);
      case "Compare": return cardCompare(it, v);
      case "Typo": return cardTypo(it);
      case "FilePin": return cardFile(it);
      case "Markdown": return cardMarkdown(it);
      case "Sticky": return cardSticky(it);
      case "Ui": return cardUi(it, v);
      default: return cardAi(it, v);
    }
  } catch { return cardShell(it, "", h("div.cin", h("div.art", h("div.ph", "표시할 수 없는 카드입니다")))); }
}
function cardImage(it, v) {
  const im = it.image || {}, f = filterOf(it);
  const img = assetImg(im.assetHash, im.extension, cardTitle(it, v));
  applyFilter(img, f);
  const pal = (Array.isArray(im.paletteHex) ? im.paletteHex : []).map(cssHex).filter(Boolean).slice(0, 8);
  const cvd = ["Protan", "Deutan", "Tritan"];
  const setF = (next) => { U.filter.set(it.id, next); dirty("board", "work"); };
  return cardShell(it, "", h("div.cin",
    h("div.art", { "data-art": "" }, img),
    pal.length ? h("div.pal", pal.map((c) => h("i", { style: { background: c } }))) : null,
    h("div.foot", h("span.grow.cut", cardTitle(it, v)), num(im.originalWidth) ? h("span.num", { style: { color: "var(--faint)" } }, `${im.originalWidth}×${im.originalHeight}`) : null,
      h("div.duo",
        h("button", { type: "button", "aria-pressed": String(f === "ValueL"), title: "명도만 보기", onclick: () => setF(f === "ValueL" ? "Normal" : "ValueL") }, "명도"),
        h("button", { type: "button", "aria-pressed": String(cvd.includes(f)), title: "색각 이상 미리보기", onclick: () => setF(cvd[cvd.indexOf(f) + 1] || (cvd.includes(f) ? "Normal" : "Protan")) }, cvd.includes(f) ? FILTER_LABEL[f] : "CVD")))));
}
function scaleStrip(scale, height, radius, onPick) {
  return h("div.strip", { style: { height: height ? height + "px" : null, "--sr": radius + "px" } }, scale.colors.map((c, i) => {
    const hex = toHex(c), cls = "step" + (i === scale.seedIndex ? ".seed" : "");
    return onPick ? h("button." + cls, { type: "button", style: { background: hex }, title: `${scale.steps[i]} · ${hex}`, "aria-label": `${scale.steps[i]} ${hex} 복사`, onclick: () => onPick(scale.steps[i], hex) })
      : h("div." + cls, { style: { background: hex } });
  }));
}
function pairInfo(token, scale) {
  const p = token.selectedPair, fg = p && parseHex(p.fgHex), bg = p && parseHex(p.bgHex);
  if (!fg || !bg) return null;
  const stepOf = (c) => { const i = scale.colors.findIndex((x) => x.join() === c.join()); return i < 0 ? null : scale.steps[i]; };
  const fs = stepOf(fg), bs = stepOf(bg);
  return { fg, bg, ...contrastOf(fg, bg), label: fs != null && bs != null ? `${fs} / ${bs}` : `${toHex(fg)} / ${toHex(bg)}` };
}
const SOURCE_LABEL = dict({ Seed: "시드", Frame: "프레임 팔레트", Selection: "선택한 카드" });
function cardColor(it) {
  const t = it.colorToken || {}, scale = tokenScale(t), seed = cssHex(t.seedHex), pair = pairInfo(t, scale);
  const strip = scaleStrip(scale, 0, 8);
  Object.assign(strip.style, { marginTop: "12px", flex: "1 1 20px", minHeight: "14px", maxHeight: "56px" });
  strip.dataset.art = "";
  return cardShell(it, "", h("div.cin.cpad",
    h("div.chead", h("i.cdot", { style: { background: seed || "var(--chip)" } }), h("b", "컬러 토큰"), h("span.chipx", { style: { height: "20px" } }, SOURCE_LABEL[t.sourceMode] || "시드"), h("span.grow"), h("span.mono", { style: { fontSize: "12px", color: "var(--dim)" } }, seed || "")),
    scale.colors.length ? [strip,
      h("div.steplabs", { style: { marginTop: "6px" } }, scale.steps.map((n, i) => h("span.steplab.num" + (i === scale.seedIndex ? ".on" : ""), String(n))))] : h("div.note", "시드 색이 아직 없습니다"),
    pair ? h("div.row", { style: { margin: "12px 0 14px", gap: "9px", height: "30px", flex: "none", whiteSpace: "nowrap" } },
      h("span.smp", { "data-art": "", style: { background: toHex(pair.bg), color: toHex(pair.fg) } }, "가Aa"),
      h("span.row.sb", { style: { gap: "6px", fontSize: "12.5px" } }, pair.wc >= 4.5 ? h("span.okc", { html: ic("check", 12, 3.4) }) : h("i.dot.warn"), `Lc ${pair.lc} · ${pair.grade}`),
      h("span.num", { style: { fontSize: "12px", color: "var(--faint)" } }, `WCAG ${pair.wc.toFixed(1)}:1`), h("span.grow"), h("span.chipx.num", pair.label)) : h("div", { style: { height: "14px", flex: "none" } })));
}
function cmpState(it) { return U.cmp.get(it.id) || { ratio: clamp(num(it.compare && it.compare.splitRatio, 0.5), 0, 1), diff: str(it.compare && it.compare.mode) === "Diff" }; }
function cardCompare(it, v) {
  const c = it.compare || {}, st = cmpState(it), pct = Math.round(st.ratio * 100);
  const a = assetImg(c.assetHashA, c.extensionA, "이전"), b = assetImg(c.assetHashB, c.extensionB, "이후");
  const art = h("div.art", { "data-art": "" });
  if (st.diff) {
    const cv = h("canvas", { "aria-label": "차이 보기" });
    const note = h("span.abchip", { style: { left: "8px" } }, "차이 계산 중");
    art.append(cv, note);
    diffInto(cv, c).then((share) => { note.textContent = share == null ? "차이를 계산할 수 없습니다" : `달라진 영역 ${share.toFixed(1)}%`; });
  } else {
    art.append(a, h("div", { data: { role: "after" }, style: { position: "absolute", inset: "0", clipPath: `inset(0 0 0 ${pct}%)` } }, b),
      h("span.abchip", { style: { left: "8px" } }, "Before"), h("span.abchip", { style: { right: "8px" } }, "After"),
      h("div.curtain", { style: { left: pct + "%" } }, h("i.knob", { data: { act: "knob" }, role: "slider", "aria-label": "비교 위치", "aria-valuemin": "0", "aria-valuemax": "100", "aria-valuenow": String(pct), tabindex: "0", html: ic("split", 14, 2) })));
  }
  return cardShell(it, "", h("div.cin", art,
    h("div.foot", h("span.grow.cut", cardTitle(it, v)), st.diff ? null : h("span.num", { data: { role: "pct" }, style: { color: "var(--faint)" } }, pct + "%"), h("span.vr", { style: { margin: "0 3px" } }), h("span", "디프"),
      h("button.sw", { type: "button", role: "switch", "aria-pressed": String(st.diff), "aria-label": "차이 보기", onclick: () => { U.cmp.set(it.id, { ...st, diff: !st.diff }); dirty("board", "work"); } }))));
}
/** Draws where A and B differ into `canvas`: the unchanged parts as a dim grey of A, the changed ones in the accent. */
async function diffInto(canvas, c) {
  try {
    const [A, B] = await Promise.all([loadBlob(c.assetHashA, c.extensionA), loadBlob(c.assetHashB, c.extensionB)]);
    const [ia, ib] = await Promise.all([A, B].map((x) => createImageBitmap(new Blob([x.bytes]))));
    const w = Math.min(640, ia.width), hh = Math.max(1, Math.round(w * ia.height / ia.width));
    canvas.width = w; canvas.height = hh;
    const ctx = canvas.getContext("2d", { willReadFrequently: true });
    ctx.drawImage(ia, 0, 0, w, hh);
    const pa = ctx.getImageData(0, 0, w, hh);
    ctx.drawImage(ib, 0, 0, w, hh);
    const pb = ctx.getImageData(0, 0, w, hh).data, d = pa.data;
    let changed = 0;
    for (let i = 0; i < d.length; i += 4) {
      const delta = Math.max(Math.abs(d[i] - pb[i]), Math.abs(d[i + 1] - pb[i + 1]), Math.abs(d[i + 2] - pb[i + 2]));
      const g = 0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2];
      if (delta > 24) { changed++; const k = clamp(delta / 160, 0.45, 1); d[i] = 60 + 180 * k; d[i + 1] = 40 + 50 * k; d[i + 2] = 70 + 70 * k; }
      else { const q = 40 + g * 0.42; d[i] = q; d[i + 1] = q; d[i + 2] = q + 4; }
      d[i + 3] = 255;
    }
    ctx.putImageData(pa, 0, 0);
    return (changed / (w * hh)) * 100;
  } catch { return null; }
}
const fontFaces = new Map();   // family name → the load under way or done
const boardFonts = new Set();  // every FontFace made from a board file and added to document.fonts
let fontEpoch = 0;             // goes up at each wipe: a face still loading then is not added afterwards
function typoFamily(t) {
  const fallback = '"Pretendard", "Segoe UI", "Malgun Gothic", sans-serif';
  if (isSha256(t.assetHash)) {
    const name = "bloom-" + t.assetHash.slice(0, 16), epoch = fontEpoch;
    if (!fontFaces.has(name)) fontFaces.set(name, loadBlob(t.assetHash, t.assetExtension).then((b) => { const face = new FontFace(name, b.bytes.buffer); return face.load().then(() => { if (epoch !== fontEpoch) return; document.fonts.add(face); boardFonts.add(face); dirty("board", "work"); }); }).catch(() => {}));
    return `"${name}", ${fallback}`;
  }
  const fam = str(t.fontFamily).replace(/["\\\n\r;{}]/g, "").trim().slice(0, 80);
  return fam ? `"${fam}", ${fallback}` : fallback;
}
/** Takes the board's decrypted fonts out of the page (the wipe after a revocation or the share's end). */
function dropFonts() {
  fontEpoch++;
  for (const face of boardFonts) document.fonts.delete(face);
  boardFonts.clear();
  fontFaces.clear();
}
function typoSpec(t, scale) {
  return h("div", { "data-art": "", style: { fontFamily: typoFamily(t), fontSize: clamp(num(t.fontSize, 32), 6, 400) * (scale || 1) + "px", lineHeight: String(clamp(num(t.lineHeight, 1.4), 0.6, 4)), letterSpacing: clamp(num(t.letterSpacing), -20, 60) * (scale || 1) + "px", fontWeight: "600", whiteSpace: "pre-wrap" } }, str(t.sampleText) || "빛이 머무는 자리 Aa 123");
}
function cardTypo(it) {
  const t = it.typo || {};
  return cardShell(it, "", h("div.cin.cpad",
    h("div.chead", h("b.cut", str(t.fontFamily) || "글꼴 견본"), h("span.chipx.line", { style: { height: "20px" } }, isSha256(t.assetHash) ? "보드 글꼴 ." + (str(t.assetExtension) || "otf") : "설치 글꼴"), h("span.grow")),
    h("div.spec", typoSpec(t)),
    h("div.row", { style: { margin: "10px 0 14px", gap: "6px", height: "24px", flex: "none", whiteSpace: "nowrap" } }, h("span.chipx.num", `${num(t.fontSize, 32)}px / ${num(t.lineHeight, 1.4)}`), h("span.chipx.num", `자간 ${num(t.letterSpacing)}`))));
}
function cardFile(it) {
  const p = it.filePin || {}, embedded = str(p.storageMode, "Embedded") !== "LocalPath", ext = str(p.extension).toUpperCase().slice(0, 4);
  return cardShell(it, "", h("div.cin", h("div.pinrow",
    h("div.pthumb", { "data-art": "" }, isSha256(p.previewThumbHash) ? assetImg(p.previewThumbHash, "png", "") : ext ? ext : h("span", { html: ic("file", 18) })),
    h("div.grow", h("div.sb.cut", { style: { fontSize: "13px", lineHeight: "18px" } }, str(p.fileName) || "이름 없는 파일"),
      h("div.row", { style: { marginTop: "4px", gap: "6px", fontSize: "11.5px", lineHeight: "16px", color: "var(--dim)", whiteSpace: "nowrap" } },
        embedded ? [h("i.led"), h("span.cut", `${bytesLabel(p.bytes)}, 보드에 내장`)] : h("span.chipx", { style: { height: "20px", padding: "0 8px 0 7px" }, html: ic("pc", 11) }, `${bytesLabel(p.bytes)}, 호스트 PC 전용`))))));
}
function cardMarkdown(it) {
  const m = it.markdown || {}, lease = S.leases.get(it.id), held = lease && lease.until > Date.now() && lease.actorId !== S.clientId;
  const onToggle = canEdit() && !held ? (line, checked) => commit("op", [makeOp("SetField", it.id, "markdown.text", toggleTask(str(m.text), line, checked))]) : null;
  const r = renderMarkdown(str(m.text), onToggle);
  return cardShell(it, "", h("div.cin", { style: { padding: "13px 14px 0 16px" } },
    h("div.chead", { style: { height: "22px" } }, h("b.grow.cut", str(m.title) || "제목 없는 문서"), held ? h("span.chipx.lease", { style: { height: "20px" } }, `${lease.nick} 편집 중`) : null),
    r.tasks ? h("div.row", { style: { height: "18px", gap: "5px", fontSize: "11.5px", color: "var(--faint)", margin: "2px 0 3px", flex: "none" } }, h("span", `${r.done} / ${r.tasks} 완료`)) : null,
    h("div.mdbody", r.el)));
}
function cardSticky(it) {
  const st = it.sticky || {}, slot = ["Amber", "Rose", "Mint", "Sky", "Lavender", "Neutral"].includes(st.colorSlot) ? st.colorSlot : "Amber";
  const el = cardShell(it, "", h("div.cin", str(st.text)));
  el.className = "card sticky";
  el.dataset.slot = slot;
  return el;
}
const AI_STATUS = dict({ Running: ["진행 중", ""], NeedsApproval: ["승인 대기", "warn"], Question: ["질문 대기", "warn"], Done: ["완료", ""], Failed: ["실패", "off"] });
const AI_SOURCE = dict({ Lab: "디자인 실험실", Chat: "AI 채팅", ExternalThread: "외부 스레드" });
function cardAi(it, v) {
  const a = it.aiTask || {}, st = AI_STATUS[a.status] || AI_STATUS.Running, src = AI_SOURCE[a.sourceKind] || AI_SOURCE.Chat;
  const made = (Array.isArray(a.resultItemIds) ? a.resultItemIds : []).filter((id) => v.byId.has(id)).length;
  return cardShell(it, "", h("div.cin", { style: { padding: "12px 12px 0" } },
    h("div.chead", h("i.tile", { html: ic("spark", 14) }), h("b.grow.cut", { style: { fontSize: "13px" } }, str(a.labKind) || src), a.status === "Running" ? h("span.spin", { style: { width: "12px", height: "12px" } }) : h("i.led" + (st[1] ? "." + st[1] : "")), h("span", { style: { fontSize: "12px", color: "var(--dim)" } }, st[0])),
    h("div", { style: { marginTop: "9px", fontSize: "12px", lineHeight: "18px", color: "var(--dim)", flex: "1", minHeight: "0", overflow: "hidden", wordBreak: "keep-all" } }, str(a.summary) || "요약이 아직 없습니다"),
    h("div.bar" + (a.status === "Done" ? ".done" : a.status === "Failed" ? ".fail" : ""), { style: { marginTop: "7px" } }, h("i")),
    h("div.row", { style: { margin: "8px 0 10px", height: "20px", gap: "6px", fontSize: "11.5px", color: "var(--faint)", flex: "none", whiteSpace: "nowrap" } }, h("span.grow.cut", src), made ? h("span", `만든 카드 ${made}`) : null)));
}

/* ---- making things ---- */
function topZ() { const v = view(); return v ? v.items.reduce((m, i) => Math.max(m, i.z), 0) + 1 : 1; }
function frameAt(x, y) { const v = view(); const f = v && v.frames.slice().reverse().find((fr) => x >= fr.x && x <= fr.x + fr.w && y >= fr.y && y <= fr.y + fr.h); return f ? f.id : null; }
function createSticky(x, y, text, slot) {
  const t = str(text).slice(0, 4000), lines = Math.max(2, Math.ceil(Array.from(t).length / 13) + (t.match(/\n/g) || []).length);
  const item = { id: newId(), kind: "Sticky", x: r2(x), y: r2(y), w: 200, h: clamp(24 + lines * 20, 84, 320), z: topZ(), rotation: 0, locked: false, createdAt: Date.now(), sticky: { text: t, colorSlot: slot || "Amber" } };
  const frame = frameAt(x, y);
  if (frame) item.frameId = frame;
  return commit("op", [makeOp("UpsertItem", item.id, null, item)]) ? item : null;
}
function createMarkdown(x, y) {
  const item = { id: newId(), kind: "Markdown", x: r2(x), y: r2(y), w: 320, h: 200, z: topZ(), rotation: 0, locked: false, createdAt: Date.now(), markdown: { title: "새 문서", text: "", expandedInDocView: false } };
  const frame = frameAt(x, y);
  if (frame) item.frameId = frame;
  return commit("op", [makeOp("UpsertItem", item.id, null, item)]) ? item : null;
}
function createComment(x, y, text, targetItemId) {
  const c = { id: newId(), x: r2(x), y: r2(y), author: S.nick, text: str(text).slice(0, 2000), createdAt: Date.now(), resolved: false };
  if (targetItemId) c.targetItemId = targetItemId;
  return commit("review", [makeOp("UpsertComment", c.id, null, c)]) ? c : null;
}
/** A stamp of the usual size centred on (x, y), or with `box` ({ x, y, w, h }, a drag of the stamp tool) in that box. */
function createStamp(x, y, kind, itemId, box) {
  const { w } = stampSvg(kind), b = box || { x: x - w / 2, y: y - 16, w, h: 32 };
  const st = { id: newId(), stampKind: kind, x: r2(b.x), y: r2(b.y), w: r2(b.w), h: r2(b.h), rotation: [-8, -6, -4, 4, 6][Math.floor(Math.random() * 5)], createdAt: Date.now() };
  if (itemId) st.attachedToItemId = itemId;
  if (!commit("review", [makeOp("UpsertStamp", st.id, null, st)])) return null;
  S.mine.add(st.id);
  return st;
}
/** The box a drag of the stamp tool from `a` to `b` gives: the stamp's own proportions, from the press towards the
    pointer, half to twelve times its usual size (Bloom's own board: WpfBoardSurface.StampIn). */
function stampBox(kind, a, b) {
  const { w } = stampSvg(kind), k = clamp(Math.max(Math.abs(b.x - a.x) / w, Math.abs(b.y - a.y) / 32), 0.5, 12);
  const bw = w * k, bh = 32 * k;
  return { x: b.x < a.x ? a.x - bw : a.x, y: b.y < a.y ? a.y - bh : a.y, w: bw, h: bh };
}
function thin(points, eps) { // Ramer–Douglas–Peucker
  if (points.length <= 2) return points.slice();
  const keep = new Uint8Array(points.length); keep[0] = keep[points.length - 1] = 1;
  const stack = [[0, points.length - 1]];
  while (stack.length) {
    const [a, b] = stack.pop(); if (b - a < 2) continue;
    const A = points[a], B = points[b], dx = B.x - A.x, dy = B.y - A.y, len2 = dx * dx + dy * dy;
    let worst = eps, at = -1;
    for (let i = a + 1; i < b; i++) { const t = len2 ? clamp(((points[i].x - A.x) * dx + (points[i].y - A.y) * dy) / len2, 0, 1) : 0; const d = Math.hypot(points[i].x - (A.x + dx * t), points[i].y - (A.y + dy * t)); if (d > worst) { worst = d; at = i; } }
    if (at >= 0) { keep[at] = 1; stack.push([a, at], [at, b]); }
  }
  return points.filter((_, i) => keep[i]);
}
function createStroke(points, itemId) {
  const pts = thin(points, 0.6 / U.zoom).slice(0, 4000).map((p) => ({ x: r2(p.x), y: r2(p.y), p: p.p }));
  const k = { id: newId(), tool: "Pen", colorHex: U.theme === "light" ? "#D8382F" : "#F0716A", width: 2.6, opacity: 1, points: pts, createdAt: Date.now() };
  if (itemId) k.attachedToItemId = itemId;
  if (!commit("review", [makeOp("UpsertStroke", k.id, null, k)])) return null;
  S.mine.add(k.id);
  return k;
}

/* ---- the eraser: strokes and stamps under the pointer, as Bloom's own board takes them (WpfBoardSurface.EraseAt) ---- */
/** An edit link takes any mark; a view link that may review only the marks this connection drew. */
const canErase = (id) => canEdit() || (canReview() && S.mine.has(id));
function segDist(p, a, b) {
  const dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
  const t = len2 ? clamp(((p.x - a.x) * dx + (p.y - a.y) * dy) / len2, 0, 1) : 0;
  return Math.hypot(p.x - (a.x + dx * t), p.y - (a.y + dy * t));
}
/** Board distance from p to what a stroke draws: its outline for rectangles and ellipses, its polyline otherwise. */
function strokeDist(k, p) {
  const P = (k.points || []).filter((q) => q && Number.isFinite(q.x) && Number.isFinite(q.y));
  if (!P.length) return Infinity;
  if (P.length === 1) return Math.hypot(p.x - P[0].x, p.y - P[0].y);
  if (k.tool === "Rect" || k.tool === "Ellipse") {
    const a = P[0], b = P[P.length - 1], l = Math.min(a.x, b.x), r = Math.max(a.x, b.x), t = Math.min(a.y, b.y), bt = Math.max(a.y, b.y);
    if (k.tool === "Rect") {
      const c = [{ x: l, y: t }, { x: r, y: t }, { x: r, y: bt }, { x: l, y: bt }];
      return Math.min(...c.map((q, i) => segDist(p, q, c[(i + 1) % 4])));
    }
    const rx = Math.max(0.5, (r - l) / 2), ry = Math.max(0.5, (bt - t) / 2), nx = (p.x - l - rx) / rx, ny = (p.y - t - ry) / ry;
    return Math.abs(Math.hypot(nx, ny) - 1) * Math.min(rx, ry);
  }
  let best = Infinity;
  for (let i = 1; i < P.length; i++) best = Math.min(best, segDist(p, P[i - 1], P[i]));
  return best;
}
/** Takes the marks under p into the drag's `gone` (hidden at once; deleted in one batch when the drag ends). */
function eraseAt(d, p) {
  const v = view();
  if (!v || !U.markup) return;
  const near = 7 / U.zoom;
  for (const st of v.stamps) {
    if (d.gone.has(st.id) || !canErase(st.id) || p.x < st.x || p.y < st.y || p.x > st.x + Math.max(1, st.w) || p.y > st.y + Math.max(1, st.h)) continue;
    d.gone.set(st.id, "Stamp");
    const el = cache.stamps.get(st.id); if (el && el.el) el.el.style.visibility = "hidden";
  }
  for (const k of v.strokes) {
    if (d.gone.has(k.id) || !canErase(k.id) || strokeDist(k, p) > near + clamp(num(k.width, 2), 0.5, 64) / 2) continue;
    d.gone.set(k.id, "Stroke");
    const el = D.marks.querySelector(`[data-id="${CSS.escape(k.id)}"]`); if (el) el.style.visibility = "hidden";
  }
}
function commitErase(d) {
  if (!d.gone.size) return;
  const b = newId(), ops = [];
  for (const [id, kind] of d.gone) ops.push(makeOp("Delete" + kind, id, null, undefined, b));
  if (!commit(canEdit() ? "op" : "review", ops)) return unhide(d);
  for (const id of d.gone.keys()) S.mine.delete(id);
}
/** What an eraser drag hid comes back (the drag was cancelled, or this link may not send it). */
function unhide(d) {
  for (const id of d.gone.keys()) { const e = cache.stamps.get(id); if (e && e.el) e.el.style.visibility = ""; }
  dirty("board"); // the strokes are drawn again from the view
}

/* ---- the laser: everyone's trails, fading as Bloom's own do (WpfBoardSurface.LaserFadeMs); never kept ---- */
const LASER_FADE_MS = 900;
const lasers = [];   // { owner, press, x, y, at }, oldest first; owner "" is this page
let laserFrame = 0;
function addLaser(owner, press, x, y) {
  lasers.push({ owner, press, x, y, at: performance.now() });
  if (lasers.length > 800) lasers.splice(0, lasers.length - 800);
  if (!laserFrame) laserFrame = requestAnimationFrame(drawLasers);
}
/** Each owner's press a trail of its own, thinner and fainter as it ages, and a glowing head where each pointer is. */
function drawLasers() {
  laserFrame = 0;
  const now = performance.now();
  while (lasers.length && now - lasers[0].at > LASER_FADE_MS) lasers.shift();
  clear(D.laser);
  const last = new Map(), heads = new Map();
  for (const l of lasers) {
    const age = clamp((now - l.at) / LASER_FADE_MS, 0, 1), key = l.owner + "\u0000" + l.press, q = last.get(key);
    if (q) D.laser.appendChild(s("line", { x1: q.x, y1: q.y, x2: l.x, y2: l.y, stroke: "var(--danger)", "stroke-width": 4 * (1 - age * 0.6), "stroke-linecap": "round", opacity: 1 - age, "vector-effect": "non-scaling-stroke" }));
    last.set(key, l); heads.set(l.owner, l);
  }
  for (const l of heads.values()) {
    if (now - l.at >= LASER_FADE_MS) continue;
    D.laser.appendChild(s("circle", { cx: l.x, cy: l.y, r: 11 / U.zoom, fill: "var(--danger)", opacity: 0.33 }));
    D.laser.appendChild(s("circle", { cx: l.x, cy: l.y, r: 4.5 / U.zoom, fill: "var(--danger)" }));
  }
  if (lasers.length) laserFrame = requestAnimationFrame(drawLasers);
}
/** Seals and uploads image files, then puts a card for each at (x, y) on the board (edit links). */
async function addImages(files, x, y) {
  if (!canEdit()) return toast("보기 전용 링크에서는 이미지를 올릴 수 없습니다", "err");
  let placed = 0;
  for (const file of Array.from(files).slice(0, 8)) {
    try {
      if (file.size > 40 * 1024 * 1024) { toast("40 MB보다 큰 이미지는 올릴 수 없습니다", "err"); continue; }
      const bytes = new Uint8Array(await file.arrayBuffer()), ext = sniffImage(bytes);
      if (!ext) { toast("PNG, JPEG, GIF, WebP 이미지만 올릴 수 있습니다", "err"); continue; }
      const bmp = await createImageBitmap(new Blob([bytes]));
      const ow = bmp.width, oh = bmp.height;
      if (bmp.close) bmp.close();
      const sha = await uploadBlob(bytes, ext);
      const w = Math.min(320, ow), hh = Math.round(w * oh / ow) + 64;
      const item = { id: newId(), kind: "Image", x: r2(x + placed * 24), y: r2(y + placed * 24), w, h: hh, z: topZ(), rotation: 0, locked: false, createdAt: Date.now(),
        image: { assetHash: sha, extension: ext, originalWidth: ow, originalHeight: oh, filter: "Normal" } }; // the host adds the uploader and the colour strip
      const frame = frameAt(item.x, item.y);
      if (frame) item.frameId = frame;
      if (commit("op", [makeOp("UpsertItem", item.id, null, item)])) { placed++; select(item.id); }
    } catch { toast("이미지를 올리지 못했습니다", "err"); }
  }
  if (placed) toast(`이미지 ${placed}장을 보드에 추가했습니다`);
}

/* ---- pointer work on the board ---- */
let drag = null;
function cardAt(clientX, clientY) {
  const el = document.elementFromPoint(clientX, clientY);
  const card = el && el.closest && el.closest(".card");
  return card && D.cards.contains(card) ? card.dataset.id : null;
}
function onPlateDown(e) {
  if (S.phase !== "live" || e.target.closest(".isle, .pop")) return;
  const t = e.target, card = t.closest(".card"), id = card ? card.dataset.id : null, act = t.closest("[data-act]");
  // Ctrl+click with any other tool: back to Select, and this press selects as a plain click of Select would
  if (e.button === 0 && (e.ctrlKey || e.metaKey) && U.tool !== "select" && !U.space) setTool("select");
  // a live card's control takes its own press: no select, no drag, and the focus stays where the control puts it
  if (e.button === 0 && U.tool === "select" && !U.space && t.closest(".card [data-oui]")) return;
  const p = toBoard(e.clientX, e.clientY);
  D.plate.focus({ preventScroll: true });
  if (e.button === 1 || (e.button === 0 && (U.space || U.tool === "hand"))) { e.preventDefault(); return startDrag(e, { type: "pan", px: U.pan.x, py: U.pan.y }); }
  if (e.button !== 0) return;
  if (act && act.dataset.act === "pin") { U.openPin = U.openPin === act.parentElement.dataset.id ? null : act.parentElement.dataset.id; closeComposer(); return dirty("board"); }
  if (U.tool === "pen") { if (!canReview()) return; e.preventDefault(); const path = s("path", { "data-draft": "", stroke: "var(--mark)", "stroke-width": 2.6, "stroke-linecap": "round", "stroke-linejoin": "round" }); D.marks.appendChild(path); return startDrag(e, { type: "pen", pts: [{ x: p.x, y: p.y, p: e.pressure || 0.5 }], path, itemId: id }); }
  if (U.tool === "stamp") { if (!canReview()) return; e.preventDefault(); return startDrag(e, { type: "stamp", a: p, itemId: id }); } // a click: the usual size; a drag: sized by it
  if (U.tool === "eraser") { if (!canReview()) return; e.preventDefault(); startDrag(e, { type: "erase", gone: new Map() }); return eraseAt(drag, p); }
  if (U.tool === "laser") {
    if (!canCursor()) return;
    e.preventDefault();
    const press = ++U.laserPress;
    addLaser("", press, p.x, p.y); sendCursor(p.x, p.y, press);
    return startDrag(e, { type: "laser", press });
  }
  if (U.tool === "comment") { e.preventDefault(); U.openPin = null; openComposer(r2(p.x), r2(p.y), id); return dirty("board"); }
  if (U.tool === "sticky" || U.tool === "markdown") {
    const made = U.tool === "sticky" ? createSticky(p.x, p.y, "") : createMarkdown(p.x, p.y);
    setTool("select");
    if (made) { select(made.id); requestAnimationFrame(() => { const ta = $(".workc .ta"); if (ta) ta.focus({ preventScroll: true }); }); }
    return;
  }
  if (act && act.dataset.act === "knob" && id) { e.preventDefault(); select(id); return startDrag(e, { type: "knob", id, card }); }
  if (act && act.dataset.act === "resize" && id) { e.preventDefault(); const it = view().byId.get(id); return startDrag(e, { type: "resize", id, card, w: it.w, h: it.h, fit: it.kind === "Ui" }); } // a live card's height follows its content
  if (id) {
    select(id);
    U.openPin = null; closeComposer();
    if (t.closest("button, a, input, textarea")) return;
    const it = view().byId.get(id);
    if (canEdit() && it && !it.locked) { e.preventDefault(); return startDrag(e, { type: "move", id, card, x: it.x, y: it.y, moved: false }); }
    return startDrag(e, { type: "pan", px: U.pan.x, py: U.pan.y, soft: true });
  }
  startDrag(e, { type: "pan", px: U.pan.x, py: U.pan.y, soft: true, clear: true });
}
function startDrag(e, d) {
  drag = { ...d, sx: e.clientX, sy: e.clientY, pointer: e.pointerId };
  try { D.plate.setPointerCapture(e.pointerId); } catch { /* a synthetic pointer */ }
  if (d.type === "pan" && !d.soft) D.plate.classList.add("panning");
}
function onPlateMove(e) {
  if (S.phase === "live" && !drag) { const p = toBoard(e.clientX, e.clientY); sendCursor(p.x, p.y); }
  if (!drag || e.pointerId !== drag.pointer) return;
  const dx = e.clientX - drag.sx, dy = e.clientY - drag.sy;
  if (!drag.on && Math.hypot(dx, dy) >= 3) { drag.on = true; placeWork(); } // the work card keeps out of the way until the drag ends
  if (drag.type === "pan") {
    if (drag.soft && Math.hypot(dx, dy) < 4) return;
    drag.soft = false; drag.clear = false; D.plate.classList.add("panning");
    U.pan.x = drag.px + dx; U.pan.y = drag.py + dy; applyView();
  } else if (drag.type === "move") {
    if (!drag.moved && Math.hypot(dx, dy) < 3) return;
    drag.moved = true;
    drag.nx = r2(drag.x + dx / U.zoom); drag.ny = r2(drag.y + dy / U.zoom);
    drag.card.style.left = drag.nx + "px"; drag.card.style.top = drag.ny + "px";
  } else if (drag.type === "resize") {
    drag.nw = Math.round(clamp(drag.w + dx / U.zoom, 80, 4000)); drag.nh = Math.round(clamp(drag.h + dy / U.zoom, 48, 4000));
    drag.card.style.width = drag.nw + "px"; if (!drag.fit) drag.card.style.height = drag.nh + "px";
  } else if (drag.type === "knob") {
    const art = drag.card.querySelector(".art"), r = art.getBoundingClientRect();
    const ratio = clamp((e.clientX - r.left) / Math.max(1, r.width), 0, 1), pct = Math.round(ratio * 100);
    drag.ratio = ratio;
    const after = art.querySelector('[data-role="after"]'), curtain = art.querySelector(".curtain"), label = drag.card.querySelector('[data-role="pct"]');
    if (after) after.style.clipPath = `inset(0 0 0 ${pct}%)`;
    if (curtain) curtain.style.left = pct + "%";
    if (label) label.textContent = pct + "%";
  } else if (drag.type === "pen") {
    const p = toBoard(e.clientX, e.clientY), last = drag.pts[drag.pts.length - 1];
    if (Math.hypot(p.x - last.x, p.y - last.y) * U.zoom < 1.5) return;
    drag.pts.push({ x: p.x, y: p.y, p: e.pressure || 0.5 });
    drag.path.setAttribute("d", strokePath("Pen", drag.pts));
  } else if (drag.type === "erase") {
    eraseAt(drag, toBoard(e.clientX, e.clientY));
  } else if (drag.type === "laser") {
    const p = toBoard(e.clientX, e.clientY);
    addLaser("", drag.press, p.x, p.y); sendCursor(p.x, p.y, drag.press);
  } else if (drag.type === "stamp" && drag.on) {
    const b = drag.box = stampBox(U.stampKind, drag.a, toBoard(e.clientX, e.clientY));
    if (!drag.el) { drag.el = buildStamp({ id: "", stampKind: U.stampKind, ...b, rotation: 0 }); drag.el.dataset.draft = ""; D.stamps.appendChild(drag.el); }
    Object.assign(drag.el.style, { left: b.x + "px", top: b.y + "px", width: b.w + "px", height: b.h + "px" });
  }
}
function onPlateUp(e) {
  if (!drag || e.pointerId !== drag.pointer) return;
  const d = drag;
  drag = null;
  D.plate.classList.remove("panning");
  if (d.on) dirty("work"); // after the move is drawn: the work card goes beside the card where it landed
  try { D.plate.releasePointerCapture(e.pointerId); } catch { /* released already */ }
  if (e.type === "pointercancel") {
    if (d.type === "pen") d.path.remove();
    if (d.type === "stamp" && d.el) d.el.remove();
    if (d.type === "erase") unhide(d);
    return dirty("board");
  }
  if (d.type === "erase") return commitErase(d);
  if (d.type === "stamp") { if (d.el) d.el.remove(); createStamp(d.a.x, d.a.y, U.stampKind, d.itemId, d.box); return; }
  if (d.type === "pan" && d.clear) { U.sel = null; U.openPin = null; closeComposer(); dirty("sel", "work", "board"); }
  else if (d.type === "move" && d.moved) { const ops = moveOps(d.id, d.nx, d.ny); if (ops.length) commit("op", ops); else dirty("board"); }
  else if (d.type === "resize" && d.nw) { const b = newId(); commit("op", d.fit ? [makeOp("SetField", d.id, "w", d.nw, b)] : [makeOp("SetField", d.id, "w", d.nw, b), makeOp("SetField", d.id, "h", d.nh, b)]); }
  else if (d.type === "knob" && d.ratio != null) {
    const it = view().byId.get(d.id), st = it ? cmpState(it) : null;
    if (st) { U.cmp.set(d.id, { ...st, ratio: d.ratio }); if (canEdit()) commit("op", [makeOp("SetField", d.id, "compare.splitRatio", r2(d.ratio))]); dirty("board", "work"); }
  } else if (d.type === "pen") { d.path.remove(); if (d.pts.length > 1) createStroke(d.pts, d.itemId); }
}
function onPlateWheel(e) {
  if (S.phase !== "live" || e.target.closest(".pop")) return;
  e.preventDefault();
  const unit = e.deltaMode === 1 ? 16 : e.deltaMode === 2 ? plateRect().height : 1;
  if (e.ctrlKey || e.metaKey) return zoomAt(e.clientX, e.clientY, U.zoom * Math.exp(-e.deltaY * unit * 0.0022));
  U.pan.x -= (e.shiftKey && !e.deltaX ? e.deltaY : e.deltaX) * unit;
  U.pan.y -= (e.shiftKey && !e.deltaX ? 0 : e.deltaY) * unit;
  applyView();
}
/** A card put at (nx, ny), written the way Bloom's own board writes a move (WpfBoardSurface.CommitMove): one batch
    in which the card also joins or leaves the frame its centre lands in, and the strokes and stamps stuck to it and
    the comments pinned to it go the same distance. */
function moveOps(id, nx, ny) {
  const v = view(), it = v && v.byId.get(id);
  if (!it) return [];
  const b = newId(), dx = nx - it.x, dy = ny - it.y;
  const ops = [makeOp("SetField", id, "x", nx, b), makeOp("SetField", id, "y", ny, b)];
  const into = frameAt(nx + it.w / 2, ny + it.h / 2), from = str(it.frameId) || null;
  if (into !== from) ops.push(makeOp("SetField", id, "frameId", into, b));
  for (const k of v.strokes) if (k.attachedToItemId === id) ops.push(makeOp("SetField", k.id, "points", k.points.map((p) => (p && Number.isFinite(p.x) && Number.isFinite(p.y) ? { ...p, x: r2(p.x + dx), y: r2(p.y + dy) } : p)), b));
  for (const st of v.stamps) if (st.attachedToItemId === id) ops.push(makeOp("SetField", st.id, "x", r2(st.x + dx), b), makeOp("SetField", st.id, "y", r2(st.y + dy), b));
  for (const c of v.comments) if (c.targetItemId === id) ops.push(makeOp("SetField", c.id, "x", r2(c.x + dx), b), makeOp("SetField", c.id, "y", r2(c.y + dy), b));
  return ops;
}
function setTool(tool) {
  const allowed = tool === "select" || tool === "hand" || (["pen", "stamp", "eraser", "comment"].includes(tool) && canReview()) || (tool === "laser" && canCursor())
    || (["sticky", "markdown", "image"].includes(tool) && canEdit());
  if (!allowed) return;
  if (tool === "image") return D.filePick.click();
  U.tool = tool;
  if (tool !== "comment") closeComposer();
  dirty("tools");
}
function deleteSelected() {
  const v = view(), it = v && U.sel ? v.byId.get(U.sel) : null;
  if (!it || !canEdit()) return;
  if (it.locked) return toast("고정된 카드는 지울 수 없습니다", "err");
  // with the links that ran to it, in one batch (WpfBoardSurface.DeleteSelection); the markup stuck to it stops being drawn (Reducer.cardGone)
  const b = newId(), ops = [makeOp("DeleteItem", it.id, null, undefined, b)];
  for (const l of v.links) if (l.fromId === it.id || l.toId === it.id) ops.push(makeOp("DeleteLink", l.id, null, undefined, b));
  commit("op", ops);
  U.sel = null;
  toast("카드를 지웠습니다");
}
