// The session: the join flow against BoardHostServer (`/ws?t=&nick=`, waiting room, PIN, approval), the sealed frames
// both ways, and the board's files as sealed chunks (`/blob/<sha256>/<i>?t=&cid=` with the X-Bloom-Ticket header).
const S = {
  boardId: "", token: "", key: null, nick: "", pin: null,
  phase: "boot",            // boot | join | connecting | pin | waiting | opening | live | reconnecting | ended
  endReason: null, ws: null, everLive: false, pinTries: 0, pinError: "", retry: 0, retryTimer: 0, pingTimer: 0,
  clientId: "", role: "view", ticket: "",
  perms: { allowViewReview: false, allowViewCursor: false, allowViewChat: true },
  peers: [], reducer: null, chat: [], chatIds: new Set(), assets: new Map(),
  leases: new Map(), cursors: new Map(), hostNick: "", unread: 0,
  mine: new Set(),          // the strokes and stamps this connection drew: what a view link's eraser may take
};
const PIN_MAX_TRIES = 5;
const view = () => (S.reducer ? S.reducer.view() : null);
const canEdit = () => S.phase === "live" && S.role === "edit";
const canReview = () => S.phase === "live" && (S.role === "edit" || S.perms.allowViewReview);
const canChat = () => S.phase === "live" && (S.role === "edit" || S.perms.allowViewChat);
const canCursor = () => S.phase === "live" && (S.role === "edit" || S.perms.allowViewCursor);

const flags = new Set();
let frameQueued = false;
/** Marks parts of the screen stale; they are drawn once in the next frame (see 90-app.js). */
function dirty(...what) {
  for (const w of what) flags.add(w);
  if (frameQueued) return;
  frameQueued = true;
  requestAnimationFrame(() => { frameQueued = false; const f = new Set(flags); flags.clear(); renderAll(f); });
}
function setPhase(phase, reason) {
  S.phase = phase;
  if (reason !== undefined) S.endReason = reason;
  dirty("gate", "header", "tools", "work", "chat", "board");
}

function wsUrl() {
  return (location.protocol === "https:" ? "wss://" : "ws://") + location.host + "/ws?t=" + encodeURIComponent(S.token) + "&nick=" + encodeURIComponent(S.nick);
}
function connect() {
  clearTimeout(S.retryTimer);
  closeSocket();
  if (S.phase !== "reconnecting") setPhase("connecting");
  let ws;
  try { ws = new WebSocket(wsUrl()); } catch { return lost(null, true); }
  S.ws = ws;
  S.pinTries = 0; S.pinAuto = false; // the host counts PIN tries per connection
  let opened = false, inbound = Promise.resolve();
  ws.onopen = () => { opened = true; };
  ws.onmessage = (ev) => {
    if (ws !== S.ws || typeof ev.data !== "string") return;
    let frame;
    try { frame = JSON.parse(ev.data); } catch { return; }
    if (!frame || typeof frame.type !== "string") return;
    if (frame.type === "rejected") return void onFrame(frame); // at once: the socket closes right after it
    inbound = inbound.then(() => (ws === S.ws ? onFrame(frame) : null)).catch(() => {}); // sealed frames are opened in order
  };
  ws.onclose = (ev) => { if (ws === S.ws) lost(ev, !opened); };
  ws.onerror = () => {};
  clearInterval(S.pingTimer);
  S.pingTimer = setInterval(() => { if (S.ws && S.ws.readyState === 1) S.ws.send('{"type":"ping"}'); }, 25000); // the host drops a silent socket after 90 s
}
function closeSocket() {
  clearInterval(S.pingTimer);
  const ws = S.ws;
  S.ws = null;
  if (ws) { ws.onclose = ws.onmessage = ws.onopen = null; try { ws.close(); } catch { /* closed already */ } }
}
function lost(ev, neverOpened) {
  S.ws = null;
  clearInterval(S.pingTimer);
  if (S.phase === "ended" || S.phase === "join") return;
  if (ev && ev.reason === "room-full") return setPhase("ended", "room-full");
  if (S.phase === "pin" && S.pinTries >= PIN_MAX_TRIES) return setPhase("ended", "pin-locked");
  if (neverOpened && !S.everLive && S.retry >= 1) return setPhase("ended", "unreachable");
  if (S.retry >= 8) return setPhase("ended", "unreachable");
  const wait = Math.min(15000, 600 * 2 ** S.retry++);
  if (S.everLive || S.phase === "reconnecting") setPhase("reconnecting"); else setPhase("connecting");
  S.retryTimer = setTimeout(connect, wait);
}
function leave() {
  clearTimeout(S.retryTimer);
  closeSocket();
  S.retry = 0;
}
function sendPin(pin) {
  if (!S.ws || S.ws.readyState !== 1) return;
  S.pin = pin; S.pinTries++; S.pinError = "";
  S.ws.send(JSON.stringify({ type: "hello", pin }));
}

