// What verify_viewer.mjs stands on: the share's crypto written a second time with Node's `crypto` (so the page's
// WebCrypto is checked against an independent implementation of BoardCrypto.cs's byte layout), a mock of
// BoardHostServer's wire (HTTP page under its CSP with a nonce per response, waiting room, PIN, sealed relay, chunked blobs), and PNG / BMP
// helpers for the test images and the screenshot checks.
import { createCipheriv, createDecipheriv, createHash, randomBytes } from "node:crypto";
import { createServer } from "node:http";
import { deflateSync, inflateSync, crc32 } from "node:zlib";
import { createRequire } from "node:module";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import vm from "node:vm";

// The two packages this needs (puppeteer-core, ws) are not dependencies of the repository. They are taken from the
// folder BLOOM_VERIFY_MODULES names, from a normal install next to this file, or from the global npm folder (also
// inside a globally installed tool that carries both).
const require = createRequire(import.meta.url);
function need(name) {
  const roots = [process.env.BLOOM_VERIFY_MODULES, "", process.env.APPDATA && join(process.env.APPDATA, "npm", "node_modules")].filter((r) => r != null);
  for (const root of roots) {
    const spots = root === "" ? [name] : [join(root, name)];
    if (root && existsSync(root)) for (const d of readdirSync(root)) spots.push(join(root, d, "node_modules", name));
    for (const s of spots) { try { return require(s); } catch (e) { if (e.code !== "MODULE_NOT_FOUND") throw e; } }
  }
  throw new Error(`verify: the package "${name}" was not found. Install it (npm i -D ${name}) or set BLOOM_VERIFY_MODULES to a node_modules folder that has it.`);
}
export const puppeteer = need("puppeteer-core");
const { WebSocketServer } = need("ws");
/** A Chromium to drive: CHROME_PATH, else an installed Chrome, else Edge. */
export function findBrowser() {
  const e = process.env, spots = [e.CHROME_PATH];
  for (const base of [e.PROGRAMFILES, e["PROGRAMFILES(X86)"], e.LOCALAPPDATA]) if (base) spots.push(join(base, "Google", "Chrome", "Application", "chrome.exe"));
  for (const base of [e["PROGRAMFILES(X86)"], e.PROGRAMFILES]) if (base) spots.push(join(base, "Microsoft", "Edge", "Application", "msedge.exe"));
  spots.push("/usr/bin/google-chrome", "/usr/bin/chromium", "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome");
  const found = spots.find((s) => s && existsSync(s));
  if (!found) throw new Error("verify: no Chrome or Edge found. Set CHROME_PATH.");
  return found;
}

/* ---- BoardCrypto.cs: [1B version = 1][12B nonce][16B tag][ciphertext], AES-256-GCM, AAD = UTF-8 label ---- */
export const CHUNK = 10 * 1024 * 1024;
export function seal(key, plain, aad) {
  const nonce = randomBytes(12);
  const c = createCipheriv("aes-256-gcm", key, nonce, { authTagLength: 16 });
  c.setAAD(Buffer.from(aad, "utf8"));
  const ct = Buffer.concat([c.update(plain), c.final()]);
  return Buffer.concat([Buffer.from([1]), nonce, c.getAuthTag(), ct]);
}
export function open(key, envelope, aad) {
  if (envelope.length < 29 || envelope[0] !== 1) throw new Error("not an envelope");
  const d = createDecipheriv("aes-256-gcm", key, envelope.subarray(1, 13), { authTagLength: 16 });
  d.setAAD(Buffer.from(aad, "utf8"));
  d.setAuthTag(envelope.subarray(13, 29));
  return Buffer.concat([d.update(envelope.subarray(29)), d.final()]);
}
export const tryOpen = (key, envelope, aad) => { try { return open(key, envelope, aad); } catch { return null; } };
export const aad = (boardId, channel, sender) => (sender == null ? `${boardId}:${channel}` : `${boardId}:${channel}:${sender}`);  // BoardHostProtocol.Aad
export const aadBlob = (boardId, sha, i) => `${boardId}:blob:${sha}:${i}`;                                                       // ChunkedBlob.Aad
export const sha256 = (b) => createHash("sha256").update(b).digest("hex");
export const b64url = (b) => Buffer.from(b).toString("base64url");
export const token = (n) => b64url(randomBytes(n));
export const hlcNow = (counter = 0) => (BigInt(Date.now()) << 16n) | BigInt(counter);
/** JSON with BigInt stamps written as bare integers, the way System.Text.Json writes a long. */
export const jsonBig = (v) => JSON.stringify(v, (_, x) => (typeof x === "bigint" ? `@@big:${x}@@` : x)).replace(/"@@big:(\d+)@@"/g, "$1");

