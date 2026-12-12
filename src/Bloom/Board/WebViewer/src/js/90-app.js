// The page: the fixed screen (40px header, board plate, tool pill, the floating work card and chat), the gate in front
// of it (nickname, PIN, waiting room, endings), and start-up — where the key is taken out of the address and kept in
// memory only.
function buildApp() {
  const app = $("#app");
  D.app = app;
  D.title = h("b.ttl.cut");
  D.e2e = h("span.e2e");
  D.role = h("span.badge");
  D.viewSeg = h("div.seg", { role: "tablist", "aria-label": "보기" },
    h("button", { type: "button", role: "tab", data: { view: "board" }, onclick: () => setView("board") }, "보드"),
    h("button", { type: "button", role: "tab", data: { view: "doc" }, onclick: () => setView("doc") }, "문서"));
  D.avs = h("div.avs");
  D.markBtn = h("button.tgl.hide-s", { type: "button", onclick: () => { U.markup = !U.markup; U.openPin = null; dirty("layout", "header", "board"); } });
  D.themeBtn = h("button.ib", { type: "button", onclick: () => setTheme(U.theme === "dark" ? "light" : "dark") });
  D.chatBtn = h("button.tgl", { type: "button", onclick: () => setChatOpen(!U.chatOpen) });
  const header = h("header.hd", D.title, D.viewSeg, h("span.vr.hide-s"), D.e2e, D.role, h("span.grow"), D.avs, h("span.vr.hide-s", { style: { margin: "0 6px 0 10px" } }), D.markBtn, D.themeBtn);

  D.grid = h("div.grid");
  D.frames = h("div.layer");
  D.links = s("svg", { class: "layer", "aria-hidden": "true" });
  D.cards = h("div.layer");
  D.marks = s("svg", { class: "layer mk", "aria-hidden": "true" });
  D.stamps = h("div.layer.mk");
  D.pins = h("div.layer.mk");
  D.laser = s("svg", { class: "layer", "data-layer": "laser", "aria-hidden": "true" }); // shown whatever the markup switch says: a pointer, not a mark
  D.cursors = h("div.layer");
  D.world = h("div.world", D.frames, D.links, D.cards, D.marks, D.stamps, D.pins, D.laser, D.cursors);
  D.tools = h("div.isle.tools", { role: "toolbar", "aria-label": "도구" });
  D.stampPick = h("div.isle.stamppick", { role: "group", "aria-label": "스탬프 고르기", hidden: true });
  D.zoomLabel = h("button.zv.num", { type: "button", title: "100%로 보기", onclick: () => { const r = plateRect(); zoomAt(r.left + r.width / 2, r.top + r.height / 2, 1, true); } }, "100%");
  const zoomp = h("div.isle.zoomp", { role: "group", "aria-label": "확대와 축소" },
    h("button.ib.s24", { type: "button", "aria-label": "축소", title: "축소", html: ic("minus", 14), onclick: () => zoomStep(-1) }), D.zoomLabel,
    h("button.ib.s24", { type: "button", "aria-label": "확대", title: "확대", html: ic("plus", 14), onclick: () => zoomStep(1) }),
    h("button.ib.s24", { type: "button", "aria-label": "화면에 맞추기", title: "화면에 맞추기", html: ic("fit", 15), onclick: () => fitView(true) }));
  D.banner = h("div.isle.banner", { role: "status", hidden: true }, h("span.spin", { style: { width: "14px", height: "14px" } }), h("span", "연결이 끊어졌습니다. 다시 연결하는 중"));
  D.plate = h("main.plate", { tabindex: "0", "aria-label": "보드" }, D.grid, D.world, D.banner, D.stampPick, D.tools, zoomp);
  D.plate.addEventListener("pointerdown", onPlateDown);
  D.plate.addEventListener("pointermove", onPlateMove);
  D.plate.addEventListener("pointerup", onPlateUp);
  D.plate.addEventListener("pointercancel", onPlateUp);
  D.plate.addEventListener("wheel", onPlateWheel, { passive: false });
  D.plate.addEventListener("dragover", (e) => { if (canEdit() && e.dataTransfer && Array.from(e.dataTransfer.types).includes("Files")) e.preventDefault(); });
  D.plate.addEventListener("drop", (e) => { if (!e.dataTransfer || !e.dataTransfer.files.length) return; e.preventDefault(); const p = toBoard(e.clientX, e.clientY); addImages(e.dataTransfer.files, p.x, p.y); });
  D.doc = h("main.docv", { hidden: true, "aria-label": "문서 보기" });

  D.work = h("div.dbody");
  D.workc = h("aside.workc", { "aria-label": "작업 카드", hidden: true }, D.work);
  D.filePick = h("input", { type: "file", accept: "image/png,image/jpeg,image/gif,image/webp", multiple: true, hidden: true, "aria-hidden": "true", tabindex: "-1",
    onchange: (e) => { const r = plateRect(), p = toBoard(r.left + r.width / 2 - 160, r.top + r.height / 2 - 140); addImages(e.target.files, p.x, p.y); e.target.value = ""; } });
  D.toasts = h("div.toasts", { style: { top: "52px" }, role: "status", "aria-live": "polite" });
  $("#float").appendChild(D.toasts);
  append(app, [header, D.plate, D.doc, D.workc, buildChat(), D.filePick]);
  new ResizeObserver(() => placePopovers()).observe(D.plate);
  new ResizeObserver(() => placeWork()).observe(D.workc); // its height follows what it shows
}
function setView(v) { U.view = v; U.openPin = null; closeComposer(); dirty("layout", "header", "board"); }
function setTheme(t) {
  U.theme = t === "light" ? "light" : "dark";
  document.documentElement.dataset.theme = U.theme;
  try { localStorage.setItem("bloom.board.theme", U.theme); } catch { /* storage is off */ }
  if (D.app) dirty("header");
}
function toast(text, kind) {
  if (!D.toasts) return;
  for (const old of Array.from(D.toasts.children)) if (old.dataset.text === text) old.remove(); // the same line again takes its place
  const el = h("div.isle.toast" + (kind === "err" ? ".err" : ""), { data: { text } }, h("span.sp", { html: ic(kind === "err" ? "alert" : "check", 15, kind === "err" ? 1.8 : 2.4) }), h("span", text));
  D.toasts.appendChild(el);
  while (D.toasts.children.length > 3) D.toasts.firstChild.remove();
  setTimeout(() => el.remove(), kind === "err" ? 4200 : 2600);
}

