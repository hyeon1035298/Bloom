// Live cards (kind "Ui") drawn as DOM from the tree 62-openui-core.js evaluates out of a card's ui.program and
// ui.state. Each card keeps one controller, so its element, the focused field and the text being typed outlive a
// redraw: a change from someone else redraws the card with the text this participant is typing laid over it. An edit
// link writes the whole persistable state back as one SetField("ui.state") op (the only ui.* field a guest may write);
// a view link only watches. Buttons that call the AI run only on the host's Bloom; the ones that only set or reset a
// value, copy text or open a link run here, on the click itself.
const UI_IDLE_MS = 400;              // a text field is sent this long after the last key, or when it loses focus
const UI_ASSET = /^([0-9a-f]{64})\.([A-Za-z0-9]{1,8})$/; // ui.images: picture URL → "<sha256>.<ext>" the host saved
const UI_HOST_ONLY = "호스트만 실행할 수 있습니다";
const UI_BAD_PART = "표시할 수 없는 부분입니다";
const UI_BAD_KEY = new Set(["__proto__", "constructor", "prototype"]);
const UI_GAP = dict({ none: 0, xs: 4, s: 6, m: 8, l: 12, xl: 16, "2xl": 24 });
const UI_FLEX = dict({ start: "flex-start", center: "center", end: "flex-end", stretch: "stretch", baseline: "baseline", between: "space-between", around: "space-around", evenly: "space-evenly" });
const UI_BUTTON = dict({ primary: "pri", secondary: "ghost", tertiary: "q" });
// What a rule says when a field fails it: the core's English messages, as the host's Bloom words them.
const UI_RULE_TEXT = [
  [/^This field is required$/, () => "필수 항목입니다"],
  [/^Enter a valid email address$/, () => "올바른 이메일 주소가 아닙니다"],
  [/^Enter a valid URL$/, () => "올바른 웹 주소가 아닙니다"],
  [/^Enter a number$/, () => "숫자만 입력할 수 있습니다"],
  [/^Must be (.+) or more$/, (m) => `${m[1]} 이상이어야 합니다`],
  [/^Must be (.+) or less$/, (m) => `${m[1]} 이하여야 합니다`],
  [/^Enter at least (.+) characters$/, (m) => `${m[1]}자 이상 입력해야 합니다`],
  [/^Enter up to (.+) characters$/, (m) => `${m[1]}자까지 입력할 수 있습니다`],
  [/^This does not match the expected format$/, () => "형식이 맞지 않습니다"],
];
const uiCards = new Map(); // card id → controller (the element, typed text not yet sent, open tabs and sections)
let uiLibrary = null;
const uiLib = () => uiLibrary || (uiLibrary = OpenUi.loadLibrary(LiveCardLibrary.spec, LiveCardLibrary.functions));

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
const uiController = (it) => ({ id: it.id, it, v: null, pending: new Map(), timer: 0, open: new Set(), tabs: new Map(), errs: new Map(), openAll: false, session: null, composing: false, stale: false, drawing: false });
/** The card drawn read only, for the document view: sections open, nothing is written. */
function uiStatic(it) {
  const c = uiController(it), box = h("div.oui");
  c.openAll = true;
  c.redraw = () => { const b = uiBody(c, false); clear(box).append(b.el, b.agent ? h("div.ouilock", "AI 버튼은 " + UI_HOST_ONLY) : null); };
  c.redraw();
  return box;
}
/** Forgets the cards no longer on the board; with no view (the share ended), every card and its typed text. */
function uiPrune(v) {
  for (const [id, c] of uiCards) if (!v || !v.byId.has(id) || v.byId.get(id).kind !== "Ui") { clearTimeout(c.timer); uiCards.delete(id); }
}

