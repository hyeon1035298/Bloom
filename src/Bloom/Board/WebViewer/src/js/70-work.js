// The work card: a 304px panel floating over the board beside the selected card, the way Bloom's board places it
// (BoardWorkCardFloat). It inspects the card (and edits it on an edit link); with nothing selected there is none.
const GAP = 12;             // the floating panels' distance from the board's edges and from the selection
const BOTTOM_RESERVE = 76;  // the tool pill's band along the board's bottom (16 below it, 48 tall) and a gap above it
const SETTLE_MS = 220;      // how long the zoom must stay put before the work card comes back
const GLIDE_MS = 300;       // an animated move of the view (applyView(true) runs .28s)
let workSig = "", settleTimer = 0, zoomSeen = 1;

/** The work card's contents for the selected card, drawn again only when the card or what it shows changed. */
function renderWork() {
  const v = view();
  const it = v && U.sel ? v.byId.get(U.sel) : null;
  if (!it) {
    if (workSig) { workSig = ""; clear(D.work); }
    return placeWork();
  }
  const lease = S.leases.get(it.id);
  const sig = it.id + "|" + JSON.stringify(it) + "|" + canEdit() + "|" + (U.filter.get(it.id) || "") + "|" + JSON.stringify(U.cmp.get(it.id) || 0) + "|" + (lease ? lease.nick + lease.until : "");
  const active = document.activeElement;
  const typing = active && D.work.contains(active) && /^(TEXTAREA|INPUT)$/.test(active.tagName) && workSig.startsWith(it.id + "|"); // keep the field
  if (sig !== workSig && !typing) {
    workSig = sig;
    clear(D.work);
    append(D.work, inspect(it, v));
  }
  placeWork();
}
/** The view moved: a zoom change or a glide hides the work card until the view is still again. */
function viewMoved(animate) {
  if (!animate && U.zoom === zoomSeen) return;
  zoomSeen = U.zoom;
  clearTimeout(settleTimer);
  settleTimer = setTimeout(() => { settleTimer = 0; placeWork(); }, animate ? GLIDE_MS : SETTLE_MS);
}
/** Shown or not, and where: worked out again whenever the selection, the board, the view or the room changes. */
function placeWork() {
  const el = D.workc, v = view();
  const it = v && U.view === "board" && !D.plate.hidden && U.sel ? v.byId.get(U.sel) : null;
  el.hidden = !it;
  if (!it) return;
  const r = plateRect(), a = toScreen(it.x, it.y);
  const sel = { left: a.x, top: a.y, right: a.x + Math.max(1, it.w) * U.zoom, bottom: a.y + Math.max(1, it.h) * U.zoom };
  const away = sel.right <= 0 || sel.bottom <= 0 || sel.left >= r.width || sel.top >= r.height;
  if (settleTimer || (drag && drag.on) || r.width < 1 || away) { el.style.visibility = "hidden"; return; }
  el.style.maxHeight = Math.max(120, r.height - GAP - BOTTOM_RESERVE) + "px";
  const chatRoom = D.chatw.hidden ? 0 : D.chatw.offsetWidth + GAP;
  const [x, y] = workWhere(sel, r.width, r.height, el.offsetWidth, el.offsetHeight, chatRoom);
  el.style.left = Math.round(r.left + x) + "px";
  el.style.top = Math.round(r.top + y) + "px";
  el.style.visibility = "";
}
/** The card's place, in the board view's pixels, for a selection `sel` on a `sw` x `sh` board with the chat taking
    `chatRoom` at its right: beside the selection (right, else left) with its top at the selection's; when neither side
    has room, below it, else above it; else as near as the room allows. Always between the board's top and the tool pill. */
