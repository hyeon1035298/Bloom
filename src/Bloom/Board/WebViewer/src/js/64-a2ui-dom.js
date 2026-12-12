// Live cards (kind "Ui") drawn as DOM from the tree 62-a2ui-core.js resolves out of a card's ui.components and ui.data.
// Each card keeps one controller, so its element, the focused field and the text being typed outlive a redraw: a change
// from someone else redraws the card with the text this participant is typing laid over it. An edit link writes the
// whole data model back as one SetField("ui.data") op (the only ui.* field a guest may write); a view link only watches.
// Agent buttons run only on the host's Bloom; copying and opening a link run here, on the click itself.
const UI_IDLE_MS = 400;              // a text field is sent this long after the last key, or when it loses focus
const UI_ASSET = /^([0-9a-f]{64})\.([A-Za-z0-9]{1,8})$/; // ui.images: picture URL → "<sha256>.<ext>" the host saved
const UI_HOST_ONLY = "호스트만 실행할 수 있습니다";
const UI_CULTURE = navigator.language || "en-US"; // the format functions' locale: the guest's own, as the host uses its own
const UI_FIT = dict({ contain: "contain", cover: "cover", fill: "fill", none: "none", scaleDown: "scale-down" });
const UI_FLEX = dict({ start: "flex-start", center: "center", end: "flex-end", stretch: "stretch", spaceBetween: "space-between", spaceAround: "space-around", spaceEvenly: "space-evenly" });
const UI_DT_HINT = dict({ d: "YYYY-MM-DD", t: "HH:mm", dt: "YYYY-MM-DD HH:mm" });
const uiCards = new Map(); // card id → controller (the element, typed text not yet sent, open tabs and modals)
let uiCatalogs = null;
const uiCats = () => uiCatalogs || (uiCatalogs = A2ui.CatalogSet.builtIn());

function cardUi(it, v) {
  let c = uiCards.get(it.id);
  if (!c) {
    c = uiController(it);
    c.el = h("div.card.live", c.cin = h("div.cin"));
    c.redraw = () => uiDraw(c);
    c.cin.addEventListener("compositionstart", () => { c.composing = true; });
    c.cin.addEventListener("compositionend", () => { c.composing = false; if (c.stale) requestAnimationFrame(c.redraw); });
    c.cin.addEventListener("focusout", (e) => { if (!c.drawing && e.target.matches("input, textarea")) uiFlush(c); });
    uiCards.set(it.id, c);
  }
  c.it = it; c.v = v;
  const el = c.el;
  el.dataset.id = it.id; el.dataset.kind = it.kind;
  Object.assign(el.style, { left: it.x + "px", top: it.y + "px", width: it.w + "px", transform: it.rotation ? `rotate(${it.rotation}deg)` : "" });
  const pin = el.querySelector(":scope > .lockpin");
  if (it.locked && !pin) el.appendChild(h("i.lockpin", { title: "고정됨", html: ic("pin", 12, 2) }));
  else if (!it.locked && pin) pin.remove();
  uiDraw(c);
  return el;
}
const uiController = (it) => ({ id: it.id, it, v: null, pending: new Map(), timer: 0, open: new Set(), tabs: new Map(), key: "", surface: null, view: null, composing: false, stale: false, drawing: false });
/** The card drawn read only, for the document view: tabs and modals open, nothing is written. */
function uiStatic(it) {
  const c = uiController(it), box = h("div.a2");
  c.redraw = () => { const b = uiBody(c, false); clear(box).append(b.el); if (b.agent) box.appendChild(h("div.a2lock", "AI 버튼은 " + UI_HOST_ONLY)); };
  c.redraw();
  return box;
}
/** Forgets the cards no longer on the board; with no view (the share ended), every card and its typed text. */
function uiPrune(v) {
  for (const [id, c] of uiCards) if (!v || !v.byId.has(id) || v.byId.get(id).kind !== "Ui") { clearTimeout(c.timer); uiCards.delete(id); }
}