/* ---- images ---- */
function chunkPng(type, data) {
  const len = Buffer.alloc(4); len.writeUInt32BE(data.length);
  const body = Buffer.concat([Buffer.from(type, "ascii"), data]);
  const crc = Buffer.alloc(4); crc.writeUInt32BE(crc32(body) >>> 0);
  return Buffer.concat([len, body, crc]);
}
/** A PNG from an (x, y) → [r, g, b] function. */
export function makePng(w, h, pixel) {
  const raw = Buffer.alloc((w * 3 + 1) * h);
  for (let y = 0; y < h; y++) { const row = y * (w * 3 + 1); for (let x = 0; x < w; x++) { const c = pixel(x, y); raw[row + 1 + x * 3] = c[0]; raw[row + 2 + x * 3] = c[1]; raw[row + 3 + x * 3] = c[2]; } }
  const ihdr = Buffer.alloc(13); ihdr.writeUInt32BE(w, 0); ihdr.writeUInt32BE(h, 4); ihdr[8] = 8; ihdr[9] = 2;
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunkPng("IHDR", ihdr), chunkPng("IDAT", deflateSync(raw, { level: 6 })), chunkPng("IEND", Buffer.alloc(0))]);
}
/** A 24-bit BMP (uncompressed, so its size is known: 54 + w * h * 3 when w * 3 is a multiple of 4). */
export function makeBmp(w, h, pixel) {
  const rowBytes = (w * 3 + 3) & ~3, out = Buffer.alloc(54 + rowBytes * h);
  out.write("BM", 0, "ascii"); out.writeUInt32LE(out.length, 2); out.writeUInt32LE(54, 10); out.writeUInt32LE(40, 14);
  out.writeInt32LE(w, 18); out.writeInt32LE(h, 22); out.writeUInt16LE(1, 26); out.writeUInt16LE(24, 28); out.writeUInt32LE(rowBytes * h, 34);
  for (let y = 0; y < h; y++) { const row = 54 + (h - 1 - y) * rowBytes; for (let x = 0; x < w; x++) { const c = pixel(x, y); out[row + x * 3] = c[2]; out[row + x * 3 + 1] = c[1]; out[row + x * 3 + 2] = c[0]; } }
  return out;
}
/** A screenshot PNG as { width, height, data: RGBA }. */
export function readPng(buf) {
  let at = 8, w = 0, h = 0, type = 6;
  const idat = [];
  while (at < buf.length) {
    const len = buf.readUInt32BE(at), name = buf.toString("ascii", at + 4, at + 8), data = buf.subarray(at + 8, at + 8 + len);
    if (name === "IHDR") { w = data.readUInt32BE(0); h = data.readUInt32BE(4); type = data[9]; if (data[8] !== 8 || (type !== 2 && type !== 6) || data[12] !== 0) throw new Error("unsupported PNG"); }
    else if (name === "IDAT") idat.push(data);
    at += 12 + len;
  }
  const bpp = type === 6 ? 4 : 3, stride = w * bpp, raw = inflateSync(Buffer.concat(idat)), out = Buffer.alloc(w * h * 4);
  let prev = Buffer.alloc(stride);
  for (let y = 0; y < h; y++) {
    const f = raw[y * (stride + 1)], line = Buffer.from(raw.subarray(y * (stride + 1) + 1, (y + 1) * (stride + 1)));
    for (let i = 0; i < stride; i++) {
      const a = i >= bpp ? line[i - bpp] : 0, b = prev[i], c = i >= bpp ? prev[i - bpp] : 0;
      if (f === 1) line[i] = (line[i] + a) & 255;
      else if (f === 2) line[i] = (line[i] + b) & 255;
      else if (f === 3) line[i] = (line[i] + ((a + b) >> 1)) & 255;
      else if (f === 4) { const p = a + b - c, pa = Math.abs(p - a), pb = Math.abs(p - b), pc = Math.abs(p - c); line[i] = (line[i] + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c)) & 255; }
    }
    for (let x = 0; x < w; x++) { const o = (y * w + x) * 4; out[o] = line[x * bpp]; out[o + 1] = line[x * bpp + 1]; out[o + 2] = line[x * bpp + 2]; out[o + 3] = bpp === 4 ? line[x * bpp + 3] : 255; }
    prev = line;
  }
  return { width: w, height: h, data: out };
}

