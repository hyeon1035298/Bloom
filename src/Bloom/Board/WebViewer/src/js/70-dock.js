// The 304px dock: [작업 카드 | 채팅]. The work card pane inspects the selected card (and edits it on an edit link);
// the chat pane is the team's sealed chat, with @card mentions and bubbles that can be sent or dragged onto the board.
const ROLE_LABEL = dict({ host: "호스트", edit: "편집", view: "보기" });
const chatVisible = () => S.phase === "live" && U.dockOpen && U.dockTab === "chat";
let workSig = "";

function renderDock() {
  const show = S.phase === "live" || S.phase === "reconnecting";
  D.dock.hidden = !show || !U.dockOpen;
  if (D.dock.hidden) return;
  for (const b of $$("[data-tab]", D.dockTabs)) b.setAttribute("aria-selected", String(b.dataset.tab === U.dockTab));
  D.work.hidden = U.dockTab !== "work";
  D.chatPane.hidden = U.dockTab !== "chat";
  if (U.dockTab === "work") renderWork();
  else { if (S.unread) { S.unread = 0; dirty("header"); } renderChat(); }
}

/* ---- work card ---- */
function renderWork() {
  const v = view();
  if (!v) return;
  const it = U.sel ? v.byId.get(U.sel) : null;
  const lease = it ? S.leases.get(it.id) : null;
  const sig = it ? it.id + "|" + JSON.stringify(it) + "|" + canEdit() + "|" + (U.filter.get(it.id) || "") + "|" + JSON.stringify(U.cmp.get(it.id) || 0) + "|" + (lease ? lease.nick + lease.until : "")
    : "none|" + v.items.length + "|" + v.frames.length + "|" + v.comments.map((c) => c.id + !!c.resolved).join();
  if (sig === workSig) return;
  const active = document.activeElement;
  if (it && active && D.work.contains(active) && /^(TEXTAREA|INPUT)$/.test(active.tagName) && workSig.startsWith(it.id + "|")) return; // typing: keep the field
  workSig = sig;
  clear(D.work);
  if (!it) return void D.work.appendChild(workEmpty(v));
  append(D.work, inspect(it, v));
}
function workEmpty(v) {
  const open = v.comments.filter((c) => !c.resolved);
  return h("div.empty", h("i.tile", { html: ic("select", 18) }), h("div", "카드를 선택하면 세부 정보가 여기에 표시됩니다"),
    h("div", { style: { display: "flex", gap: "6px", flexWrap: "wrap", justifyContent: "center" } }, h("span.chipx", `카드 ${v.items.length}`), h("span.chipx", `프레임 ${v.frames.length}`), h("span.chipx", `열린 코멘트 ${open.length}`)),
    open.length ? h("div", { style: { display: "flex", flexDirection: "column", gap: "6px", width: "100%", marginTop: "6px" } }, open.slice(0, 5).map((c) =>
      h("button.pick", { type: "button", style: { marginTop: "0", height: "30px", width: "100%" }, onclick: () => { U.openPin = c.id; const r = plateRect(); U.pan.x = Math.round(r.width / 2 - c.x * U.zoom); U.pan.y = Math.round(r.height / 2 - c.y * U.zoom); applyView(true); dirty("board"); } },
        h("i.av.xs", { style: { width: "18px", height: "18px", borderRadius: "50%" } }, initials(c.author)), h("span.cut.grow", { style: { textAlign: "left", color: "var(--text)" } }, str(c.text))))) : null);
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
      out.push(section("원본"), kv("크기", num(im.originalWidth) ? `${im.originalWidth} × ${im.originalHeight} px` : "알 수 없음"), kv("형식", (str(im.extension) || "png").toUpperCase()));
      out.push(section("필터 미리보기", "이 화면에만 적용"));
      out.push(h("div", { style: { display: "flex", flexWrap: "wrap", gap: "6px" } }, Object.keys(FILTER_LABEL).map((k) =>
        h("button.btn.sm" + (k === f ? ".raised" : ".ghost"), { type: "button", "aria-pressed": String(k === f), onclick: () => { U.filter.set(it.id, k); dirty("board", "dock"); } }, FILTER_LABEL[k]))));
      const pal = (Array.isArray(im.paletteHex) ? im.paletteHex : []).map(cssHex).filter(Boolean).slice(0, 8);
      if (pal.length) out.push(section("팔레트", "눌러서 HEX 복사"), h("div.swatches", pal.map((c) => h("button.mono", { type: "button", "aria-label": c + " 복사", onclick: () => copyText(c).then(copied(c)) }, h("i", { "data-art": "", style: { background: c } }), c))));
      break;
    }
    case "Compare": {
      const st = cmpState(it), setSt = (next) => { U.cmp.set(it.id, { ...st, ...next }); dirty("board", "dock"); };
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
    case "Ui": out.push(hero(tileIcon("spark"))); break;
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
  const ta = h("textarea.ta", { maxlength: 4000, placeholder: "포스트잇 내용", "aria-label": "포스트잇 내용", oninput: (e) => save(e.target.value), onblur: () => { save.flush(); workSig = ""; dirty("dock"); } });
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
  const release = () => { clearInterval(leaseTimer); leaseTimer = 0; saveText.flush(); saveTitle.flush(); sendLease(it.id, 0); workSig = ""; dirty("dock"); };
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

/* ---- chat ---- */
let mention = null;      // { id, title } chosen from the @ list for the message being typed
let mentionList = null;  // the open @ list: { items, index, start }
function buildChatPane() {
  D.pstrip = h("div.pstrip");
  D.msgs = h("div.msgs", { role: "log", "aria-live": "polite", "aria-label": "팀 채팅" });
  D.chatFoot = h("div.dfoot");
  D.chatPane = h("div", { style: { display: "flex", flexDirection: "column", flex: "1", minHeight: "0" }, hidden: true },
    h("div.dsub", h("b.sb", { style: { fontSize: "12.5px" } }, "팀 채팅"), h("span.grow"), h("span.e2e", { title: "메시지는 참가자의 브라우저에서만 풀립니다" }, h("span.okc", { html: ic("shield", 13, 1.9) }), "종단간 암호화")),
    D.pstrip, D.msgs, D.chatFoot);
  D.msgs.addEventListener("pointerdown", onBubbleDown);
  return D.chatPane;
}
let footSig = "", chatDraft = ""; // the draft outlives the field, which is drawn again when the connection or the rights change
function renderChatFoot() {
  const sig = String(canChat()) + S.phase;
  if (sig === footSig) return;
  footSig = sig;
  clear(D.chatFoot);
  D.chatInput = null;
  if (!canChat()) return void D.chatFoot.appendChild(h("div.ro", S.phase === "live" ? "이 링크에서는 채팅을 읽을 수만 있습니다." : "다시 연결되면 메시지를 보낼 수 있습니다."));
  const input = h("input", { type: "text", placeholder: "메시지 보내기", maxlength: 4000, "aria-label": "메시지", autocomplete: "off", enterkeyhint: "send" });
  const submit = () => {
    const text = input.value.trim();
    if (!text) return;
    const m = mention && text.includes("@" + mention.title) ? mention.id : null;
    if (sendChat(text, m)) { input.value = ""; chatDraft = ""; mention = null; closeMentions(); D.msgs.dataset.stick = "1"; }
  };
  input.value = chatDraft;
  input.addEventListener("input", () => { chatDraft = input.value; updateMentions(); });
  input.addEventListener("keydown", (e) => {
    if (mentionList) {
      if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); mentionList.index = (mentionList.index + (e.key === "ArrowDown" ? 1 : mentionList.items.length - 1)) % mentionList.items.length; return drawMentions(); }
      if (e.key === "Enter" || e.key === "Tab") { e.preventDefault(); return pickMention(mentionList.items[mentionList.index]); }
      if (e.key === "Escape") { e.preventDefault(); return closeMentions(); }
    }
    if (e.key === "Enter" && !e.isComposing) { e.preventDefault(); submit(); }
  });
  input.addEventListener("blur", () => setTimeout(closeMentions, 120));
  D.chatInput = input;
  D.chatFoot.append(h("div.field", input, h("button.ib.s24", { type: "button", "aria-label": "카드 언급", title: "카드 언급", html: ic("at", 14), onclick: () => { input.focus(); const at = input.selectionStart ?? input.value.length; input.setRangeText((at > 0 && !/\s$/.test(input.value.slice(0, at)) ? " @" : "@"), at, at, "end"); chatDraft = input.value; updateMentions(); } })),
    h("button.ibtn", { type: "button", "aria-label": "보내기", title: "보내기", html: ic("send", 14), onclick: submit }));
}
function updateMentions() {
  const input = D.chatInput, v = view();
  if (!input || !v) return closeMentions();
  const before = input.value.slice(0, input.selectionStart ?? input.value.length), m = /(?:^|\s)@([^\s@]{0,24})$/.exec(before);
  if (!m) return closeMentions();
  const q = m[1].toLowerCase();
  const items = v.items.map((it) => ({ id: it.id, title: cardTitle(it, v), kind: KIND_LABEL[it.kind] })).filter((x) => !q || x.title.toLowerCase().replace(/\s/g, "").includes(q)).slice(0, 6);
  mentionList = { items, index: 0, start: before.length - m[1].length - 1 };
  drawMentions();
}
function drawMentions() {
  if (D.mentionPop) D.mentionPop.remove();
  D.mentionPop = null;
  if (!mentionList) return;
  D.mentionPop = h("div.pop.menu.mpop", { role: "listbox", "aria-label": "카드 언급" }, mentionList.items.length
    ? mentionList.items.map((x, i) => h("button" + (i === mentionList.index ? ".act" : ""), { type: "button", role: "option", "aria-selected": String(i === mentionList.index), onpointerdown: (e) => { e.preventDefault(); pickMention(x); } }, h("i"), h("span.cut.grow", x.title), h("span", { style: { color: "var(--faint)", fontSize: "11px" } }, x.kind)))
    : h("div.none", "맞는 카드가 없습니다"));
  D.chatFoot.appendChild(D.mentionPop);
}
function pickMention(x) {
  const input = D.chatInput;
  if (!input || !mentionList || !x) return closeMentions();
  const end = input.selectionStart ?? input.value.length, word = "@" + x.title.replace(/\s+/g, " ");
  input.setRangeText(word + " ", mentionList.start, end, "end");
  chatDraft = input.value;
  mention = { id: x.id, title: x.title.replace(/\s+/g, " ") };
  closeMentions();
  input.focus();
}
function closeMentions() { mentionList = null; if (D.mentionPop) D.mentionPop.remove(); D.mentionPop = null; }

