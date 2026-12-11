// The share's end-to-end encryption, byte for byte what Bloom.Board.Host.BoardCrypto does:
//   envelope = [1B version = 1][12B nonce][16B GCM tag][ciphertext], AES-256-GCM, AAD = UTF-8 label.
// WebCrypto returns ciphertext || tag, so the tag is moved to the front when sealing and to the back when opening.
// Labels (BoardHostProtocol.Aad, BoardShareWire, ChunkedBlob.Aad):
//   snapshot             "{boardId}:snapshot"
//   op, review, chat, lease, cursor   "{boardId}:{channel}:{senderId}"   (senderId = the relay's `from`; "host" for the host)
//   blob chunk           "{boardId}:blob:{sha256}:{index}"
const ENV_VERSION = 1, NONCE_BYTES = 12, TAG_BYTES = 16, HEADER_BYTES = 1 + NONCE_BYTES + TAG_BYTES, KEY_BYTES = 32;
const CHUNK_SIZE = 10 * 1024 * 1024, MAX_CHUNKS = 20;

/** The 32 bytes a `#k=` value carries; null for anything else (BoardCrypto.TryDecodeKey). */
function decodeKey(text) {
  if (typeof text !== "string" || !text || text.length > 64 || !/^[A-Za-z0-9_-]+$/.test(text)) return null;
  let bytes;
  try { bytes = b64ToBytes(text.replace(/-/g, "+").replace(/_/g, "/") + "===".slice((text.length + 3) % 4)); } catch { return null; }
  return bytes.length === KEY_BYTES ? bytes : null;
}
function b64ToBytes(b64) {
  const bin = atob(b64);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}
function bytesToB64(bytes) {
  let bin = "";
  for (let i = 0; i < bytes.length; i += 0x8000) bin += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
  return btoa(bin);
}
const importBoardKey = (raw) => crypto.subtle.importKey("raw", raw, { name: "AES-GCM" }, false, ["encrypt", "decrypt"]);

async function seal(key, plain, aad) {
  const nonce = crypto.getRandomValues(new Uint8Array(NONCE_BYTES));
  const out = new Uint8Array(await crypto.subtle.encrypt({ name: "AES-GCM", iv: nonce, additionalData: utf8.encode(aad), tagLength: TAG_BYTES * 8 }, key, plain));
  const n = out.length - TAG_BYTES; // out = ciphertext || tag
  const envelope = new Uint8Array(HEADER_BYTES + n);
  envelope[0] = ENV_VERSION;
  envelope.set(nonce, 1);
  envelope.set(out.subarray(n), 1 + NONCE_BYTES);
  envelope.set(out.subarray(0, n), HEADER_BYTES);
  return envelope;
}
/** The plaintext of an envelope; throws when the key, the label or a single byte is wrong. */
async function open(key, envelope, aad) {
  if (envelope.length < HEADER_BYTES || envelope[0] !== ENV_VERSION) throw new Error("not an envelope");
  const n = envelope.length - HEADER_BYTES;
  const joined = new Uint8Array(n + TAG_BYTES); // ciphertext || tag
  joined.set(envelope.subarray(HEADER_BYTES), 0);
  joined.set(envelope.subarray(1 + NONCE_BYTES, HEADER_BYTES), n);
  return new Uint8Array(await crypto.subtle.decrypt({ name: "AES-GCM", iv: envelope.subarray(1, 1 + NONCE_BYTES), additionalData: utf8.encode(aad), tagLength: TAG_BYTES * 8 }, key, joined));
}
const aadOf = (boardId, channel, senderId) => (senderId == null ? boardId + ":" + channel : boardId + ":" + channel + ":" + senderId);
const aadBlob = (boardId, sha256, index) => `${boardId}:blob:${sha256}:${index}`;
async function sha256Hex(bytes) {
  const d = new Uint8Array(await crypto.subtle.digest("SHA-256", bytes));
  let hex = "";
  for (const b of d) hex += b.toString(16).padStart(2, "0");
  return hex;
}
const isSha256 = (v) => typeof v === "string" && /^[0-9a-f]{64}$/.test(v);

// Hybrid logical clock (Bloom.Board.Core.Hlc): (utcMs << 16) | counter. It is past 2^53, so it is a BigInt here and is
// written into JSON as a bare integer by opJson, never through JSON.stringify.
const HLC_MAX = (((1n << 46n) - 1n) << 16n) | 0xffffn;
const hlc = {
  last: 0n,
  next() {
    const wall = BigInt(Math.max(0, Date.now())) << 16n;
    const next = this.last < HLC_MAX ? this.last + 1n : HLC_MAX;
    this.last = wall > next ? wall : next;
    return this.last;
  },
  receive(remote) {
    let r = toBig(remote);
    if (r < 0n) r = 0n; else if (r > HLC_MAX) r = HLC_MAX;
    if (r > this.last) this.last = r;
  },
};
function toBig(v) {
  if (typeof v === "bigint") return v;
  if (typeof v === "number" && Number.isFinite(v)) return BigInt(Math.trunc(v));
  if (typeof v === "string" && /^\d{1,19}$/.test(v)) return BigInt(v);
  return 0n;
}
const hlcMillis = (v) => Number(toBig(v) >> 16n);

/** JSON from the wire with stamps kept exact: "hlc" and a clock's "h" of 15 digits or more become strings, with or
    without spaces round the colon (a quote inside a JSON string is always escaped, so the pattern cannot match inside one). */
function parseWire(text) {
  return JSON.parse(text.replace(/"(hlc|h)"\s*:\s*(\d{15,})(?=\s*[,}])/g, '"$1":"$2"'));
}
/** One op as BoardJson.Line reads it (camelCase names, enum names as written in C#). */
function opJson(op) {
  const J = JSON.stringify;
  return '{"opId":' + J(op.opId) + ',"hlc":' + toBig(op.hlc).toString() + ',"actorId":' + J(op.actorId) +
    (op.batchId ? ',"batchId":' + J(op.batchId) : "") + ',"targetId":' + J(op.targetId) + ',"kind":' + J(op.kind) +
    (op.field != null ? ',"field":' + J(op.field) : "") + (op.value !== undefined ? ',"value":' + J(op.value) : "") + "}";
}