/* ---- the mock host: BoardHostServer's wire, with the frame checks BoardHostFrameValidator makes ---- */
/** The policy the page is served under: script runs only from the one tag that carries this response's nonce (no
    'unsafe-inline' and no 'self' for script, so an injected tag, an on…= attribute or a javascript: address runs nothing). */
export const cspFor = (nonce) => `default-src 'none'; script-src 'nonce-${nonce}'; connect-src 'self'; img-src 'self' blob: data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'; form-action 'none'`;
export const CSP = cspFor("<one per response>");
/** The page as a response carries it: the nonce stamped on its one <script> tag. */
export const stampNonce = (html, nonce) => html.replace("<script>", () => `<script nonce="${nonce}">`);
const REVIEW_KINDS = new Set(["UpsertComment", "UpsertStamp", "UpsertStroke"]);
export class MockHost {
  /** opts: { boardId, key, html, snapshot: () => object, pin, requireApproval, perms: { allowViewReview, allowViewCursor, allowViewChat }, blobs: Map<sha, Buffer> } */
  constructor(opts) {
    Object.assign(this, { pin: null, requireApproval: true, perms: { allowViewReview: false, allowViewCursor: false, allowViewChat: true }, blobs: new Map() }, opts);
    this.viewToken = token(24); this.editToken = token(24);
    this.clients = new Map(); this.ghosts = [];          // ghosts: simulated other participants in the presence list
    this.frames = [];                                    // every sealed frame a participant sent: { clientId, channel, body, raw, text, kept, reason }
    this.http = [];                                      // every HTTP request: { method, url, headers, status }
    this.sent = [];                                      // every frame sent to a participant: { clientId, type, channel }
    this.uploads = new Map(); this.stopped = false;
    this.raw = [];                                       // every text frame a participant sent, as it arrived
    this.wss = new WebSocketServer({ noServer: true, maxPayload: 4 * 1024 * 1024 });
    this.server = createServer((req, res) => this.route(req, res));
    this.server.on("upgrade", (req, socket, head) => this.upgrade(req, socket, head));
  }
  listen() { return new Promise((r) => this.server.listen(0, "127.0.0.1", () => { this.port = this.server.address().port; this.origin = "http://127.0.0.1:" + this.port; r(this); })); }
  link(role) { return `${this.origin}/b/${this.boardId}?t=${role === "edit" ? this.editToken : this.viewToken}#k=${b64url(this.key)}`; }
  async close() { for (const c of this.clients.values()) c.ws.terminate(); await new Promise((r) => this.server.close(r)); this.server.closeAllConnections?.(); }
  roleOf(t) { return t === this.editToken ? "edit" : t === this.viewToken ? "view" : null; }
  maySend(role, channel) {
    if (channel === "op" || channel === "lease") return role === "edit";
    if (channel === "review") return role === "edit" || this.perms.allowViewReview;
    if (channel === "chat") return role === "edit" || this.perms.allowViewChat;
    if (channel === "cursor") return role === "edit" || this.perms.allowViewCursor;
    return false;
  }
  route(req, res) {
    const url = new URL(req.url, this.origin), entry = { method: req.method, url: req.url, headers: req.headers, status: 0 };
    this.http.push(entry);
    const end = (status, headers, body) => { entry.status = status; res.writeHead(status, { Connection: "close", ...(headers || {}) }); res.end(body); };
    if (url.pathname.startsWith("/b/")) {
      if (req.method !== "GET") return end(405, { Allow: "GET" });
      if (url.pathname.slice(3) !== this.boardId) return end(404);
      const nonce = randomBytes(18).toString("base64");
      entry.nonce = nonce;
      return end(200, { "Content-Type": "text/html; charset=utf-8", "Content-Security-Policy": cspFor(nonce) }, Buffer.from(stampNonce(this.html, nonce), "utf8"));
    }
    const m = /^\/blob\/([0-9a-f]{64})\/(\d{1,3})$/.exec(url.pathname);
    if (!url.pathname.startsWith("/blob/")) return end(404);
    if (req.method !== "GET" && req.method !== "PUT") return end(405, { Allow: "GET, PUT" });
    if (!m || Number(m[2]) >= 20) return end(404);
    const sha = m[1], index = Number(m[2]), write = req.method === "PUT";
    const role = this.roleOf(url.searchParams.get("t")), client = this.clients.get(url.searchParams.get("cid") || "");
    const ticket = req.headers["x-bloom-ticket"] || url.searchParams.get("ticket");
    if (!role || !client || client.state !== "approved" || client.role !== role || ticket !== client.ticket || (write && role !== "edit")) return end(403);
    if (!write) {
      const data = this.blobs.get(sha);
      if (!data || index >= Math.max(1, Math.ceil(data.length / CHUNK))) return end(404);
      return end(200, { "Content-Type": "application/octet-stream" }, seal(this.key, data.subarray(index * CHUNK, Math.min(data.length, (index + 1) * CHUNK)), aadBlob(this.boardId, sha, index)));
    }
    const parts = [];
    req.on("data", (d) => parts.push(d));
    req.on("end", () => {
      const body = Buffer.concat(parts), plain = body.length >= 29 && body[0] === 1 ? tryOpen(this.key, body, aadBlob(this.boardId, sha, index)) : null;
      if (!plain) return end(body.length >= 29 && body[0] === 1 ? 409 : 400);
      const up = this.uploads.get(sha) || { chunks: new Map(), last: -1 };
      this.uploads.set(sha, up);
      up.chunks.set(index, plain);
      if (plain.length < CHUNK) up.last = index;
      if (up.last >= 0 && Array.from({ length: up.last + 1 }, (_, i) => up.chunks.has(i)).every(Boolean)) {
        const whole = Buffer.concat(Array.from({ length: up.last + 1 }, (_, i) => up.chunks.get(i)));
        this.uploads.delete(sha);
        if (sha256(whole) !== sha) return end(409);
        this.blobs.set(sha, whole);
      }
      end(204);
    });
  }
  upgrade(req, socket, head) {
    const url = new URL(req.url, this.origin), entry = { method: "GET", url: req.url, headers: req.headers, status: 0 };
    this.http.push(entry);
    const role = url.pathname === "/ws" ? this.roleOf(url.searchParams.get("t")) : null;
    if (!role || this.stopped) { entry.status = 403; socket.write("HTTP/1.1 403 Forbidden\r\nConnection: close\r\nContent-Length: 0\r\n\r\n"); return socket.destroy(); }
    entry.status = 101;
    this.wss.handleUpgrade(req, socket, head, (ws) => this.join(ws, (url.searchParams.get("nick") || "").trim().slice(0, 32) || "Guest", role));
  }
  send(c, frame) { this.sent.push({ clientId: c.id, type: frame.type, channel: frame.channel }); if (c.ws.readyState === 1) c.ws.send(JSON.stringify(frame)); }
  join(ws, nick, role) {
    const open = !this.requireApproval && !this.pin;
    const c = { id: token(16), nick, role, ws, state: open ? "approved" : "pending", pinPassed: !this.pin, pinFails: 0, tries: 0, ticket: token(32), ready: false };
    this.clients.set(c.id, c);
    ws.on("message", (data, binary) => { this.raw.push(data.toString("utf8")); if (binary) return this.kick(c, "text-frames-only"); let f; try { f = JSON.parse(data.toString("utf8")); } catch { return this.send(c, { type: "error", reason: "bad-frame" }); } this.onFrame(c, f); });
    ws.on("close", () => { const was = c.state === "approved"; this.clients.delete(c.id); if (was) this.presence(); });
    if (open) this.welcome(c); else this.send(c, { type: "waiting", pinRequired: !!this.pin });
  }
  welcome(c) {
    c.state = "approved";
    this.send(c, { type: "approved", clientId: c.id, role: c.role, blobTicket: c.ticket });
    this.send(c, { type: "ciphertext", channel: "snapshot", data: seal(this.key, Buffer.from(jsonBig(this.snapshot()), "utf8"), aad(this.boardId, "snapshot")).toString("base64"), from: "host" });
    c.ready = true;
    this.presence();
  }
  presence() {
    const peers = [...this.clients.values()].filter((p) => p.state === "approved").map((p) => ({ id: p.id, nick: p.nick, role: p.role })).concat(this.ghosts);
    for (const p of this.clients.values()) if (p.ready && p.state === "approved") this.send(p, { type: "hello", peers });
  }
  approve(id) { const c = this.clients.get(id); if (c && c.state === "pending" && c.pinPassed) this.welcome(c); }
  kick(c, reason) { c.state = reason === "rejected" ? "rejected" : "revoked"; this.send(c, { type: "rejected", reason }); c.ws.close(1008, reason); }
  reject(id) { const c = this.clients.get(id); if (c) this.kick(c, "rejected"); }
  revoke(id) { const c = this.clients.get(id); if (c) this.kick(c, "revoked"); }
  stopShare() { this.stopped = true; for (const c of [...this.clients.values()]) this.kick(c, "share-stopped"); }
  drop(id) { const c = this.clients.get(id); if (c) c.ws.terminate(); }
  /** One of the host's own envelopes to everyone admitted (AAD "{boardId}:{channel}:host"). */
  fromHost(channel, value) { this.relay(channel, seal(this.key, Buffer.from(typeof value === "string" ? value : jsonBig(value), "utf8"), aad(this.boardId, channel, "host")), "host", null); }
  /** What a relayed envelope of another participant looks like (AAD "{boardId}:{channel}:{that participant's id}"). */
  fromGhost(ghostId, channel, value) { this.relay(channel, seal(this.key, Buffer.from(typeof value === "string" ? value : jsonBig(value), "utf8"), aad(this.boardId, channel, ghostId)), ghostId, null); }
  relay(channel, envelope, from, except) { for (const p of this.clients.values()) if (p.id !== except && p.ready && p.state === "approved") this.send(p, { type: "ciphertext", channel, data: envelope.toString("base64"), from }); }
  onFrame(c, f) {
    if (f.type === "ping") return this.send(c, { type: "ping" });
    if (f.type === "hello") {
      if (f.pin == null || !this.pin) return;
      if (++c.tries > 5) return this.kick(c, "rejected");
      if (c.pinPassed) return;
      if (String(f.pin) === this.pin) { c.pinPassed = true; if (this.requireApproval) this.send(c, { type: "waiting", pinRequired: false }); else this.welcome(c); return; }
      if (++c.pinFails >= 5) return this.kick(c, "rejected");
      return this.send(c, { type: "error", reason: "pin-wrong" });
    }
    if (f.type !== "ciphertext") return this.send(c, { type: "error", reason: "unexpected" });
    const note = { clientId: c.id, channel: f.channel, kept: false, reason: null, body: null, text: null };
    this.frames.push(note);
    const refuse = (reason) => { note.reason = reason; this.send(c, { type: "error", channel: f.channel, reason }); };
    if (c.state !== "approved") return refuse("not-approved");
    if (!this.maySend(c.role, f.channel)) return refuse("forbidden");
    let envelope;
    try { envelope = Buffer.from(f.data, "base64"); } catch { envelope = null; }
    if (!envelope || envelope.length < 29 || envelope[0] !== 1 || envelope.toString("base64") !== f.data) return refuse("bad-envelope");
    note.envelope = envelope;
    const plain = tryOpen(this.key, envelope, aad(this.boardId, f.channel, c.id)); // sender-bound label
    if (f.channel !== "cursor" || plain) {
      if (!plain) return refuse("refused");
      note.text = plain.toString("utf8");
      try { note.body = JSON.parse(note.text); } catch { return refuse("refused"); }
      const b = note.body;
      if (f.channel === "op" || f.channel === "review") {
        const stamp = /"hlc":(\d+)/.exec(note.text);
        note.hlc = stamp ? BigInt(stamp[1]) : null;
        const max = BigInt(Date.now() + 5 * 60000) << 16n | 0xffffn;
        if (!b || typeof b.opId !== "string" || !b.opId || b.actorId !== c.id || !b.targetId || typeof b.kind !== "string" || note.hlc == null || note.hlc > max) return refuse("refused");
        if (f.channel === "review" && !REVIEW_KINDS.has(b.kind)) return refuse("refused");
      } else if (f.channel === "chat") {
        if (!b || !b.id || b.authorId !== c.id || (b.role && b.role !== c.role)) return refuse("refused");
      } else if (f.channel === "lease") {
        if (!b || !b.itemId || !b.lease || b.lease.actorId !== c.id) return refuse("refused");
      }
    }
    note.kept = true;
    this.relay(f.channel, envelope, c.id, c.id);
  }
  /** The frames a participant sent on `channel` that the host kept. */
  kept(clientId, channel) { return this.frames.filter((n) => n.clientId === clientId && n.kept && (!channel || n.channel === channel)); }
  only() { const list = [...this.clients.values()]; return list[list.length - 1]; }
}