let chatSig = "";
function renderChat() {
  renderChatFoot();
  const v = view();
  if (!v) return;
  const guests = S.peers.filter((p) => p.id !== S.clientId);
  clear(D.pstrip);
  append(D.pstrip, [h("i.av.xs.host", initials(S.hostNick || "호스트")), h("i.av.xs.me", initials(S.nick)), guests.slice(0, 3).map((p) => h("i.av.xs", initials(p.nick))),
    h("span.cut", `호스트 · 참가자 ${guests.length + 1}명`), h("span.grow"), h("i.led" + (S.phase === "live" ? "" : ".warn")), h("span", S.phase === "live" ? "실시간" : "연결 중")]);
  const titles = S.chat.map((m) => (m.mentionItemId ? (v.byId.has(m.mentionItemId) ? cardTitle(v.byId.get(m.mentionItemId), v) : "-") : "")).join("|");
  const sig = S.chat.length + "|" + (S.chat.length ? S.chat[S.chat.length - 1].id : "") + "|" + titles + "|" + canEdit() + canReview();
  if (sig === chatSig || bdrag) return; // a bubble in the hand keeps its element; drawn again when it lands
  chatSig = sig;
  const stick = D.msgs.dataset.stick === "1" || D.msgs.scrollHeight - D.msgs.scrollTop - D.msgs.clientHeight < 60;
  delete D.msgs.dataset.stick;
  clear(D.msgs);
  if (!S.chat.length) { D.msgs.appendChild(h("div.empty", h("i.tile", { html: ic("chat", 18) }), h("div", "아직 메시지가 없습니다. 카드 이름 앞에 @를 붙이면 그 카드로 바로 갈 수 있습니다."))); return; }
  const list = S.chat.slice().sort((a, b) => a.createdAt - b.createdAt);
  let prev = null, lastOther = null;
  for (const m of list) if (!m.mine) lastOther = m;
  for (const m of list) {
    const day = dayLabel(m.createdAt);
    if (!prev || dayLabel(prev.createdAt) !== day) { D.msgs.appendChild(h("span.day", day)); prev = null; }
    const time = timeFmt.format(new Date(m.createdAt));
    if (!prev || prev.authorId !== m.authorId || prev.mine !== m.mine || m.createdAt - prev.createdAt > 5 * 60000)
      D.msgs.appendChild(m.mine ? h("div.mh.me", h("span", `나 · ${ROLE_LABEL[m.role]} · ${time}`))
        : h("div.mh", h("i.av.xs" + (m.role === "host" ? ".host" : ""), initials(m.nick)), h("b.cut", m.nick), h("span.role", ROLE_LABEL[m.role]), h("span", time)));
    const bub = h("div.bub" + (m.mine ? ".me" : ""), { data: { mid: m.id }, title: "끌어서 보드에 놓기" }, bubbleContent(m, v));
    D.msgs.appendChild(h("div.brow" + (m.mine ? ".me" : ""), bub, h("button.tob", { type: "button", data: { send: m.id }, "aria-label": "보드로 보내기", title: "보드로 보내기", html: ic("tonote", 13, 1.9), onclick: (e) => sendToBoard(m, e.currentTarget) })));
    if (m === lastOther) D.msgs.appendChild(h("div.acts", h("button.btn.ghost.sm", { type: "button", data: { send: m.id }, html: ic("tonote", 12, 1.9), onclick: (e) => sendToBoard(m, e.currentTarget) }, "보드로 보내기")));
    prev = m;
  }
  if (stick) D.msgs.scrollTop = D.msgs.scrollHeight;
}
function bubbleContent(m, v) {
  if (!m.mentionItemId) return [m.text];
  const it = v.byId.get(m.mentionItemId), title = it ? cardTitle(it, v) : "";
  const chip = h("button.mention", { type: "button", data: { item: m.mentionItemId }, disabled: !it, title: it ? "카드로 이동" : "지워진 카드", onclick: (e) => { e.stopPropagation(); if (!focusCard(m.mentionItemId)) toast("지워진 카드입니다", "err"); } }, h("i"), h("span", "@" + (title || "지워진 카드")));
  let at = -1, len = 0;
  if (title) { const word = "@" + title.replace(/\s+/g, " "); at = m.text.indexOf(word); len = word.length; }
  if (at < 0) { const mm = /@[^\s@]+/.exec(m.text); if (mm) { at = mm.index; len = mm[0].length; } }
  return at < 0 ? [m.text, " ", chip] : [m.text.slice(0, at), chip, m.text.slice(at + len)];
}