/** The card's session over its newest program and state, with this participant's unsent text written over it. */
function uiOpen(c, it) {
  const ui = it.ui || {}, state = ui.state !== null && typeof ui.state === "object" && !Array.isArray(ui.state) ? ui.state : null;
  if (!str(ui.program).trim() || (typeof ui.library === "string" && ui.library && ui.library !== LiveCardLibrary.id)) return null;
  const s = OpenUi.open(uiLib(), ui.program, state);
  for (const [key, p] of c.pending) if (p.ok && !uiWrite(s, p.target, p.value).ok) c.pending.delete(key);
  return s;
}
const uiNewest = (c) => { const v = view(); return (v && v.byId.get(c.id)) || c.it; };
/** A write to the field a control stands for: its $variable when it has one, else the form's field of that name. */
function uiWrite(s, target, value) {
  return target.binding ? s.setBinding(target.binding, value) : s.setField(target.form, target.name, value, target.type);
}
/** Where a field control's value lives (null for one with no name, or a name that must never be a key). */
function uiTarget(n) {
  const name = str(n.props.name), bound = n.props.value;
  if (OpenUi.isBinding(bound)) return { binding: bound, key: (n.formName || "") + ":" + name };
  if (!name || UI_BAD_KEY.has(name) || (n.formName && UI_BAD_KEY.has(n.formName))) return null;
  return { form: n.formName || undefined, name, type: n.type.toLowerCase(), key: (n.formName || "") + ":" + name };
}
/** A field's value: its $variable, else what was stored under its name, else the value or default written in the program. */
function uiValue(s, n) {
  const p = n.props, bound = p.value;
  if (OpenUi.isBinding(bound)) return bound.value;
  const name = str(p.name), stored = name && !UI_BAD_KEY.has(name) ? s.getField(n.formName || undefined, name) : undefined;
  if (stored !== undefined) return stored;
  return bound !== undefined && bound !== null ? bound : p.defaultValue;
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
      h("div.oui", b.el, b.agent ? h("div.ouilock", "AI 버튼은 " + UI_HOST_ONLY) : null));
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
  const ctx = { c, edit, agent: false, s: null };
  let el = null;
  try {
    ctx.s = c.session = uiOpen(c, c.it);
    el = ctx.s && ctx.s.root ? uiNode(ctx.s.root, ctx, "r") : null;
  } catch { el = null; }
  return { el: el || h("div.ouibad", "표시할 수 없는 카드입니다"), agent: ctx.agent };
}

/* ---- what the participant does ---- */
/** Sends `state` as the card's whole ui.state; the typed text it already holds is no longer pending. */
function uiCommit(c, state) {
  if (!canEdit()) return;
  clearTimeout(c.timer);
  for (const [k, p] of c.pending) if (p.ok) c.pending.delete(k);
  const was = uiNewest(c).ui;
  if (JSON.stringify(was && was.state ? was.state : {}) === JSON.stringify(state)) return;
  commit("op", [makeOp("SetField", c.id, "ui.state", state)]);
}
/** A check, a choice, a slider: written at once. */
function uiSet(c, target, value) {
  if (!target || !canEdit()) return;
  const s = uiOpen(c, uiNewest(c)), r = s && uiWrite(s, target, value);
  if (!r || !r.ok) return toast("값을 바꾸지 못했습니다", "err");
  c.errs.delete(target.key);
  uiCommit(c, r.state);
}
/** Typed text: kept here and sent once typing stops. `ok` false keeps a value that cannot be sent yet (a half-typed date) on screen only. */
function uiType(c, target, text, value, ok) {
  if (!target || !canEdit()) return;
  c.pending.set(target.key, { target, text, value, ok });
  c.errs.delete(target.key);
  clearTimeout(c.timer);
  c.timer = setTimeout(() => uiFlush(c), UI_IDLE_MS);
}
function uiFlush(c) {
  clearTimeout(c.timer);
  if (c.composing) { c.timer = setTimeout(() => uiFlush(c), UI_IDLE_MS); return; }
  if (!canEdit() || ![...c.pending.values()].some((p) => p.ok)) return;
  const s = uiOpen(c, uiNewest(c)); // the newest state, which may be ahead of the last draw, with the typed text over it
  if (s) uiCommit(c, s.persistableState());
}
/** A press on a button that runs here: the form's rules first, then the actions' writes, and the links and copies they ask for. */
function uiPress(c, n) {
  const s = uiOpen(c, uiNewest(c));
  if (!s) return;
  const r = s.trigger(n), form = n.formName || "";
  for (const k of [...c.errs.keys()]) if (k.startsWith(form + ":")) c.errs.delete(k);
  if (!r.valid) {
    for (const [name, msg] of Object.entries(r.fieldErrors || {})) c.errs.set(form + ":" + name, str(msg));
    return c.redraw();
  }
  for (const ev of r.events) {
    if (ev.type === "open_url") uiOpenUrl(str(own(ev.params, "url")));
    else if (ev.type === "CopyToClipboard") copyText(str(own(ev.params, "text"))).then(copied("내용을"));
  }
  if (r.stateChanged) uiCommit(c, r.state);
  else c.redraw();
}
/** A link opens in a new tab, and only when it is an http or https address. */
function uiOpenUrl(url) {
  let u = null;
  try { u = new URL(url); } catch { /* not an address */ }
  if (u && (u.protocol === "http:" || u.protocol === "https:")) window.open(u.href, "_blank", "noopener,noreferrer");
}
/** What a button does: whether it calls the AI, writes a value, or only copies and opens (a plan with anything else runs nothing). */
function uiPlan(n) {
  const a = n.props.action;
  if (a === null || a === undefined) return { agent: true, write: false, usable: false }; // no action: the label goes to the AI
  const out = { agent: false, write: false, usable: false };
  if (!OpenUi.isActionPlan(a) || !a.steps.length) return out;
  out.usable = true;
  for (const st of a.steps) {
    if (st.type === "continue_conversation") out.agent = true;
    else if (st.type === "set" || st.type === "reset") out.write = true;
    else if (st.type !== "open_url" && !(st.type === "custom_action" && st.name === "CopyToClipboard")) out.usable = false;
  }
  return out;
}