/* ---- the live cards' A2UI vectors (Board/A2ui/Vectors) against the JS core, by the rules of the C# vector runner ---- */
/** The core as viewer.html carries it (the A2UI_DATA block and 62-a2ui-core.js), run in this process. */
export function loadA2ui(html) {
  const from = html.indexOf("/* ---- A2UI_DATA"), core = html.indexOf("/* ---- 62-a2ui-core.js ---- */", from), next = html.indexOf("\n/* ---- ", core + 10);
  if (from < 0 || core < 0 || next < 0) throw new Error("viewer.html holds no A2UI core");
  return new vm.Script(`(() => {\n"use strict";\n${html.slice(from, next)}\nreturn A2ui;\n})()`, { filename: "viewer.html#a2ui" }).runInThisContext();
}
const CATEGORIES = { ValidationError: ["Validation", "Integrity", "Recursion"], IntegrityError: ["Integrity", "Recursion"], RecursionError: ["Recursion"], CatalogError: ["Catalog"],
  DataError: ["Data"], ExpressionError: ["Expression", "Execution"], ParseError: ["Expression"], StateError: ["Integrity"] };
/** Runs every vector file in `dir` (skips.json lists the cases left out of them, with reasons): { files: [{ file, cases, passed, failures }], skipped }. */
export function runA2uiVectors(A, dir) {
  const files = readdirSync(dir).filter((f) => f.endsWith(".json") && f !== "skips.json").sort();
  const results = files.map((file) => {
    const cases = JSON.parse(readFileSync(join(dir, file), "utf8")).cases, failures = [];
    let passed = 0;
    for (const c of cases) {
      try { vectorCase(A, c); passed++; } catch (e) { failures.push(`${c.name}: ${e && e.message}`); }
    }
    return { file, cases: cases.length, passed, failures };
  });
  return { files: results, skipped: JSON.parse(readFileSync(join(dir, "skips.json"), "utf8")).skips.length };
}
/** One case: a step's `expect` is a subset match, a list of components is exhaustive, a data model is compared whole, an
    error's `message` is a regular expression searched in the error's message, and a category names the core's kinds. */