async function onFrame(f) {
  switch (f.type) {
    case "waiting":
      S.retry = 0;
      if (f.pinRequired && S.pin && S.everLive && !S.pinAuto) { S.pinAuto = true; sendPin(S.pin); } // a reconnect: the PIN typed before, once
      else if (f.pinRequired) { S.pinError = ""; setPhase("pin"); }
      else setPhase("waiting");
      return;
    case "approved":
      if (str(f.clientId) !== S.clientId) S.mine.clear(); // the host knows a mark's author by the connection's id
      S.clientId = str(f.clientId); S.role = f.role === "edit" ? "edit" : "view"; S.ticket = str(f.blobTicket);
      S.retry = 0;
      if (S.phase !== "live") setPhase("opening");
      return;
    case "rejected": {
      const reason = str(f.reason, "rejected");
      const end = reason === "revoked" || reason === "share-stopped" ? reason
        : reason === "pin-locked" || ((S.phase === "pin") && S.pinTries >= PIN_MAX_TRIES) ? "pin-locked" : reason === "rejected" ? "rejected" : "closed";
      closeSocket();
      S.reducer = null; S.chat = []; S.chatIds.clear(); S.peers = []; S.cursors.clear(); S.leases.clear(); // nothing of the board stays on screen
      setPhase("ended", end);
      return;
    }
    case "hello":
      if (Array.isArray(f.peers)) {
        S.peers = f.peers.filter((p) => p && str(p.id)).map((p) => ({ id: p.id, nick: cleanText(p.nick, 32).trim() || "Guest", role: p.role === "edit" ? "edit" : "view" }));
        for (const id of Array.from(S.cursors.keys())) if (!S.peers.some((p) => p.id === id)) S.cursors.delete(id);
        dirty("header", "chat", "cursors");
      }
      return;
    case "error": return onError(str(f.reason), str(f.channel));
    case "ciphertext": return onSealed(f);
    default: return; // ping
  }
}
function onError(reason, channel) {
  if (reason === "pin-wrong" || reason === "pin-required") {
    S.pin = null;
    S.pinError = reason === "pin-wrong" ? `PIN이 맞지 않습니다. 남은 시도 ${Math.max(0, PIN_MAX_TRIES - S.pinTries)}회` : "";
    return setPhase("pin");
  }
  if (reason === "pin-locked") { closeSocket(); return setPhase("ended", "pin-locked"); }
  if (reason === "snapshot-unavailable") { closeSocket(); return setPhase("ended", "snapshot"); }
  if (reason === "forbidden") return toast("이 링크의 권한으로는 보낼 수 없습니다", "err");
  if (reason === "refused") return toast(channel === "chat" ? "메시지를 호스트가 받지 않았습니다" : "변경을 호스트가 받지 않았습니다", "err");
  if (reason === "not-approved") return toast("호스트 승인 전에는 보낼 수 없습니다", "err");
}