/* ---- the tree as DOM ---- */
/** The element for node `n`, whose `path` (its place in the tree) keys the controls so a redraw finds them again. */
function uiNode(n, ctx, path, label) {
  if (!OpenUi.isNode(n)) return null;
  try { return uiPart(n, ctx, path, label) || h("div.ouibad", UI_BAD_PART); } catch { return h("div.ouibad", UI_BAD_PART); }
}
const uiKids = (list, ctx, path) => (Array.isArray(list) ? list : []).map((k, i) => uiNode(k, ctx, path + "/" + i));
/** The attributes every control carries: the key that finds it again after a redraw, and the mark that keeps the board's drag and keys off it. */
const uiCtl = (k, more) => ({ "data-oui": "", data: { k }, ...more });
function uiField(label, control, hint, error) {
  return h("div.ouif", label ? h("span.ouilab", label) : null, control, hint ? h("span.ouihint", hint) : null, error ? h("span.ouierr", error) : null);
}
function uiRuleText(msg) {
  for (const [re, say] of UI_RULE_TEXT) { const m = re.exec(msg); if (m) return say(m); }
  return "값이 맞지 않습니다";
}
function uiPart(n, ctx, path, label) {
  const p = n.props, c = ctx.c;
  if (UI_DATA_PARTS.has(n.type)) {
    // a component in a table cell is keyed by its statement when it has one, else by its place in the drawing
    let cell = 0;
    return uiDataPart(n, { key: c.it.id, drawNode: (k) => uiNode(k, ctx, path + "/" + (k.statementId || "cell" + cell++)) });
  }
  switch (n.type) {
    case "Stack": {
      const row = p.direction === "row", el = h("div.ouibox." + (row ? "row" : "col") + (p.wrap === true ? ".wrap" : ""), uiKids(p.children, ctx, path));
      el.style.gap = (own(UI_GAP, str(p.gap, "m")) ?? UI_GAP.m) + "px";
      if (UI_FLEX[p.justify]) el.style.justifyContent = UI_FLEX[p.justify];
      if (UI_FLEX[p.align]) el.style.alignItems = UI_FLEX[p.align];
      return el;
    }
    case "Card": return h("div.ouicard" + (p.variant === "sunk" ? ".sunk" : p.variant === "clear" ? ".clear" : ""), uiKids(p.children, ctx, path));
    case "Separator": return h("div.ouihr" + (p.orientation === "vertical" ? ".v" : ""), { role: "separator" });
    case "TextContent": {
      const box = h("div.ouitxt", { data: { s: str(p.size) || "default" } }, renderMarkdown(str(p.text)).el);
      for (const a of box.querySelectorAll("a")) a.dataset.oui = ""; // a link takes its own press, as a control does
      return box;
    }
    case "Image": {
      const m = UI_ASSET.exec(str(own(c.it.ui && c.it.ui.images, str(p.src)))), box = h("div.ouiimg", { "data-art": "" });
      if (m) box.appendChild(assetImg(m[1], m[2], str(p.alt)));
      else box.setAttribute("aria-label", str(p.alt));
      return box;
    }
    case "Progress": {
      const max = num(p.max, 100) > 0 ? num(p.max, 100) : 100, pct = clamp(num(p.value) / max * 100, 0, 100), lab = str(p.label);
      return h("div.ouif", lab ? h("div.ouibox.row", h("span.ouilab.grow", lab), h("span.ouinum", Math.round(pct) + "%")) : null,
        h("div.ouibar", { role: "progressbar", "aria-label": lab || null, "aria-valuenow": Math.round(pct), "aria-valuemin": 0, "aria-valuemax": 100 }, h("i", { style: { width: pct + "%" } })));
    }
    case "ColorSwatch": {
      const hex = str(p.hex), name = str(p.name), css = cssHex(hex);
      return h("button.ouisw", uiCtl(path, { type: "button", title: hex + " 복사", onclick: () => copyText(hex).then(copied(hex)) }),
        h("i", { "data-art": "", style: { background: css } }), h("span.grow", h("b.cut", name || hex), name ? h("small", hex) : null));
    }
    case "Tabs": {
      const items = (Array.isArray(p.items) ? p.items : []).filter((t) => OpenUi.isNode(t));
      if (!items.length) return null;
      const want = c.tabs.get(path), at = Math.max(0, items.findIndex((t) => str(t.props.value) === want));
      return h("div.ouibox.col",
        h("div.ouitabs", { role: "tablist" }, items.map((t, i) => h("button", uiCtl(path + "/" + i, { type: "button", role: "tab", "aria-selected": String(i === at), onclick: () => { c.tabs.set(path, str(t.props.value)); c.redraw(); } }), str(t.props.trigger)))),
        h("div.ouibox.col", { role: "tabpanel" }, uiKids(items[at].props.content, ctx, path + "/" + at)));
    }
    case "Accordion": {
      const items = (Array.isArray(p.items) ? p.items : []).filter((t) => OpenUi.isNode(t));
      return h("div.ouiacc", items.map((t, i) => {
        const key = path + "/" + i, open = c.openAll || c.open.has(key);
        return h("div.ouibox.col", { style: { gap: "0" } },
          h("button.ouiaccb", uiCtl(key, { type: "button", "aria-expanded": String(open), onclick: () => { if (open) c.open.delete(key); else c.open.add(key); c.redraw(); } }),
            s("svg", { viewBox: "0 0 24 24", width: 14, height: 14, "aria-hidden": "true", class: "ic" }, s("path", { d: "m9 6 6 6-6 6" })), h("span.grow", str(t.props.trigger))),
          open ? h("div.ouiaccc.ouibox.col", uiKids(t.props.content, ctx, key)) : null);
      }));
    }
    case "Form": return h("div.ouibox.col", uiKids(p.fields, ctx, path + "/f"), uiNode(p.buttons, ctx, path + "/b"));
    case "FormControl": {
      const input = p.input, target = OpenUi.isNode(input) ? uiTarget(input) : null, lab = str(p.label);
      const err = target && c.errs.has(target.key) ? uiRuleText(c.errs.get(target.key)) : "";
      return uiField(lab, uiNode(input, ctx, path + "/i", lab), str(p.hint), err);
    }
    case "Input": case "TextArea": {
      const target = uiTarget(n), locked = !ctx.edit || !target, long = n.type === "TextArea", type = str(p.type);
      const v = uiValue(ctx.s, n), text = typeof v === "string" || typeof v === "number" ? String(v) : "";
      const input = h(long ? "textarea.ouiin" : "input.ouiin", uiCtl(path, { type: long ? null : type === "password" ? "password" : "text",
        inputmode: type === "number" ? "decimal" : type === "email" ? "email" : type === "url" ? "url" : null, rows: long ? Math.max(2, num(p.rows, 3)) : null,
        placeholder: str(p.placeholder) || null, disabled: locked, "aria-label": label || str(p.placeholder) || null, spellcheck: "false" }));
      input.value = text;
      input.addEventListener("input", () => uiType(c, target, input.value, input.value, true));
      return input;
    }
    case "CheckBoxGroup": {
      const target = uiTarget(n), locked = !ctx.edit || !target, v = uiValue(ctx.s, n), map = v !== null && typeof v === "object" && !Array.isArray(v) ? v : {};
      const items = (Array.isArray(p.items) ? p.items : []).filter((t) => OpenUi.isNode(t));
      return h("div.ouif", { role: "group", "aria-label": label || null }, items.map((t, i) => {
        const name = str(t.props.name), known = Object.hasOwn(map, name), on = known ? map[name] === true : t.props.defaultChecked === true;
        const off = locked || !name || UI_BAD_KEY.has(name);
        return h("button.ouichk", uiCtl(path + "/" + i, { type: "button", role: "checkbox", "aria-checked": String(on), disabled: off, title: str(t.props.description) || null,
          onclick: () => { const next = Object.create(null); for (const k of Object.keys(map)) if (!UI_BAD_KEY.has(k)) next[k] = map[k]; next[name] = !on; uiSet(c, target, next); } }),
          h("i.check" + (on ? ".done" : ""), { html: on ? ic("check", 11, 2.6) : "" }), h("span", str(t.props.label)));
      }));
    }
    case "RadioGroup": {
      const target = uiTarget(n), locked = !ctx.edit || !target, v = uiValue(ctx.s, n);
      const items = (Array.isArray(p.items) ? p.items : []).filter((t) => OpenUi.isNode(t));
      return h("div.ouichips", { role: "radiogroup", "aria-label": label || null }, items.map((t, i) => {
        const val = str(t.props.value), on = v === val;
        return h("button.ouichip", uiCtl(path + "/" + i, { type: "button", role: "radio", "aria-checked": String(on), disabled: locked, title: str(t.props.description) || null, onclick: () => uiSet(c, target, val) }),
          on ? h("span", { html: ic("check", 11, 2.6) }) : null, str(t.props.label) || val);
      }));
    }
    case "Slider": {
      const target = uiTarget(n), locked = !ctx.edit || !target, min = num(p.min), max = num(p.max, 100) > min ? num(p.max, 100) : min + 1, stepped = num(p.step) > 0;
      const v = uiValue(ctx.s, n), val = clamp(Array.isArray(v) && typeof v[0] === "number" ? v[0] : num(v, min), min, max), lab = str(p.label);
      const shown = h("span.ouinum", uiNum(val));
      const range = h("input.ouirange", uiCtl(path, { type: "range", min, max, step: stepped ? num(p.step) : p.variant === "discrete" ? 1 : "any", disabled: locked, "aria-label": lab || label || null }));
      range.value = String(val);
      range.addEventListener("input", () => { shown.textContent = uiNum(+range.value); });
      range.addEventListener("change", () => uiSet(c, target, [+range.value]));
      return h("div.ouif", h("div.ouibox.row", h("span.ouilab.grow", lab), shown), range);
    }
    case "DatePicker": {
      const target = uiTarget(n), locked = !ctx.edit || !target, pend = target && c.pending.get(target.key), v = uiValue(ctx.s, n);
      const input = h("input.ouiin", uiCtl(path, { type: "text", placeholder: "YYYY-MM-DD", disabled: locked, "aria-label": label || null, spellcheck: "false" }));
      input.value = pend ? pend.text : typeof v === "string" ? v : "";
      const check = () => { const iso = uiDate(input.value); input.classList.toggle("bad", iso === null); return iso; };
      check();
      input.addEventListener("input", () => { const iso = check(); uiType(c, target, input.value, iso, iso !== null); });
      return input;
    }
    case "Buttons": {
      const row = p.direction !== "column", el = h("div.ouibox." + (row ? "row" : "col") + (row ? ".wrap" : ""), uiKids(p.buttons, ctx, path));
      el.style.gap = UI_GAP.s + "px";
      return el;
    }
    case "Button": {
      const plan = uiPlan(n), lab = str(p.label), danger = p.type === "destructive";
      if (plan.agent) ctx.agent = true;
      const off = plan.agent || !plan.usable || (plan.write && !ctx.edit);
      return h("button.btn.ouib." + (own(UI_BUTTON, str(p.variant)) || "ghost") + (danger ? ".dng" : ""),
        uiCtl(path, { type: "button", disabled: off, title: plan.agent ? UI_HOST_ONLY : null, onclick: () => uiPress(c, n) }), lab);
    }
    default: return null;
  }
}
const uiNum = (v) => String(Math.round(v * 100) / 100);
/** Typed date text as "YYYY-MM-DD" ("" when empty), or null when it is not a real date. */
function uiDate(text) {
  const t = text.trim();
  if (!t) return "";
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(t);
  if (!m) return null;
  const day = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]));
  return day.getUTCFullYear() === +m[1] && day.getUTCMonth() === +m[2] - 1 && day.getUTCDate() === +m[3] ? t : null;
}