/** The surface with this participant's unsent text written over `data`. */
function uiOverlay(c, data) {
  const ui = c.it.ui || {}, key = JSON.stringify([ui.surfaceId, ui.catalogId, ui.components]);
  if (key !== c.key || !c.surface) {
    c.key = key;
    c.surface = A2ui.Surface.load(str(ui.surfaceId), typeof ui.catalogId === "string" ? ui.catalogId : null, !!ui.sendDataModel, ui.components, null, uiCats());
  }
  let s = c.surface.withData(data !== null && typeof data === "object" && !Array.isArray(data) ? data : {});
  for (const [path, p] of c.pending) {
    if (!p.ok) continue;
    const w = s.write(path, p.value);
    if (w.data) s = s.withData(w.data); else c.pending.delete(path);
  }
  return s;
}
function uiDraw(c) {
  if (c.composing) { c.stale = true; return; }
  c.stale = false;
  const a = document.activeElement, focus = a && c.cin.contains(a) && a.dataset.k ? { k: a.dataset.k, s: uiCaret(a, "selectionStart"), e: uiCaret(a, "selectionEnd") } : null;
  c.drawing = true;
  try {
    const b = uiBody(c, canEdit());
    clear(c.cin).append(
      h("div.chead.lhead", h("b.grow.cut", c.v ? cardTitle(c.it, c.v) : str(c.it.ui && c.it.ui.title)), h("span.chipx.live", "라이브")),
      h("div.a2", b.el, b.agent ? h("div.a2lock", "AI 버튼은 " + UI_HOST_ONLY) : null));
    if (focus) for (const el of c.cin.querySelectorAll("[data-k]")) {
      if (el.dataset.k !== focus.k) continue;
      el.focus({ preventScroll: true });
      if (focus.s != null && el.setSelectionRange) try { el.setSelectionRange(focus.s, focus.e); } catch { /* a field with no caret */ }
      break;
    }
  } finally { c.drawing = false; }
}
function uiCaret(el, which) { try { return el[which]; } catch { return null; } }
function uiBody(c, edit) {
  const ctx = { c, edit, agent: false };
  c.view = uiOverlay(c, c.it.ui && c.it.ui.data);
  let el;
  try {
    const tree = c.view.resolve(uiCats(), UI_CULTURE);
    el = tree.root ? uiNode(tree.root, ctx) : null;
  } catch { el = null; }
  return { el: el || h("div.a2bad", "표시할 수 없는 카드입니다"), agent: ctx.agent };
}

/* ---- what the participant does ---- */
/** Sends `data` as the card's whole data model; the typed text it already holds is no longer pending. */
function uiCommit(c, data) {
  if (!canEdit()) return;
  clearTimeout(c.timer);
  for (const [k, p] of c.pending) if (p.ok) c.pending.delete(k);
  commit("op", [makeOp("SetField", c.id, "ui.data", data)]);
}
/** A check, a chip, a slider: written at once. */
function uiSet(c, path, value) {
  if (!path || !canEdit()) return;
  const w = c.view.write(path, value);
  if (w.error) return toast("값을 바꾸지 못했습니다", "err");
  uiCommit(c, w.data);
}
/** Typed text: kept here and sent once typing stops. `ok` false keeps a value that cannot be sent yet (a half-typed date) on screen only. */
function uiType(c, path, text, value, ok) {
  if (!path || !canEdit()) return;
  c.pending.set(path, { text, value, ok });
  clearTimeout(c.timer);
  c.timer = setTimeout(() => uiFlush(c), UI_IDLE_MS);
}
function uiFlush(c) {
  clearTimeout(c.timer);
  if (c.composing) { c.timer = setTimeout(() => uiFlush(c), UI_IDLE_MS); return; }
  if (!canEdit() || ![...c.pending.values()].some((p) => p.ok)) return;
  const v = view(), now = (v && v.byId.get(c.id)) || c.it; // the newest data model, which may be ahead of the last draw
  uiCommit(c, uiOverlay(c, now.ui && now.ui.data).data);
}
function uiRun(c, a) {
  if (a.kind === "DataChange") uiCommit(c, a.data);
  else if (a.kind === "CopyText") copyText(a.text).then(copied("내용을"));
  else if (a.kind === "OpenUrl") uiOpen(a.url);
}
function uiOpen(url) {
  const link = A2ui.Urls.link(url);
  if (link) window.open(link, "_blank", "noopener,noreferrer");
}