async function onSealed(f) {
  const ws = S.ws, channel = str(f.channel), from = str(f.from), data = str(f.data);
  if (!channel || !data || !S.key) return;
  let plain;
  try {
    const aad = channel === "snapshot" ? aadOf(S.boardId, "snapshot") : aadOf(S.boardId, channel, from);
    plain = utf8Strict.decode(await open(S.key, b64ToBytes(data), aad));
  } catch {
    if (ws === S.ws && channel === "snapshot") { closeSocket(); setPhase("ended", "key"); }
    return; // not sealed for this board, this channel and this sender: dropped
  }
  if (ws !== S.ws) return; // left, rejected or reconnected while opening the frame
  let body;
  try { body = parseWire(plain); } catch { return; }
  const fromHost = from === "host";
  if (channel === "snapshot") { if (fromHost) takeSnapshot(body); return; }
  if (S.phase !== "live" || !S.reducer) return;
  if (channel === "op" || channel === "review") {
    const ops = Array.isArray(body) ? body : [body];
    let changed = false;
    for (const op of ops) {
      if (!op || typeof op !== "object") continue;
      if (!fromHost && (op.actorId !== from || Array.isArray(body))) continue;       // a guest sends one op, as itself
      if (channel === "review" && !REVIEW_KINDS.has(op.kind) && !fromHost) continue;
      hlc.receive(op.hlc);
      if (S.reducer.apply(op)) changed = true;
    }
    if (changed) dirty("board", "work", "chat");
  } else if (channel === "chat") {
    if (!body || typeof body !== "object" || (!fromHost && body.authorId !== from)) return;
    addChat(body, fromHost ? "host" : from, true);
  } else if (channel === "lease") {
    const lease = isObj(body.lease) ? body.lease : null;
    if (!str(body.itemId) || !lease || (!fromHost && lease.actorId !== from)) return;
    S.leases.set(body.itemId, { actorId: str(lease.actorId), nick: peerNick(from) || cleanText(lease.nickname, 32), until: Math.min(num(lease.leaseUntilUtcMs), Date.now() + LEASE_MAX_MS) });
    dirty("board", "work");
  } else if (channel === "cursor") {
    if (from === S.clientId || !Number.isFinite(body.x) || !Number.isFinite(body.y)) return;
    S.cursors.set(from, { x: body.x, y: body.y, at: Date.now() });
    if (Number.isInteger(body.laser) && body.laser >= 0) addLaser(from, body.laser, body.x, body.y);
    dirty("cursors");
  }
}
const peerNick = (id) => (id === "host" ? S.hostNick || "호스트" : (S.peers.find((p) => p.id === id) || {}).nick || "");
// What a frame from the relay may claim at most, whatever its sender wrote (the host checks the same; this page does not
// lean on that): a lease holds a card for a minute, and a message is dated within five minutes of its arrival.
const LEASE_MAX_MS = 60000, CHAT_SKEW_MS = 300000, CHAT_MAX_CHARS = 4000;
/** Text a participant wrote, safe to show: no control characters but the line break, and none of the marks that
    turn the reading direction round (so a line cannot be made to read as something else), cut to `max` characters. */
function cleanText(text, max) {
  return str(text).replace(/\r\n?/g, "\n").replace(/\t/g, " ").replace(/[\u0000-\u0009\u000B-\u001F\u007F-\u009F\u200E\u200F\u202A-\u202E\u2066-\u2069]/g, "").slice(0, max);
}

function takeSnapshot(snap) {
  if (!snap || !isObj(snap.board) || !isObj(snap.board.meta)) { closeSocket(); return setPhase("ended", "snapshot"); }
  if (str(snap.board.meta.id) && snap.board.meta.id !== S.boardId) { closeSocket(); return setPhase("ended", "snapshot"); }
  if (!str(snap.board.meta.id)) snap.board.meta.id = S.boardId;
  S.reducer = new Reducer(snap.board);
  hlc.receive(S.reducer.maxHlc);
  const p = isObj(snap.permissions) ? snap.permissions : {};
  S.perms = { allowViewReview: !!p.allowViewReview, allowViewCursor: !!p.allowViewCursor, allowViewChat: p.allowViewChat !== false };
  S.assets = new Map();
  for (const a of Array.isArray(snap.assets) ? snap.assets : []) if (a && isSha256(a.sha256)) S.assets.set(a.sha256, { extension: str(a.extension), length: num(a.length), chunks: num(a.chunks, 1) });
  S.chat = []; S.chatIds.clear(); S.unread = 0;
  for (const m of Array.isArray(snap.chat) ? snap.chat : []) addChat(m, null, false, false);
  S.leases.clear(); S.cursors.clear();
  const first = !S.everLive;
  S.everLive = true; S.retry = 0;
  setPhase("live");
  onLive(first);
}
/** Keeps one chat message. `sender` is the relay's `from` (null for the snapshot's history, which the host cleaned,
    and for this page's own line); `local` is true only for the line this page just sent. Whose message it is comes
    from those two, never from anything the message says about itself. */
function addChat(m, sender, fresh, local) {
  if (!m || !str(m.id) || S.chatIds.has(m.id)) return;
  const text = cleanText(m.text, CHAT_MAX_CHARS);
  if (!text.trim()) return;
  let role = m.role === "host" || m.role === "edit" || m.role === "view" ? m.role : "view";
  let nick = cleanText(m.authorNick, 32).trim() || "Guest", authorId = str(m.authorId);
  const now = Date.now();
  const createdAt = sender ? clamp(num(m.createdAt, now), now - CHAT_SKEW_MS, now + CHAT_SKEW_MS) : num(m.createdAt, now);
  if (sender === "host") { role = "host"; S.hostNick = nick; }
  else if (sender) { const p = S.peers.find((x) => x.id === sender); role = p ? p.role : role === "host" ? "view" : role; nick = p ? p.nick : nick; authorId = sender; }
  else if (role === "host") S.hostNick = nick;
  S.chatIds.add(m.id);
  S.chat.push({ id: m.id, authorId, nick, role, text, mentionItemId: str(m.mentionItemId) || null, createdAt, mine: local === true || (!sender && !!S.clientId && authorId === S.clientId) });
  if (S.chat.length > 2000) { const drop = S.chat.splice(0, S.chat.length - 2000); for (const d of drop) S.chatIds.delete(d.id); }
  if (fresh && !chatVisible()) S.unread++;
  dirty("chat", "header");
  if (fresh && sender && sender !== S.clientId && !chatVisible()) chatArrived(nick, text);
}