function vectorCase(A, c) {
  const fail = (m) => { throw new Error(m); };
  const own = (o, k) => o !== null && typeof o === "object" && Object.hasOwn(o, k);
  const json = (v) => (v === undefined ? "undefined" : JSON.stringify(v));
  const matches = (exp, act, loose) => {
    if (Array.isArray(exp)) return Array.isArray(act) && act.length === exp.length && exp.every((e, i) => matches(e, act[i], loose));
    if (exp !== null && typeof exp === "object") return act !== null && typeof act === "object" && !Array.isArray(act)
      && Object.entries(exp).every(([k, e]) => matches(e, act[k], loose) && (e !== null || !own(act, k) || act[k] === null));
    if (A.deepEquals(exp, act)) return true;
    return loose && !(act !== null && typeof act === "object") && exp !== null && exp !== undefined && A.toText(exp) === A.toText(act);
  };
  const same = (exp, act, loose, what) => { if (!matches(exp, act, loose)) fail(`${what}: expected ${json(exp)}, got ${json(act)}`); };
  const expectError = (exp, actual, what) => {
    if (!actual) fail(`${what}: expected an error ${json(exp)}, got none`);
    if (exp === null || typeof exp !== "object") return;
    if (typeof exp.category === "string") {
      const kinds = CATEGORIES[exp.category] || fail(`${what}: unknown error category ${exp.category}`);
      if (!kinds.includes(actual.kind)) fail(`${what}: expected a ${exp.category}, got ${actual.kind} (${actual.message})`);
    }
    if (typeof exp.message === "string" && !new RegExp(exp.message).test(actual.message)) fail(`${what}: the message '${actual.message}' does not contain /${exp.message}/`);
    if (typeof exp.code === "string" && exp.code !== A.codeOf(actual)) fail(`${what}: expected code ${exp.code}, got ${A.codeOf(actual)} (${actual.message})`);
    if (typeof exp.surfaceId === "string" && exp.surfaceId !== actual.surfaceId) fail(`${what}: expected surface ${exp.surfaceId}, got ${actual.surfaceId}`);
    if (exp.rendererError && typeof exp.rendererError === "object") {
      // the code and the surface are compared; the wording of a message and the exact path are each renderer's own
      const shape = structuredClone(exp.rendererError);
      if (shape.error && typeof shape.error === "object") { delete shape.error.message; delete shape.error.path; }
      same(shape, A.errorMessage(actual), false, what + " rendererError");
    }
  };
  const errorOf = (e) => { if (e instanceof A.Fault) return e.error; throw e; };
  const catalogs = () => {
    const set = A.CatalogSet.builtIn();
    for (const f of c.catalogs || []) set.add(A.Catalog.load(structuredClone(f)));
    for (const alias of c.catalogAliases || []) set.add(set.find(A.BASIC_ID), alias);
    return set;
  };
  switch (c.action) {
    case "data_model": {
      let root = own(c, "initial") ? structuredClone(c.initial) : {}, lastInput = null, watching = true, n = 0;
      const watch = c.watch || [];
      for (const st of c.steps) {
        const what = `step ${n++} (${st.op} ${st.path})`, path = typeof st.path === "string" ? st.path : "/";
        const before = watch.map((p) => structuredClone(A.Pointer.get(root, p)));
        try {
          switch (st.op) {
            case "get": {
              const v = A.Pointer.get(root, path);
              if (own(st, "expect")) same(st.expect, v ?? null, false, what);
              if (st.expect_absent === true && v !== undefined) fail(`${what}: expected nothing, got ${json(v)}`);
              if (typeof st.expect_type === "string" && !(st.expect_type === "list" ? Array.isArray(v) : v !== null && typeof v === "object" && !Array.isArray(v))) fail(`${what}: expected a ${st.expect_type}`);
              break;
            }
            case "set": lastInput = own(st, "value") ? structuredClone(st.value) : null; root = A.Pointer.set(root, path, structuredClone(lastInput)); break;
            case "delete": root = A.Pointer.set(root, path, null); break;
            case "dispose": watching = false; break;
            case "mutate_input": lastInput = A.Pointer.set(lastInput, path, own(st, "value") ? structuredClone(st.value) : null); break;
            default: fail(`${what}: unknown op`);
          }
          if (own(st, "expectError")) fail(`${what}: expected an error`);
        } catch (e) {
          if (!own(st, "expectError") || !(e instanceof A.Fault)) throw e;
          expectError(st.expectError, e.error, what);
        }
        if (Array.isArray(st.expect_notified)) {
          const changed = watching ? watch.filter((p, i) => !A.deepEquals(before[i], A.Pointer.get(root, p))).sort() : [];
          const expected = st.expect_notified.slice().sort();
          if (changed.join("|") !== expected.join("|")) fail(`${what}: expected notifications [${expected}], got [${changed}]`);
        }
        if (st.expect_values) for (const [p, v] of Object.entries(st.expect_values)) same(v, A.Pointer.get(root, p) ?? null, false, `${what} value at ${p}`);
      }
      return;
    }
    case "parse_expression_template": {
      let parts;
      try { parts = A.parseTemplate(c.input); } catch (e) {
        if (!own(c, "expectError")) throw e;
        return expectError(c.expectError, errorOf(e), "parse");
      }
      if (own(c, "expectError")) fail("expected an error, got " + json(parts));
      return same(c.expect, parts, false, "parts");
    }
    case "validate":
    case "process_messages": {
      const set = catalogs(), strict = c.strictMode !== false, surfaces = new Map();
      const expectSurfaces = (expect, what) => {
        if (!expect.surfaces || typeof expect.surfaces !== "object") return;
        for (const [id, e] of Object.entries(expect.surfaces)) {
          const state = surfaces.get(id), atS = `${what} surface ${id}`;
          if (own(e, "exists") && (e.exists === true) !== !!state) fail(`${atS}: exists should be ${e.exists}`);
          if (!state) { if (Object.keys(e).some((k) => k !== "exists")) fail(`${atS}: the surface does not exist`); continue; }
          const tree = state.resolve(set), find = (nid) => tree.nodes.find((x) => x.id === nid);
          const view = (cid) => { // a component as the vectors describe it: its stored form with the resolved properties in place
            const node = find(cid), raw = state.componentsJson().find((x) => x.id === (node ? node.componentId : cid)), out = {};
            if (raw) for (const [k, v] of Object.entries(raw)) out[k.startsWith("@@") ? k.slice(1) : k] = v;
            if (!node) return out;
            out.id = node.id; out.component = node.type;
            for (const [k, v] of Object.entries(node.props)) out[k] = v;
            return out;
          };
          for (const [key, value] of Object.entries(e)) {
            switch (key) {
              case "exists": break;
              case "components":
                if (Array.isArray(value)) {
                  if (value.length !== state.components.length) fail(`${atS}: expected ${value.length} components, got ${state.components.length}`);
                  for (const item of value) same(item, view(item.id), true, `${atS} component ${item.id}`);
                } else for (const [cid, item] of Object.entries(value)) same(item, view(cid), true, `${atS} component ${cid}`);
                break;
              case "dataModel": if (!A.deepEquals(value, state.dataJson())) fail(`${atS}: data model ${json(state.dataJson())}, expected ${json(value)}`); break;
              case "sendDataModel": same(value, state.sendDataModel, false, atS + " sendDataModel"); break;
              case "metadata": same(value, state.metadata, false, atS + " metadata"); break;
              case "isValid": case "validationErrors": case "validationResults": case "validationResult":
                for (const [cid, v] of Object.entries(value)) {
                  const node = find(cid) || fail(`${atS}: no node ${cid} (${(tree.error || (tree.nodes.find((x) => x.error) || {}).error || {}).message})`), val = node.validation;
                  const actual = key === "isValid" ? val.isValid : key === "validationErrors" ? val.errors : key === "validationResults" ? val.results : val.results.length ? val.results[0] : { valid: true };
                  same(v, actual, false, `${atS} ${key} of ${cid}`);
                }
                break;
              default: fail(`${atS}: no check for '${key}'`);
            }
          }
        }
      };
      const steps = c.steps || [{ messages: c.messages ?? c.payload }];
      let lastError = null, n = 0;
      for (const st of steps) {
        const what = "step " + n++;
        const r = A.applyBatch(structuredClone(st.messages ?? st.payload), (id) => surfaces.get(id) || null, set, { strict });
        if (r.errors.length) lastError = r.errors[0];
        if (own(st, "expectError")) { expectError(st.expectError, r.errors[0], what); continue; }
        if (r.errors.length && !own(c, "expectError")) fail(`${what}: ${A.codeOf(r.errors[0])} ${r.errors[0].message} at ${r.errors[0].path}`);
        for (const ch of r.changes) { if (ch.state) surfaces.set(ch.surfaceId, ch.state); else surfaces.delete(ch.surfaceId); }
        if (st.expect && typeof st.expect === "object") expectSurfaces(st.expect, what);
      }
      if (own(c, "expectError") && !c.steps) expectError(c.expectError, lastError, "messages");
      else if (own(c, "expectError") && !lastError) fail("expected an error, got none");
      else if (own(c, "expectError")) expectError(c.expectError, lastError, "messages");
      if (c.expect && typeof c.expect === "object") expectSurfaces(c.expect, "end");
      return;
    }
    case "evaluate_function": {
      const name = c.function, args = structuredClone(c.args || {});
      let result;
      try {
        const set = catalogs(), data = own(c, "dataModel") ? structuredClone(c.dataModel) : {};
        if (c.surface && typeof c.surface === "object") {
          const call = { "@call": name, args };
          if (own(c, "catalogId")) call.catalogId = structuredClone(c.catalogId);
          result = A.call(call, A.scope(data, set, set.find(c.surface.catalogId), { checkArgs: true }), 1);
        } else {
          const scope = A.scope(data, set, set.find(A.BASIC_ID), { userActivation: true });
          if (name === "formatString") result = A.formatTemplate(A.toText(args.value), scope, 1);
          else if (name === "openUrl") {
            const action = A.resolveAction({ functionCall: { "@call": "openUrl", args } }, scope, "surface", "component");
            if (action.error) throw new A.Fault(action.error);
            result = null;
          } else result = A.invoke(name, args, scope);
        }
      } catch (e) {
        if (!own(c, "expectError")) throw e;
        return expectError(c.expectError, errorOf(e), name);
      }
      if (own(c, "expectError")) fail(`${name}: expected an error, got ${json(result)}`);
      return same(c.expect, result ?? null, false, name);
    }
    case "dispatch_action": {
      const set = catalogs(), scopePath = typeof c.scope === "string" ? c.scope : "", last = scopePath.split("/").pop();
      const scope = A.scope(own(c, "dataModel") ? structuredClone(c.dataModel) : {}, set, set.find(A.BASIC_ID),
        { path: scopePath, index: /^[0-9]+$/.test(last) ? Number(last) : null, userActivation: c.userActivation !== false });
      const action = A.resolveAction(c.actionPayload, scope, c.surfaceId ?? "surface", c.sourceComponentId ?? "component");
      if (own(c, "expectError")) expectError(c.expectError, action.error, "dispatch");
      else if (action.error) fail(`dispatch: ${A.codeOf(action.error)} ${action.error.message}`);
      if (own(c, "expectDispatched")) {
        if (c.expectDispatched === null) { if (action.kind === "SendToAgent") fail("expected no event to leave"); }
        else {
          if (action.kind !== "SendToAgent") fail(`expected an event, got ${action.kind}`);
          const sent = A.actionMessage(action, Date.now()).action;
          for (const [k, v] of Object.entries(c.expectDispatched)) {
            if (k === "timestampIso8601") { if (Number.isNaN(Date.parse(sent.timestamp))) fail("timestamp is not ISO 8601"); }
            else same(v, sent[k], false, k);
          }
        }
      }
      if (own(c, "expectDataModel")) same(c.expectDataModel, action.data, false, "data model");
      if (own(c, "expectCopied")) {
        if (action.kind !== "CopyText") fail(`expected a copy, got ${action.kind}`);
        same(c.expectCopied, action.text, false, "copied text");
      }
      return;
    }
    default: fail(`no runner for action '${c.action}'`);
  }
}
