// The chat window over the board's right edge (BoardChatBubble): the team's sealed chat, with @card mentions and
// bubbles that can be sent or dragged onto the board. It sits GAP in from the edges, from under the header down to just
// above the tool pill (to the bottom in the document view). Its left edge drags it CHAT_MIN to CHAT_MAX wide, never so
// wide that less than BOARD_ROOM of the board stays in sight; the width it is let go at is kept in this browser.
const ROLE_LABEL = dict({ host: "호스트", edit: "편집", view: "보기" });
const CHAT_MIN = 300, CHAT_MAX = 640, CHAT_WIDTH = 360, BOARD_ROOM = 240, CHAT_KEY = "bloom.board.chatWidth";
const chatVisible = () => S.phase === "live" && U.chatOpen;
let chatWidth = CHAT_WIDTH; // as last let go, before it is fitted to the room there is
let mention = null;      // { id, title } chosen from the @ list for the message being typed
let mentionList = null;  // the open @ list: { items, index, start }
function buildChat() {
  try { const kept = Number(localStorage.getItem(CHAT_KEY)); if (kept > 0) chatWidth = clamp(kept, CHAT_MIN, CHAT_MAX); } catch { /* storage is off */ }
  D.pstrip = h("div.pstrip");
  D.msgs = h("div.msgs", { role: "log", "aria-live": "polite", "aria-label": "팀 채팅" });
  D.chatFoot = h("div.dfoot");
  D.chatGrip = h("div.cgrip", { role: "separator", tabindex: "0", "aria-orientation": "vertical", "aria-label": "끌어서 너비 조절", title: "끌어서 너비 조절", "aria-valuemin": String(CHAT_MIN), "aria-valuemax": String(CHAT_MAX) }, h("i"));
  D.chatGrip.addEventListener("pointerdown", onGripDown);
  D.chatGrip.addEventListener("keydown", (e) => { if (e.key === "ArrowLeft" || e.key === "ArrowRight") { e.preventDefault(); keepChatWidth(fitChat(D.chatw.offsetWidth + (e.key === "ArrowLeft" ? 16 : -16))); } });
  D.chatw = h("aside.chatw", { "aria-label": "팀 채팅", hidden: true }, D.chatGrip,
    h("div.chtop", h("b.sb.grow", "팀 채팅"), h("span.e2e", { title: "메시지는 참가자의 브라우저에서만 풀립니다" }, h("span.okc", { html: ic("shield", 13, 1.9) }), "종단간 암호화"),
      h("button.ib", { type: "button", "aria-label": "채팅 닫기", title: "채팅 닫기", html: ic("x", 15), onclick: () => setChatOpen(false) })),
    D.pstrip, D.msgs, D.chatFoot);
  D.msgs.addEventListener("pointerdown", onBubbleDown);
  addEventListener("resize", () => { if (!D.chatw.hidden) { fitChat(chatWidth); placeWork(); } });
  return D.chatw;
}
function setChatOpen(open) { U.chatOpen = open; dirty("header", "work"); }
/** Someone else's message while the chat window is closed: a chime, the window opens, and a card says who wrote what
    (a click on it, or six seconds, takes it away). */
function chatArrived(nick, text) {
  chime();
  setChatOpen(true);
  for (const old of $$(".chatn", D.toasts)) old.remove();
  const card = h("button.isle.toast.chatn", { type: "button", title: "채팅 보기", onclick: () => { card.remove(); setChatOpen(true); } },
    h("span.sp", { html: ic("chat", 15) }), h("span.chatn-t", h("b.cut", nick), h("span.chatn-m", text)));
  D.toasts.appendChild(card);
  setTimeout(() => card.remove(), 6000);
}
let chimeAudio = null;
/** Bloom's chat chime (two quick rising notes, B5 then E6), made here; silent where the browser gives no sound. */
function chime() {
  try {
    chimeAudio = chimeAudio || new AudioContext();
    if (chimeAudio.state === "suspended") chimeAudio.resume();
    const t0 = chimeAudio.currentTime + 0.01;
    for (const [hz, at] of [[987.77, 0], [1318.51, 0.08]]) {
      const osc = chimeAudio.createOscillator(), gain = chimeAudio.createGain();
      osc.frequency.value = hz;
      gain.gain.setValueAtTime(0, t0 + at);
      gain.gain.linearRampToValueAtTime(0.16, t0 + at + 0.006);
      gain.gain.exponentialRampToValueAtTime(0.0001, t0 + at + 0.55);
      osc.connect(gain).connect(chimeAudio.destination);
      osc.start(t0 + at);
      osc.stop(t0 + at + 0.6);
    }
  } catch { /* no sound here: the card still shows */ }
}
function renderChatWindow() {
  const live = S.phase === "live" || S.phase === "reconnecting";
  D.chatw.hidden = !live || !U.chatOpen;
  if (D.chatw.hidden) return;
  D.chatw.classList.toggle("doc", U.view === "doc");
  fitChat(chatWidth);
  if (S.unread) { S.unread = 0; dirty("header"); }
  renderChat();
}
/** Sets the window `w` wide as far as the room allows; returns the width it got. */
function fitChat(w) {
  const room = Math.max(CHAT_MIN, Math.min(CHAT_MAX, D.app.clientWidth - GAP * 2 - BOARD_ROOM));
  const got = Math.round(clamp(w, CHAT_MIN, room));
  D.chatw.style.width = got + "px";
  D.chatGrip.setAttribute("aria-valuenow", String(got));
  return got;
}
function keepChatWidth(w) {
  placeWork();
  if (w === chatWidth) return;
  chatWidth = w;
  try { localStorage.setItem(CHAT_KEY, String(w)); } catch { /* storage is off */ }
}
let gripDrag = null;
function onGripDown(e) {
  if (e.button !== 0) return;
  e.preventDefault();
  gripDrag = { x: e.clientX, w: D.chatw.offsetWidth, pointer: e.pointerId, moved: false };
  try { D.chatGrip.setPointerCapture(e.pointerId); } catch { /* a synthetic pointer */ }
  D.chatGrip.addEventListener("pointermove", onGripMove);
  D.chatGrip.addEventListener("pointerup", onGripUp);
  D.chatGrip.addEventListener("pointercancel", onGripUp);
  document.body.classList.add("sizing");
}
function onGripMove(e) {
  if (!gripDrag || e.pointerId !== gripDrag.pointer) return;
  gripDrag.moved = true;
  fitChat(gripDrag.w + gripDrag.x - e.clientX);
  placeWork();
}
/** The drag ended: the width it was let go at is kept (a press with no drag keeps nothing). */
function onGripUp(e) {
  if (!gripDrag || e.pointerId !== gripDrag.pointer) return;
  const moved = gripDrag.moved;
  gripDrag = null;
  try { D.chatGrip.releasePointerCapture(e.pointerId); } catch { /* released already */ }
  D.chatGrip.removeEventListener("pointermove", onGripMove);
  D.chatGrip.removeEventListener("pointerup", onGripUp);
  D.chatGrip.removeEventListener("pointercancel", onGripUp);
  document.body.classList.remove("sizing");
  if (moved) keepChatWidth(D.chatw.offsetWidth);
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
    h("span.cut", `호스트와 참가자 ${guests.length + 1}명`), h("span.grow"), h("i.led" + (S.phase === "live" ? "" : ".warn")), h("span", S.phase === "live" ? "실시간" : "연결 중")]);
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
      D.msgs.appendChild(m.mine ? h("div.mh.me", h("span", `나, ${ROLE_LABEL[m.role]}, ${time}`))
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