function renderAll(f) {
  if (f.has("gate")) renderGate();
  const live = (S.phase === "live" || S.phase === "reconnecting") && !!S.reducer;
  D.app.hidden = !live;
  if (!live) { if (!S.reducer) wipeBoard(); return; }
  if (f.has("layout") || f.has("gate")) renderLayout();
  if (f.has("header") || f.has("chat")) renderHeader();
  if (f.has("tools") || f.has("gate")) renderTools();
  if (f.has("board")) { renderBoard(); renderDoc(); }
  else if (f.has("sel")) renderSelection();
  if (f.has("cursors") || f.has("board")) renderCursors();
  if (f.has("work") || f.has("chat") || f.has("layout") || f.has("sel")) { renderChatWindow(); renderWork(); } // the chat first: the work card keeps clear of it
}
/** Takes every drawn piece of the board out of the page: after a rejection, a revocation or the share ending, nothing
 *  of the board is left behind the gate, in the DOM, as a decrypted file or as a decrypted font in document.fonts. */
let wiped = true;
function wipeBoard() {
  if (wiped) return;
  wiped = true;
  for (const m of Object.values(cache)) { for (const c of m.values()) c.el.remove(); m.clear(); }
  for (const el of [D.links, D.marks, D.msgs, D.work, D.doc, D.pstrip, D.avs]) clear(el);
  if (D.pinPop) { D.pinPop.remove(); D.pinPop = null; }
  closeComposer(); closeMenu(); closeMentions();
  workSig = ""; chatSig = ""; footSig = ""; docSig = "";
  D.title.textContent = ""; D.title.title = ""; document.title = "Bloom 보드";
  uiPrune(null); blobUrl.clear(); dropBlobs(); dropFonts();
}
function renderLayout() {
  D.plate.hidden = U.view !== "board";
  D.doc.hidden = U.view !== "doc";
  D.plate.classList.toggle("nomark", !U.markup);
  D.plate.dataset.tool = U.tool;
  D.banner.hidden = S.phase !== "reconnecting";
  if (U.view === "doc") { docSig = ""; renderDoc(); }
}
function renderHeader() {
  const v = view();
  const title = str(v && v.meta.title) || "제목 없는 보드";
  D.title.textContent = title;
  D.title.title = title;
  document.title = title + " · Bloom 보드";
  const up = S.phase === "live";
  D.e2e.className = "e2e" + (up ? "" : " down");
  D.e2e.title = up ? "보드와 채팅은 참가자의 기기에서만 풀립니다. 서버는 내용을 볼 수 없습니다." : "다시 연결하는 중";
  clear(D.e2e).append(h("span.okc", { html: ic("lock", 12, 2.2) }), up ? "종단간 암호화" : "다시 연결 중");
  D.role.className = "badge" + (S.role === "edit" ? " edit" : "");
  D.role.textContent = S.role === "edit" ? "편집" : "보기";
  D.role.title = S.role === "edit" ? "카드를 만들고 고칠 수 있는 링크" : S.perms.allowViewReview ? "코멘트와 표시를 남길 수 있는 보기 링크" : "보기 전용 링크";
  for (const b of $$("button", D.viewSeg)) b.setAttribute("aria-selected", String(b.dataset.view === U.view));
  const others = S.peers.filter((p) => p.id !== S.clientId);
  clear(D.avs);
  append(D.avs, [h("i.av.host", { title: (S.hostNick || "호스트") + " (호스트)" }, initials(S.hostNick || "호스트")), h("i.av.me", { title: S.nick + " (나)" }, initials(S.nick)),
    others.slice(0, 3).map((p) => h("i.av", { title: `${p.nick} · ${ROLE_LABEL[p.role]}` }, initials(p.nick))), others.length > 3 ? h("i.av.more", { title: others.slice(3).map((p) => p.nick).join(", ") }, "+" + (others.length - 3)) : null]);
  D.markBtn.setAttribute("aria-pressed", String(U.markup));
  D.markBtn.title = U.markup ? "마크업 숨기기" : "마크업 보기";
  clear(D.markBtn).append(icon(U.markup ? "eye" : "eyeoff", 15), "마크업");
  D.themeBtn.title = U.theme === "dark" ? "밝은 화면으로" : "어두운 화면으로";
  D.themeBtn.setAttribute("aria-label", D.themeBtn.title);
  clear(D.themeBtn).append(icon(U.theme === "dark" ? "sun" : "moon", 16));
  const chatOn = U.chatOpen;
  D.chatBtn.setAttribute("aria-pressed", String(chatOn));
  D.chatBtn.title = chatOn ? "채팅 닫기" : "채팅 열기";
  clear(D.chatBtn).append(icon("chat", 15), "채팅", S.unread && !chatOn ? h("i.unread", { title: `새 메시지 ${S.unread}개` }) : "");
}
const TOOL_DEF = dict({
  select: ["select", "선택 (V)"], hand: ["hand", "이동 (H)"], pen: ["pen", "펜 (P)"], eraser: ["eraser", "지우개 (E)"], laser: ["laser", "레이저 포인터 (L)"],
  stamp: ["stamp", "스탬프 (S)"], comment: ["comment", "핀 코멘트 (C)"],
  sticky: ["note", "포스트잇 (N)"], markdown: ["doc", "마크다운 카드 (M)"], image: ["image", "이미지 올리기 (I)"],
});
const TOOL_KEY = dict({ v: "select", h: "hand", p: "pen", e: "eraser", l: "laser", s: "stamp", c: "comment", n: "sticky", m: "markdown", i: "image" });
function renderTools() {
  const live = S.phase === "live";
  if ((["pen", "eraser", "stamp", "comment"].includes(U.tool) && !canReview()) || (U.tool === "laser" && !canCursor()) || (["sticky", "markdown"].includes(U.tool) && !canEdit())) U.tool = "select";
  D.plate.dataset.tool = U.tool;
  const btn = (t) => h("button.tool", { type: "button", data: { tool: t }, "aria-pressed": String(U.tool === t), "aria-label": TOOL_DEF[t][1], title: TOOL_DEF[t][1], html: ic(TOOL_DEF[t][0], 18), onclick: () => setTool(t) });
  clear(D.tools);
  append(D.tools, [btn("select"), btn("hand")]);
  // the marks a link may make, then the laser any link that shows its pointer may use (Bloom's own order: pen, eraser, laser, stamp, comment)
  const marks = live && canReview() ? [btn("pen"), btn("eraser")] : [], laser = live && canCursor() ? [btn("laser")] : [], review = live && canReview() ? [btn("stamp"), btn("comment")] : [];
  if (marks.length + laser.length + review.length) append(D.tools, [h("span.vr"), ...marks, ...laser, ...review]);
  if (live && canEdit()) append(D.tools, [h("span.vr"), btn("sticky"), btn("markdown"), btn("image")]);
  if (!canReview() && !canEdit()) append(D.tools, [h("span.vr"), h("span.lock", { title: "이 링크로는 보드를 볼 수만 있습니다", html: ic("lock", 13, 2) }, "보기 전용")]);
  if (live) append(D.tools, [h("span.vr"), D.chatBtn]); // the chat window's toggle, last (renderHeader keeps its look)
  D.stampPick.hidden = U.tool !== "stamp";
  if (!D.stampPick.hidden) {
    clear(D.stampPick);
    for (const k of Object.keys(STAMPS)) { const { svg, w } = stampSvg(k); svg.style.width = w * 0.78 + "px"; svg.style.height = "25px"; D.stampPick.appendChild(h("button", { type: "button", "aria-pressed": String(U.stampKind === k), "aria-label": (STAMPS[k].name || STAMPS[k].text) + " 스탬프", onclick: () => { U.stampKind = k; dirty("tools"); } }, svg)); }
  }
}