/* ---- from a bubble to the board ---- */
/** What dropping (or sending) a bubble makes: "sticky" (edit links, on open board), "comment" (review), or "none". */
function dropMode(overCard, preferComment) {
  const sticky = canEdit(), comment = canReview();
  if (!sticky && !comment) return "none";
  if (overCard && comment) return "comment";
  if (sticky && !preferComment) return "sticky";
  return comment ? "comment" : "sticky";
}
function placeFromChat(mode, text, x, y, itemId) {
  if (mode === "sticky") { const it = createSticky(x, y, text); if (it) { select(it.id); toast("포스트잇을 만들었습니다"); requestAnimationFrame(() => { const c = cache.cards.get(it.id); if (c) c.el.classList.add("flash"); }); } return it; }
  if (mode === "comment") { const c = createComment(x, y, text, itemId); if (c) { U.openPin = c.id; toast("핀 코멘트를 남겼습니다"); dirty("board"); } return c; }
  toast("보기 전용 링크에서는 보드에 남길 수 없습니다", "err");
  return null;
}
let menuPop = null;
function closeMenu() { if (menuPop) menuPop.remove(); menuPop = null; removeEventListener("pointerdown", menuAway, true); }
function menuAway(e) { if (menuPop && !menuPop.contains(e.target)) closeMenu(); }
function sendToBoard(m, anchor) {
  closeMenu();
  if (dropMode(false) === "none") return void placeFromChat("none");
  const go = (mode) => {
    closeMenu();
    const v = view(), target = m.mentionItemId && v ? v.byId.get(m.mentionItemId) : null, r = plateRect();
    if (U.view !== "board") { U.view = "board"; renderAll(new Set(["layout", "header", "board"])); }
    let p, itemId = null;
    if (target && mode === "comment") { p = { x: target.x + target.w - 18, y: target.y + 22 }; itemId = target.id; }
    else if (target) p = { x: target.x + target.w + 24, y: target.y };
    else { const n = (v ? v.items.length + v.comments.length : 0) % 5; p = toBoard(r.left + r.width / 2 - 100 + n * 18, r.top + r.height / 2 - 90 + n * 18); }
    const made = placeFromChat(mode, m.text, p.x, p.y, itemId);
    if (made) { const sp = toScreen(made.x, made.y); if (sp.x < 40 || sp.y < 40 || sp.x > r.width - 240 || sp.y > r.height - 200) { U.pan.x += Math.round(r.width / 2 - 100 - sp.x); U.pan.y += Math.round(r.height / 2 - 90 - sp.y); applyView(true); } }
  };
  if (!canEdit()) return go("comment");
  const ar = anchor.getBoundingClientRect();
  menuPop = h("div.pop.menu", { role: "menu", style: { position: "fixed" } },
    h("button", { type: "button", role: "menuitem", data: { mode: "sticky" }, html: ic("note", 14), onclick: () => go("sticky") }, "포스트잇으로 보내기"),
    h("button", { type: "button", role: "menuitem", data: { mode: "comment" }, html: ic("comment", 14), onclick: () => go("comment") }, "핀 코멘트로 보내기"));
  $("#float").appendChild(menuPop);
  const w = menuPop.offsetWidth, hh = menuPop.offsetHeight;
  menuPop.style.left = clamp(ar.left + ar.width / 2 - w / 2, 8, innerWidth - w - 8) + "px";
  menuPop.style.top = (ar.top - hh - 6 < 48 ? ar.bottom + 6 : ar.top - hh - 6) + "px";
  setTimeout(() => addEventListener("pointerdown", menuAway, true), 0);
  menuPop.firstChild.focus();
}