/* outbound */
let outbound = Promise.resolve();
/** Seals `plain` (a JSON string) for `channel` as this participant and sends it; resolves false when it could not go. */
function sendSealed(channel, plain) {
  const ws = S.ws, key = S.key, aad = aadOf(S.boardId, channel, S.clientId);
  if (!ws || ws.readyState !== 1 || S.phase !== "live") return Promise.resolve(false);
  const job = outbound.then(async () => {
    const envelope = await seal(key, utf8.encode(plain), aad);
    if (ws !== S.ws || ws.readyState !== 1) return false;
    ws.send(JSON.stringify({ type: "ciphertext", channel, data: bytesToB64(envelope) }));
    return true;
  });
  outbound = job.catch(() => false);
  return outbound;
}
function makeOp(kind, targetId, field, value, batchId) {
  return { opId: newId(), hlc: hlc.next(), actorId: S.clientId, batchId: batchId || null, targetId, kind, field: field == null ? null : field, value };
}
/** Applies this participant's ops here and sends each on `channel` ("op": edit links; "review": marks). */
function commit(channel, ops) {
  const allowed = channel === "op" ? canEdit() : channel === "review" ? canReview() : false;
  if (!allowed || !S.reducer) return false;
  if (channel === "review" && ops.some((o) => !REVIEW_KINDS.has(o.kind))) return false;
  for (const op of ops) { S.reducer.apply(op); sendSealed(channel, opJson(op)); }
  dirty("board", "work", "chat");
  return true;
}
function sendChat(text, mentionItemId) {
  text = cleanText(text, CHAT_MAX_CHARS).trim();
  if (!text || !canChat()) return false;
  const m = { id: newId(), authorId: S.clientId, authorNick: S.nick, role: S.role, text, mentionItemId: mentionItemId || null, createdAt: Date.now() };
  const wire = { id: m.id, authorId: m.authorId, authorNick: m.authorNick, role: m.role, text: m.text, createdAt: m.createdAt };
  if (m.mentionItemId) wire.mentionItemId = m.mentionItemId;
  sendSealed("chat", JSON.stringify(wire));
  addChat(m, null, false, true);
  return true;
}
let cursorAt = 0, cursorTimer = 0, cursorNext = null;
/** This participant's pointer, about 11 times a second; while its laser is down (`laser`: the press number) 25 times,
    so the others' trail has the points to follow it (the host takes 30 a second at most). */
function sendCursor(x, y, laser) {
  if (!canCursor()) return;
  cursorNext = { x: Math.round(x * 10) / 10, y: Math.round(y * 10) / 10 };
  if (laser != null) cursorNext.laser = laser;
  if (cursorTimer) return;
  const wait = Math.max(0, (laser != null ? 40 : 90) - (Date.now() - cursorAt));
  cursorTimer = setTimeout(() => { cursorTimer = 0; cursorAt = Date.now(); if (cursorNext && canCursor()) sendSealed("cursor", JSON.stringify(cursorNext)); }, wait);
}
function sendLease(itemId, untilMs) {
  if (!canEdit()) return;
  sendSealed("lease", JSON.stringify({ itemId, lease: { actorId: S.clientId, nickname: S.nick, leaseUntilUtcMs: untilMs } }));
}

/* files */
// The type a decrypted file's blob: URL is given. Of pictures only the ones made of pixels get a picture type: an SVG
// can carry script, so it (like any file this table does not name) is plain bytes, which a tab opened on its blob:
// URL downloads and never runs.
const MIME = dict({ png: "image/png", jpg: "image/jpeg", jpeg: "image/jpeg", gif: "image/gif", webp: "image/webp", bmp: "image/bmp", avif: "image/avif",
  otf: "font/otf", ttf: "font/ttf", woff: "font/woff", woff2: "font/woff2", pdf: "application/pdf" });