/* ---- the gate ---- */
let gateSig = "";
const ENDINGS = dict({
  rejected: ["bad", "x", "참가 요청이 거절되었습니다", "호스트가 이번 요청을 받지 않았습니다. 다시 요청할 수 있습니다.", "다시 요청"],
  "pin-locked": ["bad", "lock", "PIN 입력 횟수를 초과했습니다", "이 링크의 PIN 입력이 잠겼습니다. 호스트에게 새 초대 링크를 요청하십시오.", null],
  revoked: ["bad", "users", "호스트가 참가를 종료했습니다", "이 보드에서 내보내졌습니다. 다시 보려면 호스트의 승인이 필요합니다.", "다시 요청"],
  "share-stopped": ["", "lock", "공유가 종료되었습니다", "호스트가 보드 공유를 중지했습니다. 공유가 다시 시작되면 새 링크로 참가할 수 있습니다.", null],
  "room-full": ["", "users", "참가 인원이 가득 찼습니다", "잠시 뒤에 다시 시도하십시오.", "다시 시도"],
  unreachable: ["bad", "alert", "보드에 연결할 수 없습니다", "링크가 만료되었거나 공유가 중지되었을 수 있습니다. 호스트의 Bloom이 켜져 있는지 확인하십시오.", "다시 시도"],
  snapshot: ["bad", "alert", "보드를 열 수 없습니다", "호스트가 보드 내용을 보내지 못했습니다. 잠시 뒤에 다시 시도하십시오.", "다시 시도"],
  key: ["bad", "lock", "암호화 키가 맞지 않습니다", "이 주소의 키로는 보드를 풀 수 없습니다. 받은 초대 링크 전체를 다시 여십시오.", null],
  closed: ["", "alert", "연결이 종료되었습니다", "호스트가 연결을 닫았습니다. 다시 참가를 요청할 수 있습니다.", "다시 요청"],
  badlink: ["bad", "link", "올바르지 않은 초대 링크입니다", "주소가 잘렸거나 바뀌었습니다. 받은 초대 링크 전체를 다시 여십시오.", null],
  unsupported: ["bad", "alert", "이 브라우저에서는 열 수 없습니다", "암호화 기능을 쓸 수 없는 환경입니다. 최신 브라우저에서 https 주소로 여십시오.", null],
});
const gateMeta = () => h("div.meta", h("span.okc", { html: ic("shield", 13, 1.9) }), h("span", "종단간 암호화. 키는 이 브라우저 밖으로 나가지 않습니다"));
function renderGate() {
  const gate = $("#gate");
  const live = (S.phase === "live" || S.phase === "reconnecting") && !!S.reducer;
  const sig = live ? "live" : S.phase + "|" + (S.endReason || "") + "|" + S.pinError;
  if (sig === gateSig) return;
  gateSig = sig;
  clear(gate);
  if (live || S.phase === "boot") return;
  let card;
  if (S.phase === "join") {
    const input = h("input.inp", { id: "nick", type: "text", maxlength: 32, autocomplete: "nickname", placeholder: "다른 참가자에게 보일 이름" });
    try { input.value = sessionStorage.getItem("bloom.board.nick") || ""; } catch { /* storage is off */ }
    const err = h("div.err", { role: "alert" });
    const join = (e) => {
      e.preventDefault();
      const nick = input.value.replace(/\s+/g, " ").trim();
      if (!nick) { err.textContent = "닉네임을 입력하십시오."; return input.focus(); }
      S.nick = Array.from(nick).slice(0, 32).join("");
      try { sessionStorage.setItem("bloom.board.nick", S.nick); } catch { /* storage is off */ }
      S.retry = 0; S.everLive = false;
      connect();
    };
    card = h("form.gcard", { onsubmit: join, novalidate: true }, h("div.mark", { html: ic("lock", 22, 1.8) }), h("h1", "Bloom 보드 참가"),
      h("p", "초대받은 보드에 참가합니다. 닉네임을 정하면 호스트에게 참가 요청이 전달됩니다."),
      h("label", { for: "nick" }, "닉네임"), input, err, h("div.acts", h("button.btn.pri.lg", { type: "submit" }, "참가 요청")), gateMeta());
    requestAnimationFrame(() => input.focus());
  } else if (S.phase === "pin") {
    const input = h("input.inp.pin", { id: "pin", type: "password", inputmode: "numeric", pattern: "[0-9]*", maxlength: 6, autocomplete: "one-time-code", "aria-describedby": "pinerr" });
    const err = h("div.err", { id: "pinerr", role: "alert" }, S.pinError);
    const go = (e) => {
      e.preventDefault();
      if (!/^\d{4,6}$/.test(input.value)) { err.textContent = "PIN은 숫자 4–6자리입니다."; return input.focus(); }
      err.textContent = ""; sendPin(input.value); input.value = ""; input.disabled = true; setTimeout(() => { input.disabled = false; if (S.phase === "pin") input.focus(); }, 500);
    };
    input.addEventListener("input", () => { input.value = input.value.replace(/\D/g, ""); });
    card = h("form.gcard", { onsubmit: go, novalidate: true }, h("div.mark", { html: ic("lock", 22, 1.8) }), h("h1", "PIN 입력"),
      h("p", "이 보드는 PIN으로 보호됩니다. 호스트에게 받은 숫자 4–6자리를 입력하십시오."), h("label", { for: "pin" }, "PIN"), input, err,
      h("div.acts", h("button.btn.ghost.lg", { type: "button", onclick: backToJoin }, "취소"), h("button.btn.pri.lg", { type: "submit" }, "확인")), gateMeta());
    requestAnimationFrame(() => input.focus());
  } else if (S.phase === "waiting" || S.phase === "connecting" || S.phase === "opening" || S.phase === "reconnecting") {
    const waiting = S.phase === "waiting";
    card = h("div.gcard", { role: "status", "aria-live": "polite" }, h("div.mark" + (S.phase === "opening" ? ".ok" : ""), { html: ic(waiting ? "users" : S.phase === "opening" ? "check" : "link", 22, 1.8) }),
      h("h1", waiting ? "호스트 승인을 기다리는 중입니다" : S.phase === "opening" ? "보드를 여는 중입니다" : S.phase === "reconnecting" ? "다시 연결하는 중입니다" : "보드에 연결하는 중입니다"),
      h("p", waiting ? "호스트가 승인하면 보드가 바로 열립니다. 승인 전에는 보드 내용이 이 기기로 전달되지 않습니다." : S.phase === "opening" ? "암호화된 보드를 이 브라우저에서 풀고 있습니다." : "잠시만 기다리십시오."),
      h("div.who", h("span.spin"), h("i.av.xs.me", initials(S.nick)), h("span.cut.grow", S.nick), h("span", { style: { color: "var(--faint)", fontSize: "11.5px" } }, waiting ? "승인 대기" : "연결 중")),
      h("div.acts", h("button.btn.ghost.lg", { type: "button", onclick: backToJoin }, "취소")), gateMeta());
  } else if (S.phase === "ended" && S.endReason === "nokey") card = keyCard();
  else {
    const e = ENDINGS[S.endReason] || ENDINGS.closed;
    card = h("div.gcard", { role: "alert" }, h("div.mark" + (e[0] ? "." + e[0] : ""), { html: ic(e[1], 22, 1.8) }), h("h1", e[2]), h("p", e[3]),
      e[4] ? h("div.acts", h("button.btn.pri.lg", { type: "button", onclick: () => { S.retry = 0; S.everLive = false; if (S.nick) connect(); else setPhase("join"); } }, e[4])) : null, gateMeta());
  }
  gate.appendChild(card);
}
function backToJoin() { leave(); S.pin = null; setPhase("join"); }
function keyCard() {
  const input = h("input.inp", { id: "link", type: "password", autocomplete: "off", spellcheck: "false", placeholder: "초대 링크 붙여넣기" });
  const err = h("div.err", { role: "alert" });
  const go = async (e) => {
    e.preventDefault();
    const text = input.value.trim(), at = text.indexOf("#k=");
    const raw = at < 0 ? null : decodeKey(text.slice(at + 3));
    const path = /\/b\/([A-Za-z0-9_-]{1,64})(?:[?#]|$)/.exec(text);
    input.value = "";
    if (!raw || (path && path[1] !== S.boardId)) { err.textContent = raw ? "다른 보드의 초대 링크입니다." : "키가 들어 있는 초대 링크가 아닙니다."; return; }
    S.key = await importBoardKey(raw); raw.fill(0);
    setPhase("join");
  };
  return h("form.gcard", { onsubmit: go, novalidate: true }, h("div.mark", { html: ic("lock", 22, 1.8) }), h("h1", "암호화 키가 없는 주소입니다"),
    h("p", "보드를 푸는 키는 초대 링크의 # 뒤에만 들어 있고, 이 페이지는 키를 주소에 남기지 않습니다. 받은 초대 링크 전체를 다시 열거나 아래에 붙여 넣으십시오."),
    h("label", { for: "link" }, "초대 링크"), input, err, h("div.acts", h("button.btn.pri.lg", { type: "submit" }, "계속")), gateMeta());
}

/* ---- once the board is in ---- */
function onLive(first) {
  wiped = false;
  U.sel = null; U.openPin = null; closeComposer();
  for (const m of Object.values(cache)) { for (const c of m.values()) c.el.remove(); m.clear(); }
  workSig = ""; chatSig = ""; footSig = ""; docSig = "";
  S.snapSeq = (S.snapSeq || 0) + 1;
  if (first) U.tool = "select";
  dirty("gate", "layout", "header", "tools", "board", "work", "chat");
  if (first) requestAnimationFrame(() => requestAnimationFrame(() => fitView(false)));
  else requestAnimationFrame(() => applyView(false));
}

addEventListener("keydown", (e) => {
  if (S.phase !== "live" || U.view !== "board") return;
  const typing = e.target instanceof Element && e.target.closest("input, textarea, [contenteditable], [data-oui]");
  if (e.key === "Escape") { closeMenu(); if (typing) return; closeComposer(); U.openPin = null; if (U.tool !== "select") setTool("select"); else if (U.sel) { U.sel = null; dirty("sel", "work"); } return dirty("board"); }
  if (typing) return;
  if (e.key === " " && !e.repeat && !(e.target instanceof Element && e.target.closest("button, a"))) { U.space = true; D.plate.classList.add("space"); e.preventDefault(); return; }
  if (e.ctrlKey || e.metaKey) {
    if (e.key === "0") { e.preventDefault(); const r = plateRect(); zoomAt(r.left + r.width / 2, r.top + r.height / 2, 1, true); }
    else if (e.key === "=" || e.key === "+") { e.preventDefault(); zoomStep(1); }
    else if (e.key === "-") { e.preventDefault(); zoomStep(-1); }
    return;
  }
  if (e.altKey) return;
  if (e.key === "Delete" || e.key === "Backspace") { if (U.sel && canEdit()) { e.preventDefault(); deleteSelected(); } return; }
  if (e.shiftKey && e.key === "!") return fitView(true);
  const tool = TOOL_KEY[e.key.toLowerCase()];
  if (tool && !e.shiftKey) { e.preventDefault(); setTool(tool); }
});
addEventListener("keyup", (e) => { if (e.key === " ") { U.space = false; if (D.plate) D.plate.classList.remove("space"); } });
addEventListener("blur", () => { U.space = false; if (D.plate) D.plate.classList.remove("space"); });
addEventListener("paste", (e) => {
  if (!canEdit() || U.view !== "board" || (e.target instanceof Element && e.target.closest("input, textarea"))) return;
  const files = Array.from((e.clipboardData && e.clipboardData.files) || []).filter((f) => f.type.startsWith("image/"));
  if (!files.length) return;
  e.preventDefault();
  const r = plateRect(), p = toBoard(r.left + r.width / 2 - 160, r.top + r.height / 2 - 140);
  addImages(files, p.x, p.y);
});

async function boot() {
  let theme = null;
  try { theme = localStorage.getItem("bloom.board.theme"); } catch { /* storage is off */ }
  setTheme(theme || (matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark"));
  buildApp();
  // The key travels only in the fragment, which no request carries. It is read once, taken out of the address bar
  // and the session history entry, and from here on exists only as a non-extractable CryptoKey in this page.
  const fragment = location.hash;
  if (fragment) history.replaceState(null, "", location.pathname + location.search);
  const path = /^\/b\/([A-Za-z0-9_-]{1,64})$/.exec(location.pathname);
  const token = new URLSearchParams(location.search).get("t") || "";
  if (!(window.isSecureContext && crypto && crypto.subtle)) return setPhase("ended", "unsupported");
  if (!path || !/^[A-Za-z0-9_-]{16,128}$/.test(token)) return setPhase("ended", "badlink");
  S.boardId = path[1];
  S.token = token;
  const raw = fragment.startsWith("#k=") ? decodeKey(fragment.slice(3)) : null;
  if (!raw) return setPhase("ended", fragment ? "badlink" : "nokey");
  S.key = await importBoardKey(raw);
  raw.fill(0);
  setPhase("join");
}
boot();