function workWhere(sel, sw, sh, w, hh, chatRoom) {
  const right = sw - GAP - chatRoom, bottom = sh - BOTTOM_RESERVE;
  const top = clamp(sel.top, GAP, Math.max(GAP, bottom - hh));
  if (sel.right + GAP + w <= right) return [sel.right + GAP, top];
  if (sel.left - GAP - w >= GAP) return [sel.left - GAP - w, top];
  const x = clamp(sel.left, GAP, Math.max(GAP, right - w));
  if (sel.bottom + GAP + hh <= bottom) return [x, sel.bottom + GAP];
  if (sel.top - GAP - hh >= GAP) return [x, sel.top - GAP - hh];
  return [x, top];
}
const kv = (k, val) => h("div.kv", h("span", k), h("span", val));
const section = (label, extra) => h("div.it", label, extra ? [h("span.grow"), h("em", extra)] : null);
function copied(what) { return (ok) => toast(ok ? `${what} 복사했습니다` : "복사하지 못했습니다", ok ? "" : "err"); }
function inspect(it, v) {
  const frame = it.frameId ? v.frames.find((f) => f.id === it.frameId) : null;
  const hero = (thumb) => h("div.ihero", thumb, h("div.grow", h("b.cut", cardTitle(it, v)), h("small.cut", KIND_LABEL[it.kind] + (frame ? " · " + (str(frame.title) || "프레임") : ""))));
  const tileIcon = (name) => h("i.t", { html: ic(name, 18) });
  const out = [];
  const edit = canEdit();
  switch (it.kind) {
    case "ColorToken": out.push(...inspectColor(it, hero)); break;
    case "Image": {
      const im = it.image || {}, f = filterOf(it);
      out.push(hero(h("i.t", { "data-art": "" }, assetImg(im.assetHash, im.extension, ""))));
      out.push(section("원본"), kv("크기", num(im.originalWidth) ? `${im.originalWidth} × ${im.originalHeight} px` : "알 수 없음"), kv("형식", (str(im.extension) || "png").toUpperCase()), kv("올린 사람", str(im.addedBy) || "호스트"));
      out.push(section("필터 미리보기", "이 화면에만 적용"));
      out.push(h("div", { style: { display: "flex", flexWrap: "wrap", gap: "6px" } }, Object.keys(FILTER_LABEL).map((k) =>
        h("button.btn.sm" + (k === f ? ".raised" : ".ghost"), { type: "button", "aria-pressed": String(k === f), onclick: () => { U.filter.set(it.id, k); dirty("board", "work"); } }, FILTER_LABEL[k]))));
      const pal = (Array.isArray(im.paletteHex) ? im.paletteHex : []).map(cssHex).filter(Boolean).slice(0, 8);
      if (pal.length) out.push(section("팔레트", "눌러서 HEX 복사"), h("div.swatches", pal.map((c) => h("button.mono", { type: "button", "aria-label": c + " 복사", onclick: () => copyText(c).then(copied(c)) }, h("i", { "data-art": "", style: { background: c } }), c))));
      break;
    }
    case "Compare": {
      const st = cmpState(it), setSt = (next) => { U.cmp.set(it.id, { ...st, ...next }); dirty("board", "work"); };
      out.push(hero(tileIcon("split")), section("보기 방식"),
        h("div.row", h("div.seg.fill.plain", { role: "group" }, h("button", { type: "button", "aria-pressed": String(!st.diff), onclick: () => setSt({ diff: false }) }, "나란히"), h("button", { type: "button", "aria-pressed": String(st.diff), onclick: () => setSt({ diff: true }) }, "디프"))),
        kv("분할 위치", Math.round(st.ratio * 100) + "%"), h("div.note", edit ? "카드의 손잡이를 끌면 모든 참가자에게 같은 위치로 보입니다." : "카드의 손잡이를 끌어 이전과 이후를 견줄 수 있습니다."));
      break;
    }
    case "Typo": {
      const t = it.typo || {};
      out.push(hero(tileIcon("text")), section("견본"), h("div", { style: { padding: "10px 12px", borderRadius: "8px", background: "var(--card)", boxShadow: "inset 0 0 0 1px var(--line)", overflow: "hidden", wordBreak: "keep-all", overflowWrap: "anywhere" } }, typoSpec(t, Math.min(1, 22 / clamp(num(t.fontSize, 32), 6, 400)))),
        section("값"), kv("글꼴", str(t.fontFamily) || "보드 글꼴"), kv("크기", num(t.fontSize, 32) + " px"), kv("줄 높이", String(num(t.lineHeight, 1.4))), kv("자간", String(num(t.letterSpacing))));
      out.push(h("div.rowb", h("button.btn.raised.sm", { type: "button", html: ic("copy", 12, 1.9), onclick: () => copyText(`font-family: ${typoFamily({ fontFamily: t.fontFamily })};\nfont-size: ${num(t.fontSize, 32)}px;\nline-height: ${num(t.lineHeight, 1.4)};\nletter-spacing: ${num(t.letterSpacing)}px;`).then(copied("CSS를")) }, "CSS 복사")));
      break;
    }
    case "FilePin": {
      const p = it.filePin || {}, embedded = str(p.storageMode, "Embedded") !== "LocalPath";
      out.push(hero(tileIcon("file")), section("파일"), kv("이름", str(p.fileName) || "이름 없음"), kv("크기", bytesLabel(p.bytes)), kv("형식", (str(p.extension) || "알 수 없음").toUpperCase()), kv("보관", embedded ? "보드에 내장" : "호스트 PC 전용"));
      if (embedded && isSha256(p.sha256)) out.push(h("div.rowb", h("button.btn.raised.sm", { type: "button", html: ic("save", 12, 1.9), onclick: (e) => downloadPin(p, e.currentTarget) }, "내려받기")));
      else if (!embedded) out.push(h("div.note", "이 파일은 호스트 PC에만 있어 내려받을 수 없습니다."));
      break;
    }
    case "Markdown": out.push(...inspectMarkdown(it, hero, tileIcon)); break;
    case "Sticky": out.push(...inspectSticky(it, hero)); break;
    case "Ui": out.push(hero(tileIcon("spark")), ...inspectUi(it)); break;
    default: {
      const a = it.aiTask || {}, st = AI_STATUS[a.status] || AI_STATUS.Running;
      const cards = (ids) => (Array.isArray(ids) ? ids : []).map((id) => v.byId.get(id)).filter(Boolean);
      const list = (label, items) => (items.length ? [section(label), h("div", { style: { display: "flex", flexDirection: "column", gap: "6px" } }, items.map((c) => h("button.pick", { type: "button", style: { marginTop: "0", height: "28px", width: "100%" }, onclick: () => focusCard(c.id) }, h("span.cut", { style: { color: "var(--text)" } }, cardTitle(c, v)), h("span.grow"), h("span", KIND_LABEL[c.kind]))))] : []);
      out.push(hero(tileIcon("spark")), section("상태"), kv("진행", st[0]), kv("출처", AI_SOURCE[a.sourceKind] || AI_SOURCE.Chat), a.labKind ? kv("작업", str(a.labKind)) : null,
        section("요약"), h("div.md", { style: { color: "var(--dim)" } }, str(a.summary) || "요약이 아직 없습니다"), ...list("읽은 카드", cards(a.sourceItemIds)), ...list("만든 카드", cards(a.resultItemIds)),
        h("div.note", "AI 작업은 호스트의 Bloom에서만 조작할 수 있습니다."));
    }
  }
  out.push(section("배치"), kv("위치", `${Math.round(it.x)}, ${Math.round(it.y)}`), kv("크기", `${Math.round(it.w)} × ${Math.round(it.h)}`), it.locked ? kv("고정", "고정됨") : null);
  if (edit) out.push(h("div.rowb", h("button.btn.ghost.sm", { type: "button", html: ic("trash", 12, 1.9), onclick: deleteSelected }, "카드 지우기")));
  return out;
}
/** A live card's rows, as Bloom's work card has them: who made it and when it last changed. Its controls are on the card. */
function inspectUi(it) {
  const ui = it.ui || {}, at = Math.max(num(it.updatedAt), num(it.createdAt));
  return [h("div", { style: { marginTop: "14px" } }, kv("만든 곳", ui.agent === "external" ? "외부 에이전트" : "보드 AI"), at ? kv("바뀐 때", agoLabel(at)) : null)];
}
/** When, said the way Bloom says it (ToolUi.Ago): 방금, N분 전, the time today, else the month and day. */
function agoLabel(ms) {
  const d = Date.now() - ms, at = new Date(ms);
  if (d < 60000) return "방금";
  if (d < 3600000) return `${Math.floor(d / 60000)}분 전`;
  return dayLabel(ms) === "오늘" ? timeFmt.format(at) : `${at.getMonth() + 1}월 ${at.getDate()}일`;
}
function inspectColor(it, hero) {
  const t = it.colorToken || {}, scale = tokenScale(t), seed = parseHex(t.seedHex), out = [];
  out.push(hero(h("i.t", { "data-art": "", style: { background: seed ? toHex(seed) : null } })));
  if (!scale.colors.length) return out.concat(h("div.note", "시드 색이 아직 없습니다."));
  out.push(h("div.it", "시드", h("span.grow"), h("em.mono", `${toHex(seed || scale.colors[0])} · ${oklchLabel(seed || scale.colors[0])}`)));
  out.push(section(scale.palette ? `팔레트 색 ${scale.colors.length}개` : `OKLCH 단계 ${scale.steps[0]}–${scale.steps[scale.steps.length - 1]}`, "눌러서 HEX 복사"));
  const strip = scaleStrip(scale, 30, 7, (step, hex) => copyText(hex).then(copied(`${step} ${hex}`)));
  strip.dataset.art = "";
  out.push(strip, h("div.steplabs", { style: { marginTop: "5px" } }, scale.steps.map((n, i) => h("span.steplab.num" + (i === scale.seedIndex ? ".on" : ""), { style: { fontSize: "10px" } }, String(n)))));
  const at = (step) => { const i = scale.steps.indexOf(step); return i < 0 ? null : scale.colors[i]; };
  const pairs = [];
  const sel = pairInfo(t, scale);
  if (sel) pairs.push(sel);
  for (const [f, b] of [[100, 700], [50, 800], [950, 100], [500, 50]]) { const F = at(f), B = at(b); if (F && B && !pairs.some((p) => p.label === `${f} / ${b}`)) pairs.push({ fg: F, bg: B, ...contrastOf(F, B), label: `${f} / ${b}` }); }
  if (pairs.length) {
    out.push(section("대비 검사", "APCA · WCAG"));
    for (const p of pairs.slice(0, 4)) out.push(h("div.crow", h("span.smp", { "data-art": "", style: { background: toHex(p.bg), color: toHex(p.fg) } }, "가Aa"), h("span.mono.cut", { style: { width: "86px" } }, p.label), h("span.lc.mono", `Lc ${p.lc}`), h("span.mono", `${p.wc.toFixed(1)}:1`), h("span.grow"), h("i.dot" + (p.wc >= 4.5 ? "" : ".warn")), h("span.gr", p.grade)));
  }
  const css = ":root {\n" + scale.steps.map((n, i) => `  --color-${n}: ${toHex(scale.colors[i])};`).join("\n") + "\n}";
  out.push(section("내보내기", "CSS 변수"));
  const code = h("div.codeb", { tabindex: "0", "aria-label": "CSS 변수" }, h("em", ":root {\n"));
  scale.steps.forEach((n, i) => code.append(document.createTextNode("  "), h("i", { "data-art": "", style: { background: toHex(scale.colors[i]) } }), document.createTextNode(`--color-${n}: ${toHex(scale.colors[i])};\n`)));
  code.appendChild(h("em", "}"));
  out.push(code, h("div.rowb", h("button.btn.raised.sm", { type: "button", html: ic("copy", 12, 1.9), onclick: () => copyText(css).then(copied("CSS 변수를")) }, "CSS 복사"),
    h("button.btn.ghost.sm", { type: "button", html: ic("copy", 12, 1.9), onclick: () => copyText(scale.colors.map(toHex).join(", ")).then(copied("HEX 목록을")) }, "HEX 복사")));
  return out;
}
function debounced(fn, ms) { let timer = 0, last = null; const run = () => { clearTimeout(timer); timer = 0; if (last) { const a = last; last = null; fn(...a); } }; const f = (...a) => { last = a; clearTimeout(timer); timer = setTimeout(run, ms); }; f.flush = run; return f; }
function inspectSticky(it, hero) {
  const st = it.sticky || {}, slot = str(st.colorSlot, "Amber"), out = [hero(h("i.t", { data: { slot }, style: { background: "var(--s-bg)" } }))];
  if (!canEdit()) return out.concat(section("내용"), h("div.md", { style: { whiteSpace: "pre-wrap" } }, str(st.text) || "내용 없음"));
  const save = debounced((text) => commit("op", [makeOp("SetField", it.id, "sticky.text", text)]), 350);
  const ta = h("textarea.ta", { maxlength: 4000, placeholder: "포스트잇 내용", "aria-label": "포스트잇 내용", oninput: (e) => save(e.target.value), onblur: () => { save.flush(); workSig = ""; dirty("work"); } });
  ta.value = str(st.text);
  out.push(section("내용"), ta, section("색"), h("div.slots", ["Amber", "Rose", "Mint", "Sky", "Lavender", "Neutral"].map((k) =>
    h("button", { type: "button", data: { slot: k }, "aria-pressed": String(k === slot), "aria-label": SLOT_LABEL[k], onclick: () => commit("op", [makeOp("SetField", it.id, "sticky.colorSlot", k)]) }))));
  return out;
}
const SLOT_LABEL = dict({ Amber: "노랑", Rose: "분홍", Mint: "민트", Sky: "하늘", Lavender: "보라", Neutral: "회색" });
let leaseTimer = 0;
function inspectMarkdown(it, hero, tileIcon) {
  const m = it.markdown || {}, lease = S.leases.get(it.id), held = lease && lease.until > Date.now() && lease.actorId !== S.clientId;
  const out = [hero(tileIcon("doc"))];
  if (!canEdit() || held) {
    if (held) out.push(h("div.note", `${lease.nick} 님이 편집하고 있어 잠시 읽기 전용입니다.`));
    return out.concat(section("내용"), renderMarkdown(str(m.text)).el);
  }
  const saveText = debounced((text) => commit("op", [makeOp("SetField", it.id, "markdown.text", text)]), 450);
  const saveTitle = debounced((title) => commit("op", [makeOp("SetField", it.id, "markdown.title", title)]), 450);
  const hold = () => { clearInterval(leaseTimer); sendLease(it.id, Date.now() + 30000); leaseTimer = setInterval(() => sendLease(it.id, Date.now() + 30000), 20000); };
  const release = () => { clearInterval(leaseTimer); leaseTimer = 0; saveText.flush(); saveTitle.flush(); sendLease(it.id, 0); workSig = ""; dirty("work"); };
  const title = h("input.inp", { type: "text", maxlength: 120, "aria-label": "문서 제목", oninput: (e) => saveTitle(e.target.value), onfocus: hold, onblur: release });
  title.value = str(m.title);
  const ta = h("textarea.ta", { style: { minHeight: "220px" }, maxlength: 60000, placeholder: "마크다운으로 입력", "aria-label": "문서 내용", spellcheck: "false", oninput: (e) => saveText(e.target.value), onfocus: hold, onblur: release });
  ta.value = str(m.text);
  out.push(section("제목"), title, section("내용", "마크다운"), ta, h("div.note", "입력하는 동안 다른 참가자에게는 편집 중으로 표시됩니다."));
  return out;
}
async function downloadPin(pin, button) {
  button.disabled = true;
  try {
    const b = await loadBlob(pin.sha256, pin.extension);
    const a = h("a", { href: b.url, download: str(pin.fileName) || "file." + str(pin.extension, "bin"), style: { display: "none" } });
    document.body.appendChild(a); a.click(); a.remove();
  } catch { toast("파일을 내려받지 못했습니다", "err"); }
  button.disabled = false;
}