let bdrag = null;
function onBubbleDown(e) {
  const bub = e.target.closest(".bub");
  if (!bub || e.button !== 0 || e.pointerType === "touch" || e.target.closest(".mention")) return;
  const m = S.chat.find((x) => x.id === bub.dataset.mid);
  if (!m) return;
  bdrag = { m, bub, sx: e.clientX, sy: e.clientY, pointer: e.pointerId, on: false, mode: "out", shift: e.shiftKey };
  try { bub.setPointerCapture(e.pointerId); } catch { /* a synthetic pointer */ }
  bub.addEventListener("pointermove", onBubbleMove);
  bub.addEventListener("pointerup", onBubbleUp);
  bub.addEventListener("pointercancel", onBubbleUp);
  addEventListener("keydown", onBubbleKey, true);
  addEventListener("keyup", onBubbleKey, true);
}
function onBubbleKey(e) {
  if (!bdrag) return;
  if (e.key === "Escape") { e.preventDefault(); return endBubbleDrag(); }
  if (e.key === "Shift") { bdrag.shift = e.type === "keydown"; if (bdrag.on) aimBubble(bdrag.lx, bdrag.ly); }
}
function onBubbleMove(e) {
  if (!bdrag || e.pointerId !== bdrag.pointer) return;
  if (!bdrag.on) {
    if (Math.hypot(e.clientX - bdrag.sx, e.clientY - bdrag.sy) < 5) return;
    bdrag.on = true;
    bdrag.bub.classList.add("lift");
    document.body.classList.add("dragging");
    bdrag.hint = h("span");
    bdrag.ghost = h("div.dghost", { "aria-hidden": "true" }, h("div.gb", Array.from(bdrag.m.text).slice(0, 90).join("")), h("div.gh", { html: ic("tonote", 12, 2) }, bdrag.hint));
    document.body.appendChild(bdrag.ghost);
    bdrag.cross = h("div.dropx", h("i"));
    D.plate.appendChild(bdrag.cross);
  }
  bdrag.shift = e.shiftKey;
  aimBubble(e.clientX, e.clientY);
}
/** Where the dragged bubble would land: updates the ghost's hint, the crosshair and the card under the pointer. */
function aimBubble(cx, cy) {
  const d = bdrag;
  d.lx = cx; d.ly = cy;
  d.ghost.style.transform = `translate(${cx + 10}px, ${cy + 12}px)`;
  const el = document.elementFromPoint(cx, cy);
  const over = U.view === "board" && el && D.plate.contains(el) && !el.closest(".isle, .pop");
  const cardEl = over ? el.closest(".card") : null;
  if (d.card && d.card !== cardEl) d.card.classList.remove("drop");
  d.card = null;
  d.mode = over ? dropMode(!!cardEl, d.shift) : "out";
  if (cardEl && d.mode === "comment") { d.card = cardEl; cardEl.classList.add("drop"); }
  d.ghost.className = "dghost " + d.mode;
  d.hint.textContent = d.mode === "sticky" ? "놓아서 포스트잇 생성" : d.mode === "comment" ? (d.card ? "놓아서 이 카드에 핀 코멘트 생성" : "놓아서 핀 코멘트 생성") : d.mode === "none" ? "보기 전용 링크에서는 보드에 남길 수 없습니다" : "보드 위에 놓으십시오";
  document.body.classList.toggle("nodrop", d.mode === "none");
  const r = plateRect();
  d.cross.className = "dropx" + (d.mode === "none" || d.mode === "out" ? " no" : d.card ? " card" : "");
  d.cross.style.left = cx - r.left + "px"; d.cross.style.top = cy - r.top + "px";
}
function onBubbleUp(e) {
  if (!bdrag || e.pointerId !== bdrag.pointer) return;
  const d = bdrag;
  if (d.on && e.type === "pointerup") {
    aimBubble(e.clientX, e.clientY);
    const p = toBoard(e.clientX, e.clientY), itemId = bdrag.card ? bdrag.card.dataset.id : null, mode = bdrag.mode;
    endBubbleDrag();
    if (mode !== "out") placeFromChat(mode, d.m.text, p.x, p.y, itemId);
    return;
  }
  endBubbleDrag();
}
function endBubbleDrag() {
  const d = bdrag;
  bdrag = null;
  if (!d) return;
  try { d.bub.releasePointerCapture(d.pointer); } catch { /* released already */ }
  d.bub.removeEventListener("pointermove", onBubbleMove);
  d.bub.removeEventListener("pointerup", onBubbleUp);
  d.bub.removeEventListener("pointercancel", onBubbleUp);
  removeEventListener("keydown", onBubbleKey, true);
  removeEventListener("keyup", onBubbleKey, true);
  d.bub.classList.remove("lift");
  if (d.card) d.card.classList.remove("drop");
  if (d.ghost) d.ghost.remove();
  if (d.cross) d.cross.remove();
  document.body.classList.remove("dragging", "nodrop");
  dirty("chat");
}