const blobType = (extension) => MIME[str(extension).toLowerCase().replace(/^\./, "")] || "application/octet-stream";
const blobs = new Map();   // sha256 → Promise<{ url, bytes }>
const objectUrls = new Set();
let blobSlots = 3;
const blobWaiters = [];
async function withBlobSlot(fn) {
  if (blobSlots <= 0) await new Promise((r) => blobWaiters.push(r)); else blobSlots--;
  try { return await fn(); } finally { const next = blobWaiters.shift(); if (next) next(); else blobSlots++; }
}
const blobPath = (sha, i) => `/blob/${sha}/${i}?t=${encodeURIComponent(S.token)}&cid=${encodeURIComponent(S.clientId)}`;
/** The file `sha256` from its sealed chunks, checked against its name; cached for the page's life. */
function loadBlob(sha, extension) {
  if (!isSha256(sha)) return Promise.reject(new Error("not a blob name"));
  let p = blobs.get(sha);
  if (p) return p;
  p = withBlobSlot(async () => {
    const known = S.assets.get(sha);
    const parts = [];
    for (let i = 0; i < MAX_CHUNKS; i++) {
      const res = await fetch(blobPath(sha, i), { headers: { "X-Bloom-Ticket": S.ticket }, cache: "no-store", credentials: "omit", referrerPolicy: "no-referrer" });
      if (res.status === 404 && i > 0) break;
      if (!res.ok) throw new Error("chunk " + i + ": " + res.status);
      const plain = await open(S.key, new Uint8Array(await res.arrayBuffer()), aadBlob(S.boardId, sha, i));
      parts.push(plain);
      if (plain.length < CHUNK_SIZE || (known && i + 1 >= known.chunks)) break;
    }
    const bytes = new Uint8Array(parts.reduce((n, c) => n + c.length, 0));
    let at = 0;
    for (const c of parts) { bytes.set(c, at); at += c.length; }
    if ((await sha256Hex(bytes)) !== sha) throw new Error("the file is not the one its name says");
    const ext = (str(extension) || (known && known.extension) || "").toLowerCase();
    const url = URL.createObjectURL(new Blob([bytes], { type: blobType(ext) }));
    objectUrls.add(url);
    return { url, bytes };
  });
  blobs.set(sha, p);
  p.catch(() => { if (blobs.get(sha) === p) blobs.delete(sha); }); // a later try may work (after a reconnect)
  return p;
}
function dropBlobs() { for (const u of objectUrls) URL.revokeObjectURL(u); objectUrls.clear(); blobs.clear(); }
addEventListener("pagehide", dropBlobs);

function sniffImage(b) {
  if (b.length >= 8 && b[0] === 0x89 && b[1] === 0x50 && b[2] === 0x4e && b[3] === 0x47) return "png";
  if (b.length >= 3 && b[0] === 0xff && b[1] === 0xd8 && b[2] === 0xff) return "jpg";
  if (b.length >= 6 && b[0] === 0x47 && b[1] === 0x49 && b[2] === 0x46 && b[3] === 0x38) return "gif";
  if (b.length >= 12 && b[0] === 0x52 && b[1] === 0x49 && b[2] === 0x46 && b[3] === 0x46 && b[8] === 0x57 && b[9] === 0x45 && b[10] === 0x42 && b[11] === 0x50) return "webp";
  return null;
}
/** Seals `bytes` chunk by chunk and uploads them (edit links); resolves to the file's SHA-256. */
async function uploadBlob(bytes, extension) {
  const sha = await sha256Hex(bytes);
  const count = Math.floor(bytes.length / CHUNK_SIZE) + 1; // a file of an exact multiple ends with an empty chunk
  for (let i = 0; i < count; i++) {
    const envelope = await seal(S.key, bytes.subarray(i * CHUNK_SIZE, Math.min(bytes.length, (i + 1) * CHUNK_SIZE)), aadBlob(S.boardId, sha, i));
    const res = await fetch(blobPath(sha, i), { method: "PUT", headers: { "X-Bloom-Ticket": S.ticket, "Content-Type": "application/octet-stream" }, body: envelope, cache: "no-store", credentials: "omit", referrerPolicy: "no-referrer" });
    if (res.status !== 204 && res.status !== 200) throw new Error("upload " + res.status);
  }
  if (!blobs.has(sha)) {
    const url = URL.createObjectURL(new Blob([bytes], { type: blobType(extension) }));
    objectUrls.add(url);
    blobs.set(sha, Promise.resolve({ url, bytes }));
  }
  return sha;
}