/* ---- the tree as DOM ---- */
function uiNode(n, ctx) {
  const el = n.error ? h("div.a2bad", "표시할 수 없는 부분입니다") : uiPart(n, ctx);
  const w = own(n.props, "weight");
  if (typeof w === "number" && w > 0) { el.style.flex = `${w} 1 0`; el.style.minWidth = "0"; }
  const label = own(n.accessibility, "label");
  if (typeof label === "string" && label) el.setAttribute("aria-label", label);
  return el;
}
/** The attributes every control carries: the key that finds it again after a redraw, and the mark that keeps the board's drag and keys off it. */
const uiCtl = (k, more) => ({ "data-a2i": "", data: { k }, ...more });
function uiField(n, label, control) {
  const errors = n.validation && n.validation.errors.length ? n.validation.errors.join(" ") : "";
  return h("div.a2f", label ? h("span.a2lab", label) : null, control, errors ? h("span.a2err", errors) : null);
}
function uiPart(n, ctx) {
  const p = n.props, c = ctx.c, path = own(n.bindings, "value"), locked = !ctx.edit || !path;
  const label = str(own(p, "label"));
  switch (n.type) {
    case "Text": return h("div.a2t" + (p.variant === "caption" ? ".cap" : ""), str(p.text));
    case "Image": {
      const m = UI_ASSET.exec(str(own(c.it.ui && c.it.ui.images, str(p.url)))), box = h("div.a2img", { "data-art": "", data: { v: str(p.variant) || "mediumFeature" } });
      if (m) { const img = assetImg(m[1], m[2], str(p.description)); img.style.objectFit = UI_FIT[p.fit] || "fill"; box.appendChild(img); }
      return box;
    }
    case "Icon": return uiIcon(typeof p.name === "string" ? own(A2UI_DATA.icons, p.name) : own(p.name, "svgPath"));
    case "Video": case "AudioPlayer": {
      const link = A2ui.Urls.link(str(p.url));
      return h("div.a2media", uiIcon(own(A2UI_DATA.icons, n.type === "Video" ? "play" : "volumeUp")),
        h("span.grow.cut", str(p.description) || (link ? new URL(link).host : "")),
        link ? h("button.btn.ghost.sm", uiCtl(n.id, { type: "button", title: link, onclick: () => uiOpen(link) }), "열기") : null);
    }
    case "Row": case "Column": case "List": {
      const row = n.type === "Row" || (n.type === "List" && p.direction === "horizontal");
      const el = h("div.a2box." + (row ? "row" : "col"), n.children.map((k) => uiNode(k, ctx)));
      if (UI_FLEX[p.justify]) el.style.justifyContent = UI_FLEX[p.justify];
      if (UI_FLEX[p.align]) el.style.alignItems = UI_FLEX[p.align];
      return el;
    }
    case "Card": return h("div.a2card", n.slots.child ? uiNode(n.slots.child, ctx) : null);
    case "Divider": return h("div.a2hr" + (p.axis === "vertical" ? ".v" : ""));
    case "Tabs": {
      const tabs = Array.isArray(p.tabs) ? p.tabs : [], at = Math.min(c.tabs.get(n.id) || 0, Math.max(0, tabs.length - 1)), body = n.slots["tabs/" + at + "/child"];
      return h("div.a2box.col",
        h("div.a2tabs", { role: "tablist" }, tabs.map((t, i) => h("button", uiCtl(n.id + "/" + i, { type: "button", role: "tab", "aria-selected": String(i === at), onclick: () => { c.tabs.set(n.id, i); c.redraw(); } }), str(own(t, "title"))))),
        body ? uiNode(body, ctx) : null);
    }
    case "Modal": { // drawn in place: the trigger opens and closes the content below it
      const open = c.open.has(n.id);
      return h("div.a2box.col",
        h("div.a2trig", uiCtl(n.id, { onclick: () => { if (open) c.open.delete(n.id); else c.open.add(n.id); c.redraw(); } }), n.slots.trigger ? uiNode(n.slots.trigger, ctx) : null),
        open && n.slots.content ? h("div.a2card", uiNode(n.slots.content, ctx)) : null);
    }
    case "Button": {
      const a = n.action || { kind: "None" }, agent = a.kind === "SendToAgent";
      if (agent) ctx.agent = true;
      const off = agent || a.kind === "None" || (a.kind === "DataChange" && !ctx.edit) || !n.validation.isValid;
      return h("button.btn.a2b" + (p.variant === "primary" ? ".pri" : p.variant === "borderless" ? ".q" : ".ghost"),
        uiCtl(n.id, { type: "button", disabled: off, title: agent ? UI_HOST_ONLY : null, onclick: () => uiRun(c, a) }), n.slots.child ? uiNode(n.slots.child, ctx) : null);
    }
    case "TextField": {
      const pend = path && c.pending.get(path), text = pend ? pend.text : str(p.value), long = p.variant === "longText";
      const input = h(long ? "textarea.a2in" : "input.a2in", uiCtl(n.id, { type: long ? null : p.variant === "obscured" ? "password" : "text", inputmode: p.variant === "number" ? "decimal" : null,
        rows: long ? Math.max(2, text.split("\n").length) : null, placeholder: str(p.placeholder) || null, disabled: locked, "aria-label": label || null, spellcheck: "false" }));
      input.value = text;
      input.addEventListener("input", () => { if (long) uiGrow(input); uiType(c, path, input.value, input.value, true); });
      return uiField(n, label, input);
    }
    case "CheckBox": {
      const on = p.value === true;
      return uiField(n, "", h("button.a2chk", uiCtl(n.id, { type: "button", role: "checkbox", "aria-checked": String(on), disabled: locked, onclick: () => uiSet(c, path, !on) }),
        h("i.check" + (on ? ".done" : ""), { html: on ? ic("check", 11, 2.6) : "" }), h("span", label)));
    }
    case "ChoicePicker": {
      const sel = Array.isArray(p.value) ? p.value : [], multi = p.variant === "multipleSelection", opts = Array.isArray(p.options) ? p.options : [];
      return uiField(n, label, h("div.a2chips", { role: "group" }, opts.map((o, i) => {
        const val = A2ui.toText(own(o, "value") ?? ""), on = sel.includes(val);
        return h("button.a2chip", uiCtl(n.id + "/" + i, { type: "button", "aria-pressed": String(on), disabled: locked, onclick: () => uiSet(c, path, multi ? (on ? sel.filter((x) => x !== val) : [...sel, val]) : [val]) }),
          on ? h("span", { html: ic("check", 11, 2.6) }) : null, str(own(o, "label")) || val);
      })));
    }
    case "Slider": {
      const min = num(p.min), max = num(p.max, 100) > min ? num(p.max, 100) : min + 1, steps = num(p.steps), val = clamp(num(p.value, min), min, max);
      const shown = h("span.a2num", uiNum(val));
      const range = h("input.a2range", uiCtl(n.id, { type: "range", min, max, step: steps > 0 ? (max - min) / steps : "any", disabled: locked, "aria-label": label || null }));
      range.value = String(val);
      range.addEventListener("input", () => { shown.textContent = uiNum(+range.value); });
      range.addEventListener("change", () => uiSet(c, path, +range.value));
      return uiField(n, "", [h("div.a2box.row", h("span.a2lab.grow", label), shown), range]);
    }
    case "DateTimeInput": {
      const mode = p.enableDate === p.enableTime ? "dt" : p.enableDate ? "d" : "t", pend = path && c.pending.get(path);
      const input = h("input.a2in", uiCtl(n.id, { type: "text", placeholder: UI_DT_HINT[mode], disabled: locked, "aria-label": label || null, spellcheck: "false" }));
      input.value = pend ? pend.text : str(p.value).replace("T", " ");
      const check = () => { const iso = uiDate(input.value, mode, p.min, p.max); input.classList.toggle("bad", iso === null); return iso; };
      check();
      input.addEventListener("input", () => { const iso = check(); uiType(c, path, input.value, iso, iso !== null); });
      return uiField(n, label, input);
    }
    case "Progress": {
      const pct = num(p.value);
      return h("div.a2f", label ? h("div.a2box.row", h("span.a2lab.grow", label), h("span.a2num", Math.round(pct) + "%")) : null,
        h("div.a2bar", { role: "progressbar", "aria-valuenow": Math.round(pct), "aria-valuemin": 0, "aria-valuemax": 100 }, h("i", { style: { width: pct + "%" } })));
    }
    case "ColorSwatch": {
      const hex = str(p.hex), name = str(p.name);
      return h("button.a2sw", uiCtl(n.id, { type: "button", title: hex + " 복사", onclick: () => copyText(hex).then(copied(hex)) }),
        h("i", { "data-art": "", style: { background: hex } }), h("span.grow", h("b.cut", name || hex), name ? h("small", hex) : null));
    }
    default: return h("div.a2bad", "표시할 수 없는 부분입니다");
  }
}
/** An icon from icons.json (Material Icons, filled) or the surface's own svgPath, in the text colour. */
const uiIcon = (d) => h("span.a2ic", typeof d === "string" ? s("svg", { viewBox: "0 0 24 24", width: 18, height: 18, "aria-hidden": "true" }, s("path", { d, fill: "currentColor" })) : null);
const uiNum = (v) => String(Math.round(v * 100) / 100);
function uiGrow(ta) { ta.style.height = "auto"; ta.style.height = ta.scrollHeight + 2 + "px"; }
/** Typed date or time text as ISO 8601 ("" when empty), or null when it is not one, or outside min and max (compared as ISO text). */
function uiDate(text, mode, min, max) {
  const t = text.trim().replace(" ", "T");
  if (!t) return "";
  const m = { d: /^(\d{4})-(\d{2})-(\d{2})$/, t: /^()()()(\d{2}):(\d{2})(?::(\d{2}))?$/, dt: /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?$/ }[mode].exec(t);
  if (!m) return null;
  if (mode !== "t") { const day = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3])); if (day.getUTCFullYear() !== +m[1] || day.getUTCMonth() !== +m[2] - 1 || day.getUTCDate() !== +m[3]) return null; }
  if (mode !== "d" && (+m[4] > 23 || +m[5] > 59 || +(m[6] || 0) > 59)) return null;
  if ((typeof min === "string" && min && t < min) || (typeof max === "string" && max && t > max)) return null;
  return t;
}
