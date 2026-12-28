// Checks viewer.html end to end in a real Chromium against a mock of BoardHostServer (verify_lib.mjs):
//   1. the share's crypto and wire, byte for byte: waiting room, PIN, approval, sealed snapshot, chunked files, sealed
//      chat both ways, a chat bubble dragged onto the board (the exact board point in the sealed op / review frame),
//      mention chips, what a view link may not send, uploads, reconnects and every ending;
//   2. the screen at 1440x900 in dark and light: console and page errors, CSP violations, requests to other origins,
//      overflow, overlap, clipped text, pure white / black in computed styles and in the pixels, contrast, wording;
//   3. what must hold against a hostile participant or relay (run on the model's source in Node, then through the wire
//      in the browser): the nonce-only script policy, prototype keys in field names, an SVG's blob type, a message
//      that calls itself this page's own, leases and message dates out of range, clock values with spaces;
//   4. an edit link writing a move and a delete the way Bloom's own board does (frame, stuck markup, links);
//   5. live cards: the OpenUI Lang fixtures against the core inside viewer.html in Node, then a live card drawn for an
//      edit link and a view link (the checks its controls need are listed as LEFT until the renderer draws them).
//   6. the floating panels as Bloom's board has them: the work card beside the selection (its side, hidden while the
//      board is dragged or zoomed, clear of the chat) and the chat window (opened and closed, its width dragged within
//      its range and kept in the browser, kept in the document view).
// usage: node verify_viewer.mjs [--shots <folder>]     (screenshots go to the folder, default: the OS temp folder)
// needs: puppeteer-core and ws (see verify_lib.mjs), and a Chrome or Edge (CHROME_PATH to name one).
import { readFileSync, writeFileSync, mkdirSync, existsSync } from "node:fs";
import { execFileSync } from "node:child_process";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { randomBytes } from "node:crypto";
import { MockHost, puppeteer, findBrowser, seal, tryOpen, aad, sha256, makePng, makeBmp, readPng, hlcNow, token, b64url, CSP, stampNonce } from "./verify_lib.mjs";
import { loadBloomOpenUi, loadOpenUi, runBloomVectors, runFixtures as runOpenUiFixtures } from "./verify_openui.mjs";
import { loadLiveCardCharts, runChartVectors } from "./verify_charts.mjs";

const here = dirname(fileURLToPath(import.meta.url));
const argShots = process.argv.indexOf("--shots");
const SHOTS = argShots > 0 ? process.argv[argShots + 1] : process.env.BLOOM_VERIFY_SHOTS || join(tmpdir(), "bloom-board-viewer-qa");
mkdirSync(SHOTS, { recursive: true });

/* ---- results ---- */
let passed = 0, failed = 0, leftOut = 0;
function ok(name, cond, detail) {
  if (cond) { passed++; console.log("PASS  " + name + (detail ? "  (" + detail + ")" : "")); }
  else { failed++; console.log("FAIL  " + name + (detail ? "\n        " + String(detail).split("\n").join("\n        ") : "")); }
  return !!cond;
}
/** A check that waits for a part of the page not built yet: named, counted apart, neither passed nor failed. */
function left(name, why) {
  leftOut++;
  console.log("LEFT  " + name + "  (" + why + ")");
}
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
async function until(fn, label, ms = 10000) {
  for (const t0 = Date.now(); ; await sleep(30)) { const v = await fn(); if (v) return v; if (Date.now() - t0 > ms) throw new Error("timed out waiting for " + label); }
}
const r2 = (v) => Math.round(v * 100) / 100;
const id32 = (name) => sha256(Buffer.from("verify:" + name)).slice(0, 32);

/* ---- the test board: every card kind, a frame, links, strokes, stamps, pin comments, chat ---- */
const mix = (a, b, t) => a.map((v, i) => Math.round(v + (b[i] - v) * t));
function artHero(w, h) { // a poster: cream ground, a citrus sun, a lime dot, a navy band (no pure white or black anywhere)
  const cream = [244, 236, 219], sun = [242, 153, 58], lime = [178, 208, 92], navy = [31, 35, 54], peel = [250, 205, 110];
  return (x, y) => {
    const u = x / w, v = y / h;
    if (v > 0.82) return (Math.floor(u * 24) + (v > 0.91 ? 1 : 0)) % 2 ? navy : mix(navy, cream, 0.12);
    const d = Math.hypot(u - 0.36, (v - 0.42) * (h / w));
    if (d < 0.2) return mix(peel, sun, Math.min(1, d / 0.2));
    if (Math.hypot(u - 0.72, (v - 0.24) * (h / w)) < 0.075) return lime;
    return mix(cream, [236, 222, 196], v);
  };
}
function artLanding(w, h, variant) { // a landing hero, before (0) and after (1): the headline block moves and the button changes colour
  const ground = [34, 36, 52], ink = [232, 228, 214], accent = variant ? [255, 122, 158] : [242, 153, 58], soft = [58, 61, 84];
  return (x, y) => {
    const left = variant ? 56 : 36;
    if (y > 60 && y < 96 && x > left && x < left + 300) return ink;
    if (y > 116 && y < 132 && x > left && x < left + 220) return soft;
    if (y > 144 && y < 160 && x > left && x < left + 180) return soft;
    if (y > 196 && y < 236 && x > left && x < left + 124) return accent;
    if (Math.hypot(x - (w - 150), y - 150) < (variant ? 96 : 84)) return mix(accent, ground, 0.35);
    return mix(ground, [44, 46, 66], y / h);
  };
}
function artTexture(w, h) { // what the AI task made: a soft woven texture
  return (x, y) => { const a = (Math.sin(x / 9) + Math.sin(y / 7) + Math.sin((x + y) / 13)) / 6 + 0.5; return mix([226, 120, 150], [248, 214, 150], a); };
}
function makeBoard(boardId, live) {
  const now = Date.now(), blobs = new Map(), assets = [];
  const asset = (bytes, extension) => { const sha = sha256(bytes); blobs.set(sha, bytes); assets.push({ sha256: sha, extension, length: bytes.length, chunks: Math.max(1, Math.ceil(bytes.length / (10 * 1024 * 1024))) }); return sha; };
  const hero = asset(makeBmp(1920, 1830, artHero(1920, 1830)), "bmp");   // 10.5 MB: two sealed chunks
  const before = asset(makePng(660, 400, artLanding(660, 400, 0)), "png");
  const after = asset(makePng(660, 400, artLanding(660, 400, 1)), "png");
  const texture = asset(makePng(640, 400, artTexture(640, 400)), "png");
  const thumb = asset(makePng(96, 96, (x, y) => mix([242, 153, 58], [255, 122, 158], (x + y) / 192)), "png");
  const fontPath = ["georgiab.ttf", "georgia.ttf", "arialbd.ttf"].map((f) => join(process.env.WINDIR || "C:/Windows", "Fonts", f)).find((p) => existsSync(p));
  const font = fontPath ? asset(readFileSync(fontPath), "ttf") : null;
  const ids = Object.fromEntries(["frame", "img", "color", "compare", "typo", "md", "s1", "ai", "img2", "pin", "s2", "l1", "l2", "k1", "k2", "st1", "st2", "c1", "c2", "ghost", "ui"].map((n) => [n, id32(n)]));
  const card = (id, kind, x, y, w, h, z, more) => ({ id, kind, x, y, w, h, z, rotation: 0, locked: false, createdAt: now - 3600000 + z * 1000, updatedAt: now - 600000, ...more });
  const inFrame = { frameId: ids.frame };
  const items = [
    card(ids.img, "Image", 20, 20, 330, 290, 1, { ...inFrame, image: { assetHash: hero, extension: "bmp", originalWidth: 1920, originalHeight: 1830, paletteHex: ["#F2993A", "#FACD6E", "#B2D05C", "#F4ECDB", "#1F2336"], filter: "Normal" } }),
    card(ids.color, "ColorToken", 370, 20, 330, 176, 2, { ...inFrame, colorToken: { seedHex: "#FF4D7D", sourceMode: "Seed", scaleSteps: [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950],
      paletteHex: ["#FFF2F5", "#FFE3EA", "#FFC7D6", "#FF9DB8", "#FF6F96", "#FF4D7D", "#E62E63", "#BF1D4E", "#981A42", "#6B1531", "#3E0C1F"], selectedPair: { fgHex: "#FFE3EA", bgHex: "#BF1D4E" } } }),
    card(ids.compare, "Compare", 370, 216, 330, 250, 3, { ...inFrame, compare: { assetHashA: before, extensionA: "png", assetHashB: after, extensionB: "png", splitRatio: 0.5, mode: "Split" } }),
    card(ids.typo, "Typo", 20, 330, 330, 170, 4, { ...inFrame, typo: { fontFamily: font ? "Georgia" : "Segoe UI", ...(font ? { assetHash: font, assetExtension: "ttf" } : {}), fontSize: 28, lineHeight: 1.3, letterSpacing: -0.4, sampleText: "Citrus Mono\n빛이 머무는 자리 123" } }),
    card(ids.md, "Markdown", 370, 486, 330, 214, 5, { ...inFrame, markdown: { title: "리뷰 체크리스트", text: "- [x] 메인 컬러 대비 확인\n- [x] 로고 최소 크기 점검\n- [ ] 랜딩 히어로 여백 조정\n- [ ] 어두운 화면 시안 검토\n\n**금요일**까지 1차 의견 취합", expandedInDocView: true } }),
    { ...card(ids.s1, "Sticky", 34, 528, 200, 110, 6, { ...inFrame, sticky: { text: "로고는 왼쪽 정렬로 통일", colorSlot: "Amber" } }), rotation: -2 },
    card(ids.ai, "AiTask", 760, 0, 320, 150, 7, { aiTask: { sourceKind: "Lab", labKind: "Extract Taste", status: "Done", summary: "참고 이미지 3장에서 색과 질감을 추출했습니다", resultItemIds: [ids.img2] } }),
    card(ids.img2, "Image", 760, 176, 320, 236, 8, { image: { assetHash: texture, extension: "png", originalWidth: 640, originalHeight: 400, paletteHex: ["#E27896", "#F8D696", "#EDA796"], filter: "Normal" } }),
    card(ids.pin, "FilePin", 760, 438, 320, 72, 9, { filePin: { fileName: "brand_guide_v3.pdf", extension: "pdf", bytes: 2480000, storageMode: "Embedded", previewThumbHash: thumb } }),
    card(ids.s2, "Sticky", 760, 536, 200, 104, 10, { sticky: { text: "버튼 색은 로즈 500으로 확정", colorSlot: "Mint" } }),
  ];
  if (live) items.push(card(ids.ui, "Ui", 1110, 0, 320, 620, 11, { ui: liveUi(thumb) }));
  const stamp = hlcNow() - (600000n << 16n); // ten minutes ago, as a hybrid logical clock value (about 2^57: past what a JS number holds)
  const doc = {
    meta: { id: boardId, title: "여름 시즌 브랜딩 시안", overviewMarkdown: "여름 시즌 캠페인의 **1차 시안**입니다.", createdAt: now - 86400000, updatedAt: now - 600000 },
    items,
    frames: [{ id: ids.frame, title: "시안 방향 A", x: 0, y: 0, w: 720, h: 716, colorTag: "#FF7A9E", createdAt: now - 3700000 }],
    links: [{ id: ids.l1, fromId: ids.color, toId: ids.compare, style: "SolidConnector", createdAt: now - 3000000 }, { id: ids.l2, fromId: ids.ai, toId: ids.img2, style: "DashedAiSource", createdAt: now - 2900000 }],
    strokes: [
      { id: ids.k1, tool: "Pen", colorHex: "#F0716A", width: 2.6, opacity: 1, attachedToItemId: ids.img, createdAt: now - 2000000, points: Array.from({ length: 25 }, (_, i) => ({ x: r2(138 + 62 * Math.cos(i / 24 * 6.6)), y: r2(128 + 46 * Math.sin(i / 24 * 6.6)), p: 0.5 })) },
      { id: ids.k2, tool: "Arrow", colorHex: "#000000", width: 2, opacity: 1, createdAt: now - 1900000, points: [{ x: 730, y: 560, p: 0.5 }, { x: 752, y: 576, p: 0.5 }] }, // the default ink: drawn as the theme's ink, never pure black
    ],
    stamps: [{ id: ids.st1, stampKind: "revise", x: 560, y: 226, w: 84, h: 32, rotation: -6, attachedToItemId: ids.compare, createdAt: now - 1800000 }, { id: ids.st2, stampKind: "approve", x: 596, y: 6, w: 84, h: 32, rotation: 5, attachedToItemId: ids.color, createdAt: now - 1700000 }],
    comments: [{ id: ids.c1, x: 318, y: 64, author: "하린", text: "로고 주변 여백을 조금 더 확보 바랍니다", targetItemId: ids.img, createdAt: now - 1500000, resolved: false }, { id: ids.c2, x: 668, y: 520, author: "도윤", text: "체크리스트 순서 정리 완료", targetItemId: ids.md, createdAt: now - 1400000, resolved: true }],
    clocks: { [ids.s2]: { kind: "Item", fields: { "sticky.text": { h: stamp, a: "host" } } } },
  };
  const chat = [
    { id: id32("m1"), authorId: "host", authorNick: "하린", role: "host", text: "시안 A 기준으로 리뷰 시작하겠습니다", createdAt: now - 540000 },
    { id: id32("m2"), authorId: ids.ghost, authorNick: "도윤", role: "edit", text: "컬러 토큰은 500 단계가 가장 안정적으로 보입니다", createdAt: now - 420000 },
    { id: id32("m3"), authorId: "host", authorNick: "하린", role: "host", text: "@비교 1 좌우 여백 확인 바랍니다", mentionItemId: ids.compare, createdAt: now - 300000 },
  ];
  return { doc, blobs, assets, ids, chat, hero, font, stamp, count: items.length };
}
/** The live card of the mock's scene C: a picture the host saved, a progress bar over a checklist, a memo, a choice, a
    swatch, an agent button and a local one. An OpenUI Lang program as an agent would write it. */
const COVER = "https://example.com/cover.png";
const LIVE_PROGRAM = `root = Stack([cover, bar, list, memo, mood, accent, acts, plan, week])
cover = Image("참고 이미지", "${COVER}")
$done = {concept: true, model: true, place: true}
bar = Progress(@CountChecked($done), 5, "준비 진행")
list = CheckBoxGroup("done", [c1, c2, c3, c4, c5], null, $done)
c1 = CheckBoxItem("콘셉트 보드 확정", "", "concept")
c2 = CheckBoxItem("모델 섭외", "", "model")
c3 = CheckBoxItem("장소 예약", "", "place")
c4 = CheckBoxItem("소품 목록 정리", "", "props")
c5 = CheckBoxItem("촬영 순서표 공유", "", "order")
$memo = "오전 빛이 좋은 공간으로"
memo = FormControl("메모", TextArea("memo", null, 3, null, $memo))
$mood = "bright"
mood = FormControl("분위기", RadioGroup("mood", [RadioItem("밝게", "", "bright"), RadioItem("차분하게", "", "calm")], null, null, $mood))
accent = ColorSwatch("#FF7A9E", "포인트 컬러")
plan = Table([Col("장면", ["오프닝", "제품 컷"]), Col("컷 수", [4, 6], "number")])
week = BarChart(["1일", "2일"], [Series("촬영", [3, 5])])
acts = Buttons([ask, wipe, copy, go, bad])
ask = Button("남은 일 AI에게 묻기", @ToAssistant("남은 일을 정리해 주세요"), "primary")
wipe = Button("메모 비우기", @Set($memo, ""), "tertiary")
copy = Button("색 복사", @CopyToClipboard("#FF7A9E"), "tertiary")
go = Button("자료 열기", @OpenUrl("https://example.com/ref"), "tertiary")
bad = Button("잘못된 주소", @OpenUrl("javascript:void(0)"), "tertiary")`;
function liveUi(thumb) {
  return { surfaceId: "shoot-prep", library: "bloom-board@1.0.0", title: "촬영 준비 체크리스트", agent: "board", images: { [COVER]: thumb + ".png" }, program: LIVE_PROGRAM, state: {} };
}
async function startHost(html, opts = {}) {
  const boardId = "board_" + token(9), key = randomBytes(32), board = makeBoard(boardId, opts.live);
  const host = new MockHost({ boardId, key, html, blobs: board.blobs, ...opts });
  host.snapshot = () => ({ version: 1, board: board.doc, assets: board.assets, chat: board.chat, permissions: host.perms, hostSender: "host" });
  host.ghosts = [{ id: board.ids.ghost, nick: "도윤", role: "edit" }];
  host.board = board;
  return host.listen();
}

/* ---- the browser side ---- */
async function openGuest(browser, host, url, scheme) {
  const context = await browser.createBrowserContext();
  const page = await context.newPage();
  await page.setViewport({ width: 1440, height: 900, deviceScaleFactor: 1 });
  await page.emulateMediaFeatures([{ name: "prefers-color-scheme", value: scheme }]);
  const log = { errors: [], all: [], requests: [] };
  page.on("console", (m) => { log.all.push(m.text()); if (m.type() === "error" || m.type() === "warn" || m.type() === "warning") log.errors.push(`console ${m.type()}: ${m.text()}`); });
  page.on("pageerror", (e) => log.errors.push("page error: " + (e && e.message ? e.message : e)));
  page.on("request", (r) => log.requests.push(r.url()));
  await page.evaluateOnNewDocument(() => {
    window.__csp = []; document.addEventListener("securitypolicyviolation", (e) => window.__csp.push(e.violatedDirective + " " + e.blockedURI));
    window.__blobs = []; const make = URL.createObjectURL.bind(URL); // every blob: URL the page makes, with the type it gave it
    URL.createObjectURL = (b) => { const u = make(b); window.__blobs.push({ type: b.type, size: b.size }); return u; };
  });
  const response = await page.goto(url, { waitUntil: "load" });
  lastPage = page;
  return { context, page, log, response };
}
const gateTitle = (page) => page.evaluate(() => { const h = document.querySelector("#gate h1"); return h ? h.textContent : ""; });
const waitGate = (page, text, ms = 10000) => page.waitForFunction((t) => { const h = document.querySelector("#gate h1"); return !!h && h.textContent === t; }, { timeout: ms }, text);
async function joinAs(page, nick) {
  await page.waitForSelector("#nick");
  await page.type("#nick", nick);
  await page.click("#gate button[type=submit]");
}
async function typePin(page, pin) {
  await page.waitForSelector("#pin:not(:disabled)");
  await page.type("#pin", pin);
  await page.keyboard.press("Enter");
}
async function waitLive(page, cards) {
  await page.waitForFunction((n) => !document.querySelector("#app").hidden && document.querySelectorAll(".card").length >= n, { timeout: 15000 }, cards);
  await page.waitForFunction(() => { const imgs = [...document.querySelectorAll(".card img")]; return imgs.length > 0 && imgs.every((i) => !i.hidden && i.complete && i.naturalWidth > 0); }, { timeout: 30000 });
  await sleep(400); // the first fit to the screen
}
const geom = (page) => page.evaluate(() => {
  const w = document.querySelector(".world"), p = document.querySelector(".plate").getBoundingClientRect();
  const m = /translate\((-?[\d.e+-]+)px, (-?[\d.e+-]+)px\) scale\((-?[\d.e+-]+)\)/.exec(w.style.transform), c = new DOMMatrixReadOnly(getComputedStyle(w).transform);
  return { panX: +m[1], panY: +m[2], zoom: +m[3], left: p.left, top: p.top, width: p.width, height: p.height, shown: [c.e, c.f, c.a] };
});
const toBoard = (g, cx, cy) => ({ x: r2((cx - g.left - g.panX) / g.zoom), y: r2((cy - g.top - g.panY) / g.zoom) });
/** A point of the board view with nothing on it for `w` x `h` screen pixels down and to the right. */
const openPoint = (page, w, h) => page.evaluate((w, h) => {
  const p = document.querySelector(".plate").getBoundingClientRect();
  const free = (x, y) => { const el = document.elementFromPoint(x, y); return !!el && !!el.closest(".plate") && !el.closest(".card, .isle, .pop, .pinc, .stampv, .ftag"); };
  for (let y = Math.round(p.bottom - 150 - h); y > p.top + 30; y -= 14) for (let x = Math.round(p.right - 30 - w); x > p.left + 30; x -= 14)
    if ([[0, 0], [w, 0], [0, h], [w, h], [w / 2, h / 2], [w / 2, 0], [0, h / 2], [w, h / 2], [w / 2, h]].every(([dx, dy]) => free(x + dx, y + dy))) return { x, y };
  return null;
}, w, h);
const rectOf = (page, sel) => page.evaluate((s) => { const el = document.querySelector(s); if (!el) return null; const r = el.getBoundingClientRect(); return { x: r.left, y: r.top, w: r.width, h: r.height, cx: r.left + r.width / 2, cy: r.top + r.height / 2 }; }, sel);
const calm = (page) => page.waitForFunction(() => !document.querySelector(".toast"), { timeout: 8000 }); // the notices have gone
const toasts = (page) => page.evaluate(() => [...document.querySelectorAll(".toast")].map((t) => t.textContent));
async function openChat(page) {
  if (!(await page.evaluate(() => { const p = document.querySelector(".msgs"); return !!p && p.checkVisibility(); }))) await page.click(".tools > button.tgl");
  await page.waitForFunction(() => document.querySelector(".msgs").checkVisibility() && document.querySelectorAll(".bub").length > 0);
  await sleep(120);
}
const closeChat = (page) => page.click('.chatw button[aria-label="채팅 닫기"]');
async function sendChatLine(page, text) { await page.click(".dfoot input"); await page.type(".dfoot input", text); await page.keyboard.press("Enter"); }
/** Drags the chat bubble `mid` to a screen point; reports what the page showed just before the drop. */
async function dragBubble(page, mid, to, opts = {}) {
  const box = await rectOf(page, `.bub[data-mid="${mid}"]`);
  const from = { x: Math.round(box.x + Math.min(24, box.w / 2)), y: Math.round(box.cy) };
  await page.mouse.move(from.x, from.y);
  await page.mouse.down();
  if (opts.shift) await page.keyboard.down("Shift");
  await page.mouse.move(from.x - 14, from.y + 8, { steps: 3 });
  await page.mouse.move(to.x, to.y, { steps: 14 });
  await sleep(60);
  const seen = await page.evaluate(() => {
    const g = document.querySelector(".dghost"), q = (s) => { const el = document.querySelector(s); return el ? el.textContent : null; }, drop = document.querySelector(".card.drop"), cross = document.querySelector(".dropx");
    return { ghost: !!g && g.checkVisibility(), mode: g ? g.className.replace("dghost", "").trim() : null, snippet: q(".dghost .gb"), hint: q(".dghost .gh"), card: drop ? drop.dataset.id : null,
      cross: cross ? cross.className : null, crossAt: cross ? [cross.getBoundingClientRect().left, cross.getBoundingClientRect().top] : null, nodrop: document.body.classList.contains("nodrop") };
  });
  if (opts.hold) await opts.hold();
  await page.mouse.up();
  if (opts.shift) await page.keyboard.up("Shift");
  await sleep(150);
  return seen;
}

/* ---- the screen checks ---- */
/** Runs in the page: what is drawn, measured. */
function collect() {
  const out = { clipped: [], overlap: [], spill: [], pure: [], texts: [], theme: document.documentElement.dataset.theme, doc: [document.documentElement.scrollWidth, document.documentElement.scrollHeight, innerWidth, innerHeight], csp: window.__csp || [] };
  const vw = innerWidth, vh = innerHeight;
  const hit = document.createElement("style"); // so that hit-testing lists everything at a point, also the pieces that ignore the pointer
  hit.textContent = "* { pointer-events: auto !important; }";
  document.head.appendChild(hit);
  /** Whether an element draws anything of its own where it lies (an empty see-through container does not). */
  const paints = (e) => {
    if (e instanceof SVGElement) return e instanceof SVGGeometryElement || e.tagName === "text" || e.tagName === "tspan";
    if (/^(IMG|CANVAS|VIDEO)$/.test(e.tagName)) return true;
    const s = getComputedStyle(e);
    return s.backgroundImage !== "none" || rgba(s.backgroundColor)[3] > 0.02 || [...e.childNodes].some((n) => n.nodeType === 3 && n.nodeValue.trim());
  };
  const name = (el) => { const parts = []; for (let e = el; e && e !== document.body && parts.length < 4; e = e.parentElement) parts.unshift(e.tagName.toLowerCase() + (e.id ? "#" + e.id : "") + (typeof e.className === "string" && e.className.trim() ? "." + e.className.trim().split(/\s+/).join(".") : "")); return parts.join(" > "); };
  const shown = (el) => { const r = el.getBoundingClientRect(); return r.width >= 1 && r.height >= 1 && el.checkVisibility({ checkOpacity: true, checkVisibilityCSS: true }); };
  const said = (el) => (el.textContent || "").replace(/\s+/g, " ").trim().slice(0, 36);
  const ctx = document.createElement("canvas").getContext("2d");
  const rgba = (v) => { ctx.fillStyle = "#010203"; ctx.fillStyle = v; const s = ctx.fillStyle; if (s[0] === "#") return [parseInt(s.slice(1, 3), 16), parseInt(s.slice(3, 5), 16), parseInt(s.slice(5, 7), 16), 1]; const m = s.match(/[\d.]+/g).map(Number); return [m[0], m[1], m[2], m[3] ?? 1]; };
  // pure white or black anywhere a colour is painted: rgb()/rgba() and the color(srgb …) form of color-mix() results
  const pureIn = (v) => {
    if (!v || v === "none") return null;
    for (const m of v.matchAll(/rgba?\((\d+), (\d+), (\d+)(?:, ([\d.]+))?\)/g)) if (m[1] === m[2] && m[2] === m[3] && (m[1] === "0" || m[1] === "255") && (m[4] === undefined || +m[4] > 0)) return m[0];
    for (const m of v.matchAll(/color\(srgb ([\d.]+) ([\d.]+) ([\d.]+)(?: \/ ([\d.]+))?\)/g)) if (m[1] === m[2] && m[2] === m[3] && (+m[1] === 0 || +m[1] === 1) && (m[4] === undefined || +m[4] > 0)) return m[0];
    return null;
  };
  const paint = (el, cs, tag, hasText) => {
    const note = (prop, v) => { const hit = pureIn(v); if (hit) out.pure.push(`${tag} { ${prop}: ${hit} }`); };
    if (el instanceof SVGElement) {
      if (el instanceof SVGGeometryElement || el.tagName === "text" || el.tagName === "tspan") { note("fill", cs.fill); note("stroke", cs.stroke); }
      return;
    }
    if (hasText) note("color", cs.color);
    note("background-color", cs.backgroundColor); note("background-image", cs.backgroundImage); note("box-shadow", cs.boxShadow); note("text-shadow", cs.textShadow);
    for (const side of ["Top", "Right", "Bottom", "Left"]) if (parseFloat(cs["border" + side + "Width"]) > 0 && cs["border" + side + "Style"] !== "none") note("border-" + side.toLowerCase() + "-color", cs["border" + side + "Color"]);
    if (cs.outlineStyle !== "none" && parseFloat(cs.outlineWidth) > 0) note("outline-color", cs.outlineColor);
    if (cs.textDecorationLine !== "none") note("text-decoration-color", cs.textDecorationColor);
  };
  const rotated = (el) => !!el.closest('.card[style*="rotate"], .stampv');
  const all = [...document.body.querySelectorAll("*")].filter((el) => !/^(SCRIPT|STYLE|DEFS|FILTER|FECOLORMATRIX)$/i.test(el.tagName) && shown(el));
  for (const el of all) {
    const cs = getComputedStyle(el), tag = name(el);
    const hasText = [...el.childNodes].some((n) => n.nodeType === 3 && n.nodeValue.trim());
    paint(el, cs, tag, hasText || el.matches("input, textarea"));
    for (const pseudo of ["::before", "::after"]) { const ps = getComputedStyle(el, pseudo); if (ps.content !== "none" && ps.display !== "none") paint(el, ps, tag + pseudo, ps.content !== '""'); }
    if (el instanceof SVGElement) continue;
    // text cut off by its own box. Left out: the board view itself (an endless surface seen through the plate), art
    // (pictures are cropped to cover) and boxes that scroll.
    const cx = /hidden|clip/.test(cs.overflowX) && el.scrollWidth > el.clientWidth + 1, cy = /hidden|clip/.test(cs.overflowY) && el.scrollHeight > el.clientHeight + 1;
    if ((cx || cy) && !el.matches("html, body, .plate, .plate > .grid, .world, .layer") && !el.closest("[data-art]") && !rotated(el)) out.clipped.push(`${tag}  content ${el.scrollWidth}x${el.scrollHeight} in ${el.clientWidth}x${el.clientHeight}  "${said(el)}"`);
    // children of a row or a grid that run into each other, or out of it
    if (/flex|grid/.test(cs.display) && !rotated(el) && !el.closest("[data-art]") && !el.matches(".avs")) {
      const kids = [...el.children].filter((k) => !(k instanceof SVGElement && k.closest("svg") !== k) && shown(k) && /static|relative/.test(getComputedStyle(k).position));
      const rs = kids.map((k) => k.getBoundingClientRect()), box = el.getBoundingClientRect(), scrolls = /auto|scroll|hidden|clip/.test(cs.overflowX + cs.overflowY);
      for (let i = 0; i < rs.length; i++) {
        for (let j = i + 1; j < rs.length; j++) if (Math.min(rs[i].right, rs[j].right) - Math.max(rs[i].left, rs[j].left) > 1 && Math.min(rs[i].bottom, rs[j].bottom) - Math.max(rs[i].top, rs[j].top) > 1) out.overlap.push(`${name(kids[i])}  over  ${name(kids[j])}  "${said(kids[i])}" / "${said(kids[j])}"`);
        if (!scrolls && (rs[i].left < box.left - 1 || rs[i].right > box.right + 1 || rs[i].top < box.top - 1 || rs[i].bottom > box.bottom + 1)) out.spill.push(`${name(kids[i])}  out of its row  "${said(kids[i])}"`);
      }
    }
  }
  // the floating pieces of the screen must not sit on each other
  const floats = [...document.querySelectorAll(".isle, .workc, .chatw, header.hd, .pop, .toast")].filter(shown);
  for (let i = 0; i < floats.length; i++) for (let j = i + 1; j < floats.length; j++) {
    const a = floats[i].getBoundingClientRect(), b = floats[j].getBoundingClientRect();
    if (floats[i].contains(floats[j]) || floats[j].contains(floats[i])) continue;
    if (Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 1) out.overlap.push(`${name(floats[i])}  over  ${name(floats[j])}`);
  }
  // every piece of text: where it is, its colour, and whether it stays inside the box it belongs to
  const clipBox = (el) => { let x0 = 0, y0 = 0, x1 = vw, y1 = vh; for (let e = el; e && e !== document.documentElement; e = e.parentElement) { const s = getComputedStyle(e); if (/hidden|clip|auto|scroll/.test(s.overflowX + s.overflowY)) { const r = e.getBoundingClientRect(); x0 = Math.max(x0, r.left); y0 = Math.max(y0, r.top); x1 = Math.min(x1, r.right); y1 = Math.min(y1, r.bottom); } } return [x0, y0, x1, y1]; };
  const opacityOf = (el) => { let o = 1; for (let e = el; e; e = e.parentElement) o *= parseFloat(getComputedStyle(e).opacity); return o; };
  const addText = (el, r, text, color, kind) => {
    const [x0, y0, x1, y1] = clipBox(el), x = Math.max(r.left, x0), y = Math.max(r.top, y0), w = Math.min(r.right, x1) - x, h = Math.min(r.bottom, y1) - y;
    if (w < 3 || h < 3) return;
    for (const k of [0.1, 0.3, 0.5, 0.7, 0.9]) { // something else is drawn over it, or over a part of it: its colours cannot be read from the picture
      const top = document.elementsFromPoint(x + w * k, y + h / 2).find((e) => e === el || paints(e));
      if (!top || !(top === el || el.contains(top) || top.contains(el))) return;
    }
    const home = el.closest(".card, .workc, .chatw, .gcard, header.hd, .isle, .pop, .gb, .gh, .bub");
    if (home && !rotated(el) && !el.closest("[data-art]")) { const b = home.getBoundingClientRect(); if (r.left < b.left - 1.5 || r.right > b.right + 1.5 || r.top < b.top - 1.5 || r.bottom > b.bottom + 1.5) out.spill.push(`${name(el)}  out of ${home.className || home.tagName}  "${text.slice(0, 36)}"`); }
    const c = rgba(color);
    out.texts.push({ text: text.slice(0, 36), at: name(el), x: Math.round(x), y: Math.round(y), w: Math.round(w), h: Math.round(h), color: [c[0], c[1], c[2], c[3] * opacityOf(el)], kind,
      skip: el.closest("[data-art]") ? "art" : el.closest(":disabled, [aria-disabled='true']") ? "disabled" : null });
  };
  const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
  for (let n; (n = walker.nextNode()); ) {
    const text = n.nodeValue.replace(/\s+/g, " ").trim(), el = n.parentElement;
    if (!text || !el || /^(SCRIPT|STYLE)$/.test(el.tagName) || !shown(el)) continue;
    const range = document.createRange();
    range.selectNodeContents(n);
    const cs = getComputedStyle(el);
    for (const r of range.getClientRects()) if (r.width >= 2 && r.height >= 2) addText(el, r, text, el instanceof SVGElement ? cs.fill : cs.color, "text");
  }
  for (const el of document.querySelectorAll("input:not([type=file]):not([type=range]), textarea")) {
    if (!shown(el)) continue;
    const r = el.getBoundingClientRect(), cs = getComputedStyle(el), pad = { left: r.left + parseFloat(cs.paddingLeft), right: r.right - parseFloat(cs.paddingRight), top: r.top + 2, bottom: r.bottom - 2, width: 9, height: 9 };
    if (el.value) addText(el, pad, el.type === "password" ? "(password)" : el.value, cs.color, "value");
    else if (el.placeholder) addText(el, pad, el.placeholder, getComputedStyle(el, "::placeholder").color, "placeholder");
  }
  const attrs = [];
  for (const el of document.body.querySelectorAll("[title], [aria-label], [placeholder], [alt]")) for (const a of ["title", "aria-label", "placeholder", "alt"]) if (el.getAttribute(a)) attrs.push(el.getAttribute(a));
  out.words = document.body.innerText + "\n" + attrs.join("\n") + "\n" + document.title;
  hit.remove();
  return out;
}
const lum = (c) => { const f = (v) => { v /= 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
const ratio = (a, b) => { const x = lum(a), y = lum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
// Words the viewer's own copy avoids. Other products' and private names are caught where every committed line is read
// before a push, so this list does not repeat them.
const FORBIDDEN = /캔버스|스튜디오|랩|lorem|ipsum/gi;
const HAEYO = /[가-힣]*(?:요|죠)(?![가-힣])/g, HAEYO_NOUNS = /(?:필요|개요|주요|중요|수요|소요|강요|동요|불필요)$/;
function wording(text) {
  const bad = [...(text.match(FORBIDDEN) || [])];
  for (const m of text.match(HAEYO) || []) if (!HAEYO_NOUNS.test(m)) bad.push(m);
  return [...new Set(bad)];
}
/** One screen state: a screenshot in the folder, then every screen rule against it. `fewest` lowers the count of
    measured texts expected of a live board, for a screen whose text is mostly in controls that are off (not measured). */
async function qa(page, label, theme, fewest) {
  await sleep(350); // transitions over
  const shot = Buffer.from(await page.screenshot({ type: "png" }));
  writeFileSync(join(SHOTS, label + ".png"), shot);
  const png = readPng(shot), d = await page.evaluate(collect), px = png.data, problems = [];
  const atLeast = (await page.evaluate(() => !document.querySelector("#app").hidden)) ? fewest || 60 : 4; // a guard against a check that measures nothing
  let white = 0, black = 0, first = null;
  for (let i = 0; i < px.length; i += 4) {
    const v = px[i];
    if ((v === 255 || v === 0) && px[i + 1] === v && px[i + 2] === v) { if (v) white++; else black++; if (!first) first = `${(i / 4) % png.width},${Math.floor(i / 4 / png.width)}`; }
  }
  if (white || black) problems.push(`pure pixels: ${white} white, ${black} black (first at ${first})`);
  if (d.theme !== theme) problems.push(`theme is ${d.theme}, expected ${theme}`);
  if (d.pure.length) problems.push(`pure colours in computed styles (${d.pure.length}):\n  ` + [...new Set(d.pure)].slice(0, 8).join("\n  "));
  if (d.doc[0] > d.doc[2] || d.doc[1] > d.doc[3]) problems.push(`the page scrolls: ${d.doc[0]}x${d.doc[1]} in ${d.doc[2]}x${d.doc[3]}`);
  for (const [what, list] of [["clipped text", d.clipped], ["overlap", d.overlap], ["out of its box", d.spill]]) if (list.length) problems.push(`${what} (${list.length}):\n  ` + [...new Set(list)].slice(0, 8).join("\n  "));
  if (d.csp.length) problems.push("CSP violations: " + [...new Set(d.csp)].join(", "));
  let min = Infinity, count = 0;
  const low = [];
  for (const t of d.texts) {
    if (t.skip) continue;
    const seen = new Map();
    let best = 0, mode = 0;
    for (let y = Math.max(0, t.y); y < Math.min(png.height, t.y + t.h); y++) for (let x = Math.max(0, t.x); x < Math.min(png.width, t.x + t.w); x++) {
      const o = (y * png.width + x) * 4, k = (px[o] << 16) | (px[o + 1] << 8) | px[o + 2], n = (seen.get(k) || 0) + 1;
      seen.set(k, n);
      if (n > best) { best = n; mode = k; }
    }
    if (!best) continue;
    const bg = [(mode >> 16) & 255, (mode >> 8) & 255, mode & 255], a = Math.min(1, t.color[3]), fg = [0, 1, 2].map((i) => t.color[i] * a + bg[i] * (1 - a)), c = ratio(fg, bg);
    count++;
    if (c < min) min = c;
    if (c < 4.5) low.push(`${c.toFixed(2)}:1  "${t.text}"  ${t.kind}  ${t.at}`);
  }
  if (count < atLeast) problems.push(`only ${count} texts were measured, expected at least ${atLeast}`);
  if (low.length) problems.push(`contrast under 4.5:1 (${low.length}):\n  ` + [...new Set(low)].slice(0, 10).join("\n  "));
  const words = wording(d.words);
  if (words.length) problems.push("wording: " + words.join(", "));
  ok(`[${label}] screen: pixels, computed colours, contrast, overflow, overlap, clipping, wording`, !problems.length, problems.length ? problems.join("\n") : `${theme}, contrast min ${min.toFixed(2)}:1 over ${count} texts`);
}
function quiet(name, host, log, key) {
  const foreign = log.requests.filter((u) => !u.startsWith(host.origin + "/") && !u.startsWith("blob:") && !u.startsWith("data:"));
  const odd = log.requests.filter((u) => u.startsWith(host.origin + "/") && !/^\/(b\/|blob\/)/.test(u.slice(host.origin.length)));
  ok(`[${name}] no console or page errors`, !log.errors.length, log.errors.slice(0, 6).join("\n"));
  ok(`[${name}] no request leaves the host`, !foreign.length && !odd.length, [...foreign, ...odd].slice(0, 6).join("\n") || `${log.requests.length} requests, all to the host or blob:`);
  const forms = [b64url(key), key.toString("base64"), key.toString("hex")];
  const leaks = [];
  for (const f of forms) {
    if (host.http.some((h) => h.url.includes(f) || JSON.stringify(h.headers).includes(f))) leaks.push("an HTTP request");
    if (host.raw.some((t) => t.includes(f))) leaks.push("a WebSocket frame");
    if (log.all.some((t) => t.includes(f))) leaks.push("the console");
  }
  ok(`[${name}] the key is in no request, no frame and no console line`, !leaks.length, leaks.join(", ") || `${host.http.length} HTTP requests, ${host.raw.length} frames`);
}
let lastPage = null;
async function scenario(name, fn) {
  try { await fn(); } catch (e) {
    let where = "";
    try { await lastPage.screenshot({ path: join(SHOTS, "failed-" + name.replace(/\s+/g, "-") + ".png") }); where = "\ngate: " + (await gateTitle(lastPage)) + " | floating: " + (await lastPage.evaluate(() => [...document.querySelector("#float").children].map((c) => c.className + ":" + c.textContent.slice(0, 40)).join(" ; "))); } catch { /* the page is gone */ }
    ok(`[${name}] ran to the end`, false, (e && e.stack ? e.stack.split("\n").slice(0, 3).join("\n") : String(e)) + where);
  }
}

/* ---- run ---- */
const html = readFileSync(join(here, "viewer.html"), "utf8");
console.log("Bloom board web viewer: verification");
console.log("screenshots: " + SHOTS);
{
  let current = "";
  try { current = execFileSync(process.execPath, [join(here, "build_viewer.mjs"), "--check"], { encoding: "utf8" }).trim(); } catch (e) { current = ""; }
  ok("viewer.html is what the sources build", /is current/.test(current), current || "run node build_viewer.mjs");
  const bytes = Buffer.byteLength(html);
  const outside = html.match(/https?:\/\/(?!www\.w3\.org\/)[a-z0-9-]+\.[a-z]{2,}[^\s"'`)]*/gi) || [];
  ok("one file, nothing loaded from elsewhere", !/<link[^>]+href=["'](?!data:)|<script[^>]+src=|@import|url\(\s*["']?(?:https?:)?\/\//i.test(html) && !outside.length, outside.slice(0, 4).join(" ") || `${bytes} bytes (${(bytes / 1024).toFixed(1)} KB)`);
  const said = wording(html), personal = html.match(/[\w.+-]+@(?!example\.(?:com|org|net)\b)[\w-]+\.[a-z]{2,}|[A-Za-z]:\\Users|\/Users\/|\/home\/\w+/g) || []; // example.com and its kin are no one's address
  ok("source wording: no forbidden term, no 해요체, no personal detail", !said.length && !personal.length, [...said, ...personal].slice(0, 8).join(", "));
  const pure = html.match(/#(?:fff|ffffff|000|000000)\b(?!["'][^\n]{0,80}inkHex)|rgba?\(\s*(?:0\s*,\s*0\s*,\s*0|255\s*,\s*255\s*,\s*255)\s*[,)]|\b(?:white|black)\s*[;})]/gi) || [];
  ok("source colours: no pure white or black", !pure.length, pure.slice(0, 6).join(" "));
  ok("the key is never logged: no console call in the page", !/\bconsole\s*\.\s*\w+\s*\(/.test(html));
  // the page under `script-src 'nonce-…'`: one bare <script> tag for the host to stamp, and no script anywhere else
  const markup = html.replace(/<script>[\s\S]*<\/script>/, "").replace(/<style>[\s\S]*<\/style>/, "");
  const stamped = stampNonce(html, "N0nce");
  ok("one bare <script> tag that takes the response's nonce; no on…= attribute and no javascript: address in the markup or the script",
    html.split("<script>").length === 2 && (html.match(/<script\b/gi) || []).length === 1 && (stamped.match(/<script nonce="N0nce">/g) || []).length === 1 && !stamped.includes("<script>")
      && !/\son[a-z]+\s*=/i.test(markup) && !/\bjavascript:/i.test(html) && !/setAttribute\(\s*["'`]on/i.test(html) && !/<[a-z][^<>]*\son[a-z]+\s*=\s*["'`]/i.test(html));
}

/* ---- a rejection bypasses the inbound queue; the answer already being opened belongs to the old socket ---- */
{
  const source = ["00-util.js", "10-crypto.js", "20-model.js", "30-net.js"].map((f) => readFileSync(join(here, "src", "js", f), "utf8")).join("\n");
  const session = new Function("reply", "addEventListener", "requestAnimationFrame", "onLive",
    `"use strict";\n${source}\nopen = () => reply; return { S, onFrame };`);
  const bytes = new TextEncoder().encode('{"board":{"meta":{"id":"test"},"items":[]}}');
  for (const action of ["stop", "reconnect", "failure", "current"]) {
    const { S, onFrame } = session(action === "failure" ? Promise.reject(new Error("stale")) : Promise.resolve(bytes), () => {}, () => {}, () => {});
    Object.assign(S, { phase: "opening", ws: { close() {} }, key: {}, boardId: "test" });
    const opening = onFrame({ type: "ciphertext", channel: "snapshot", from: "host", data: "AA==" });
    if (action === "stop") await onFrame({ type: "rejected", reason: "share-stopped" });
    if (action === "reconnect" || action === "failure") { S.ws = { close() {} }; S.phase = "waiting"; }
    await opening;
    ok("a late snapshot belongs to its socket: " + action, S.phase === (action === "current" ? "live" : action === "stop" ? "ended" : "waiting"), S.phase);
  }
}

/* ---- the model's rules, on the source itself (src/js run in Node; viewer.html is these files, checked above) ---- */
{
  const source = ["00-util.js", "10-crypto.js", "20-model.js", "40-color.js"].map((f) => readFileSync(join(here, "src", "js", f), "utf8")).join("\n");
  const M = new Function(`"use strict";\n${source}\nreturn { parseWire, toBig, isField, Reducer, tokenScale, toHex, dict };`)();
  const clean = () => Object.prototype.signal === undefined && ({}).signal === undefined && !("signal" in {}) && [].signal === undefined;
  // clock values past 2^53, with and without spaces round the colon
  const spaced = M.parseWire('{ "opId" : "a" , "hlc" : 117768192000000001 , "note" : "\\"hlc\\": 117768192000000009," , "clocks" : { "x" : { "fields" : { "f" : { "h":\t117768192000000003\n, "a" : "host" } } } } }');
  const tight = M.parseWire('{"hlc":117768192000000001,"h":117768192000000003}');
  ok("parseWire keeps an 18-digit clock exact with spaces round the colon (\"hlc\" : 117768192000000001), and leaves the same text inside a string alone",
    M.toBig(spaced.hlc) === 117768192000000001n && M.toBig(spaced.clocks.x.fields.f.h) === 117768192000000003n && spaced.note === '"hlc": 117768192000000009,' && M.toBig(tight.hlc) === 117768192000000001n && M.toBig(tight.h) === 117768192000000003n,
    `hlc ${M.toBig(spaced.hlc)}, h ${M.toBig(spaced.clocks.x.fields.f.h)} (as a JS number it would be ${Number("117768192000000001")})`);
  // field names that reach a prototype
  const bad = ["__proto__", "__proto__.signal", "sticky.__proto__", "constructor", "constructor.prototype", "prototype.x", "x.Prototype", "__PROTO__.signal", "Constructor"], good = ["x", "sticky.text", "frameId", "protocol", "sticky.constructors"];
  ok("isField refuses every name with a __proto__, prototype or constructor part (any case) and keeps ordinary ones", bad.every((f) => !M.isField(f)) && good.every((f) => M.isField(f)), bad.filter((f) => M.isField(f)).concat(good.filter((f) => !M.isField(f))).join(", "));
  const item = (id, more) => ({ id, kind: "Sticky", x: 0, y: 0, w: 200, h: 100, z: 1, createdAt: 1, sticky: { text: "t" }, ...more });
  const doc = JSON.parse('{"meta":{"id":"b1","title":"T"},"items":[' + JSON.stringify(item("i1")) + ',{"id":"i2","kind":"Sticky","x":0,"y":0,"w":200,"h":100,"z":2,"createdAt":2,"__proto__":{"signal":1},"sticky":{"text":"t2","__proto__":{"signal":1},"constructor":{"prototype":{"signal":1}}}}],'
    + '"clocks":{"i1":{"kind":"Item","fields":{"__proto__.signal":{"h":5,"a":"host"},"constructor":{"h":5,"a":"host"}},"extra":{"__proto__.signal":1,"__proto__":{"signal":1}}},"ghost":{"kind":"Item","hidden":{"__proto__.signal":1,"__proto__":{"signal":1}}},"__proto__":{"kind":"Item","hidden":{"signal":1}}}}');
  const R = new M.Reducer(doc);
  let n = 0;
  const op = (kind, targetId, field, value) => ({ opId: "op" + ++n, hlc: BigInt(1000 + n), actorId: "guest", targetId, kind, field, value });
  for (const [field, value] of [["__proto__.signal", 1], ["__proto__", { signal: 1 }], ["sticky.__proto__", { signal: 1 }], ["constructor.prototype", { signal: 1 }], ["prototype.signal", 1], ["__PROTO__.signal", 1]]) R.apply(op("SetField", "i1", field, value));
  R.apply(op("UpsertItem", "i3", null, JSON.parse('{"id":"i3","kind":"Sticky","x":1,"y":1,"w":200,"h":100,"z":3,"createdAt":3,"__proto__":{"signal":1},"sticky":{"text":"t3","__proto__":{"signal":1}}}')));
  R.apply(op("SetField", "__proto__", "signal", 1));
  R.apply(op("SetField", "i1", "sticky.text", "kept"));
  const view = R.view(), i1 = view.byId.get("i1"), i3 = view.byId.get("i3");
  ok("SetField(\"__proto__.signal\", 1) and its kin (ops, an upserted object's keys, a snapshot's clocks) write nothing: Object.prototype.signal stays undefined, and the fields beside them are kept",
    clean() && i1 && i1.sticky.text === "kept" && i3 && i3.sticky.text === "t3" && view.byId.get("i2").sticky.text === "t2" && Object.getPrototypeOf(i1.sticky) === null && [i1, i3, i1.sticky, i3.sticky].every((o) => Object.keys(o).every((k) => !/^(__proto__|prototype|constructor)$/i.test(k)) && o.signal === undefined),
    `Object.prototype.signal = ${String(Object.prototype.signal)}; card fields: ${Object.keys(i1 || {}).join(" ")}`);
  delete Object.prototype.signal; // so that a failure above does not colour the checks below
  // an op kind that is only a name objects inherit
  const before = R.view().items.length;
  const took = ["constructor", "__proto__", "toString", "hasOwnProperty", "valueOf"].map((kind) => R.apply(op(kind, "i1", null, undefined)));
  ok("an op whose kind is a name every object inherits (constructor, toString, …) is no op: nothing is deleted", took.every((t) => t === false) && R.view().items.length === before && !!R.view().byId.get("i1"));
  // markup stuck to a card that is gone
  const stroke = (id, to) => ({ id, tool: "Pen", points: [{ x: 1, y: 1 }, { x: 2, y: 2 }], createdAt: 1, ...(to ? { attachedToItemId: to } : {}) });
  const G = new M.Reducer({ meta: { id: "b2" }, items: [item("live"), item("dead", { deletedAt: 9 })],
    strokes: [stroke("k-live", "live"), stroke("k-dead", "dead"), stroke("k-none", "nowhere"), stroke("k-free")],
    stamps: [{ id: "s-live", stampKind: "star", x: 0, y: 0, attachedToItemId: "live" }, { id: "s-dead", stampKind: "star", x: 0, y: 0, attachedToItemId: "dead" }],
    comments: [{ id: "c-live", x: 0, y: 0, text: "a", targetItemId: "live" }, { id: "c-dead", x: 0, y: 0, text: "b", targetItemId: "dead" }, { id: "c-free", x: 0, y: 0, text: "c" }] });
  const ids = (v) => [...v.strokes, ...v.stamps, ...v.comments].map((o) => o.id).sort().join(" ");
  const shownBefore = ids(G.view());
  G.apply({ opId: "del", hlc: 99n << 16n, actorId: "host", targetId: "live", kind: "DeleteItem" });
  ok("CardGone: markup stuck to a deleted or missing card is not in the view; markup stuck to a live card or to nothing is, until its card is deleted",
    shownBefore === "c-free c-live k-free k-live s-live" && ids(G.view()) === "c-free k-free", `before: ${shownBefore}; after the card is deleted: ${ids(G.view())}`);
  // a colour token whose colours were picked, not made from one seed
  const five = ["#E27896", "#F8D696", "#EDA796", "#1F2336", "#B2D05C"], steps = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];
  const picked = M.tokenScale({ sourceMode: "Selection", seedHex: five[0], scaleSteps: steps, paletteHex: five }), framed = M.tokenScale({ sourceMode: "Frame", seedHex: "", paletteHex: [...five, "not a colour"] });
  const seeded = M.tokenScale({ sourceMode: "Seed", seedHex: five[0], scaleSteps: steps, paletteHex: five }), bare = M.tokenScale({ sourceMode: "Selection", seedHex: five[0], paletteHex: [] }), odd = M.tokenScale({ sourceMode: "constructor", seedHex: five[0], paletteHex: five });
  ok("a colour token taken from a selection or a frame keeps its own colours (paletteHex as it is); only a seed token, or one with no colours, gets the 11-step scale",
    picked.palette && picked.colors.map(M.toHex).join() === five.join() && picked.steps.join() === "1,2,3,4,5" && picked.seedIndex === 0 && framed.colors.map(M.toHex).join() === five.join() && framed.seedIndex === -1
      && !seeded.palette && seeded.colors.length === 11 && !bare.palette && bare.colors.length === 11 && odd.colors.map(M.toHex).join() === five.join(),
    `selection: ${picked.colors.map(M.toHex).join(" ")}; seed: ${seeded.colors.length} steps`);
  const table = M.dict({ a: 1 });
  ok("lookup tables have no prototype: a key from the wire finds only what was put there", table.a === 1 && table.constructor === undefined && table.toString === undefined && table.__proto__ === undefined && Object.isFrozen(table));
}

/* ---- live cards: the OpenUI Lang fixtures against the core as viewer.html carries it ---- */
{
  const r = runOpenUiFixtures(loadOpenUi(html));
  ok(`OpenUI fixtures in Node: level 1 ${r.level1Passed}/${r.level1Total}, level 2 ${r.level2Passed}/${r.level2Total}, ${r.skipped.length} skipped (skips.json)`,
    r.failures.length === 0 && r.level1Total > 0 && r.level2Total > 0, r.failures.slice(0, 6).join("\n"));
  const v = runBloomVectors(loadBloomOpenUi(html));
  ok(`Bloom's OpenUI vectors in Node: level 1 ${v.level1Passed}/${v.level1Total}, level 2 ${v.level2Passed}/${v.level2Total}`,
    v.failures.length === 0 && v.level1Total > 0 && v.level2Total > 0, v.failures.slice(0, 6).join("\n"));
  const k = runChartVectors(loadLiveCardCharts(html), join(here, "..", "Charts", "Vectors"));
  ok(`chart and table vectors in Node: ${k.totalPassed}/${k.totalCases} cases in ${k.files.length} files`,
    k.failures.length === 0 && k.totalCases > 0, k.failures.slice(0, 6).join("\n"));
}

const browser = await puppeteer.launch({ executablePath: findBrowser(), headless: true, args: ["--font-render-hinting=none", "--force-color-profile=srgb", "--hide-scrollbars", "--no-first-run"] });
const hosts = [];
try {
  /* A. a view link behind a PIN and the waiting room; reviewing off */
  await scenario("view link", async () => {
    const host = await startHost(html, { pin: "4821", requireApproval: true, perms: { allowViewReview: false, allowViewCursor: false, allowViewChat: true } });
    hosts.push(host);
    const B = host.board, link = host.link("view"), { page, log } = await openGuest(browser, host, link, "dark");
    const served = host.http[0];
    ok("[view link] the page request carries no key and the address keeps none", !served.url.includes("#") && !served.url.includes(b64url(host.key)) && (await page.evaluate(() => location.hash === "" && !location.href.includes("#"))), await page.evaluate(() => location.pathname + location.search.replace(/t=.*/, "t=…")));
    ok("[view link] served under the host's CSP with no violation", (await page.evaluate(() => window.__csp.length)) === 0, CSP.slice(0, 52) + "…");
    await page.waitForSelector("#nick");
    await qa(page, "01-join-dark", "dark");
    await joinAs(page, "민서");
    await waitGate(page, "PIN 입력");
    await qa(page, "02-pin-dark", "dark");
    await typePin(page, "0000");
    await page.waitForFunction(() => /PIN이 맞지 않습니다/.test(document.querySelector("#gate .err")?.textContent || ""));
    ok("[view link] a wrong PIN is refused with the tries left", (await gateTitle(page)) === "PIN 입력", await page.evaluate(() => document.querySelector("#gate .err").textContent));
    await typePin(page, "4821");
    await waitGate(page, "호스트 승인을 기다리는 중입니다");
    const me = host.only();
    const got = host.sent.filter((s) => s.clientId === me.id);
    ok("[view link] waiting room: 호스트 승인을 기다리는 중입니다, and nothing of the board has been sent or drawn", got.every((s) => s.type === "waiting" || s.type === "error") && !host.http.some((h) => h.url.startsWith("/blob/")) && (await page.evaluate(() => document.querySelector("#app").hidden && !document.querySelector(".card, .bub"))),
      `frames to this guest so far: ${got.map((s) => s.type).join(", ")}`);
    await qa(page, "03-waiting-dark", "dark");
    host.approve(me.id);
    await waitLive(page, B.count);
    const snap = host.sent.filter((s) => s.clientId === me.id && s.channel === "snapshot").length;
    ok("[view link] approved: the snapshot sealed with AAD \"<boardId>:snapshot\" opens in WebCrypto and all cards are drawn", snap === 1 && (await page.evaluate(() => document.querySelectorAll(".card").length)) === B.count,
      `${B.count} cards, kinds: ` + (await page.evaluate(() => [...new Set([...document.querySelectorAll(".card")].map((c) => c.dataset.kind))].join(" "))));
    const head = await page.evaluate(() => ({ title: document.querySelector(".hd .ttl").textContent, lock: document.querySelector(".hd .e2e").textContent, role: document.querySelector(".hd .badge").textContent, tools: [...document.querySelectorAll(".tools .tool")].map((b) => b.dataset.tool).join(" "), ro: document.querySelector(".tools .lock")?.textContent,
      h: document.querySelector("header.hd").getBoundingClientRect().height, dock: !!document.querySelector(".dockp"), work: document.querySelector(".workc").hidden, zoom: document.querySelector(".zv").textContent }));
    ok("[view link] header 40px, lock pill 종단간 암호화, badge 보기, no dock and no work card with nothing selected, tools select and hand only", head.h === 40 && head.lock === "종단간 암호화" && head.role === "보기" && !head.dock && head.work && head.tools === "select hand" && head.ro === "보기 전용" && head.title === "여름 시즌 브랜딩 시안", JSON.stringify(head));
    // the 10.5 MB picture: two sealed chunks, each asked for with the ticket, then checked against its SHA-256 name
    const chunks = host.http.filter((h) => h.url.startsWith(`/blob/${B.hero}/`));
    const heroImg = await page.evaluate((id) => { const i = document.querySelector(`.card[data-id="${id}"] img`); return { w: i.naturalWidth, h: i.naturalHeight, src: i.src.slice(0, 5) }; }, B.ids.img);
    ok("[view link] chunked file: /blob/<sha256>/0 and /1 with X-Bloom-Ticket, opened with AAD \"<boardId>:blob:<sha256>:<i>\", SHA-256 checked, shown from a blob: URL",
      chunks.length === 2 && chunks.every((c, i) => c.status === 200 && c.url.startsWith(`/blob/${B.hero}/${i}?`) && c.headers["x-bloom-ticket"] === me.ticket && c.url.includes("t=" + host.viewToken) && c.url.includes("cid=" + me.id)) && heroImg.w === 1920 && heroImg.h === 1830 && heroImg.src === "blob:",
      `${chunks.length} chunks of ${B.blobs.get(B.hero).length} bytes, picture ${heroImg.w}x${heroImg.h}`);
    if (B.font) ok("[view link] a board font file is opened and used under the CSP (FontFace from bytes)", await page.evaluate((n) => document.fonts.check(`16px "${n}"`) && [...document.fonts].some((f) => f.family.replace(/"/g, "") === n && f.status === "loaded"), "bloom-" + B.font.slice(0, 16)));
    // the work card beside the selection
    await page.mouse.click(...Object.values(await rectOf(page, `.card[data-id="${B.ids.color}"] .chead`)).slice(4, 6));
    await page.waitForFunction((id) => document.querySelector(`.card[data-id="${id}"]`).classList.contains("sel"), {}, B.ids.color);
    await qa(page, "04-board-workcard-dark", "dark");
    // chat: history, sending, receiving
    await openChat(page);
    ok("[view link] the snapshot's chat history is shown", (await page.evaluate(() => document.querySelectorAll(".bub").length)) === 3);
    await sendChatLine(page, "대비 수치 확인했습니다");
    const sentChat = await until(() => host.kept(me.id, "chat")[0], "the sealed chat frame");
    const env = sentChat.envelope;
    ok("[view link] outbound chat: envelope [1B version=1][12B nonce][16B tag][ciphertext], AAD \"<boardId>:chat:<clientId>\", opened by Node crypto",
      env[0] === 1 && env.length === 29 + Buffer.byteLength(sentChat.text) && sentChat.body.text === "대비 수치 확인했습니다" && sentChat.body.authorId === me.id && sentChat.body.role === "view" && sentChat.body.authorNick === "민서"
        && !tryOpen(host.key, env, aad(host.boardId, "chat")) && !tryOpen(host.key, env, aad(host.boardId, "chat", "host")) && !tryOpen(host.key, env, aad(host.boardId, "op", me.id)),
      `${env.length} bytes = 29 + ${Buffer.byteLength(sentChat.text)}; other labels fail to open it`);
    const hostMsg = { id: id32("live-host"), authorId: "host", authorNick: "하린", role: "host", text: "확인 감사합니다", createdAt: Date.now() };
    host.fromHost("chat", hostMsg);
    host.fromGhost(B.ids.ghost, "chat", { id: id32("live-ghost"), authorId: B.ids.ghost, authorNick: "도윤", role: "edit", text: "글꼴 견본도 같이 봐 주시기 바랍니다", createdAt: Date.now() + 1 });
    await page.waitForFunction(() => document.querySelectorAll(".bub").length === 6);
    // envelopes that must not be believed: a guest's seal relayed as the host's, another channel's label, a flipped bit, a wrong version
    const forged = { id: id32("forged"), authorId: "host", authorNick: "하린", role: "host", text: "위조된 메시지", createdAt: Date.now() + 2 };
    host.relay("chat", seal(host.key, Buffer.from(JSON.stringify(forged)), aad(host.boardId, "chat", B.ids.ghost)), "host", null);
    host.relay("chat", seal(host.key, Buffer.from(JSON.stringify({ ...forged, id: id32("forged2") })), aad(host.boardId, "op", "host")), "host", null);
    const flipped = seal(host.key, Buffer.from(JSON.stringify({ ...forged, id: id32("forged3") })), aad(host.boardId, "chat", "host")); flipped[40] ^= 1;
    host.relay("chat", flipped, "host", null);
    const versioned = seal(host.key, Buffer.from(JSON.stringify({ ...forged, id: id32("forged4") })), aad(host.boardId, "chat", "host")); versioned[0] = 2;
    host.relay("chat", versioned, "host", null);
    host.relay("chat", seal(host.key, Buffer.from(JSON.stringify({ ...forged, id: id32("forged5"), authorId: "host" })), aad(host.boardId, "chat", B.ids.ghost)), B.ids.ghost, null); // a guest writing as someone else
    await sleep(300);
    ok("[view link] inbound chat: the host's (\"…:chat:host\") and a guest's (\"…:chat:<their id>\") open; forged labels, a flipped bit, a wrong version and a borrowed author are dropped",
      (await page.evaluate(() => document.querySelectorAll(".bub").length)) === 6 && !(await page.evaluate(() => document.body.innerText.includes("위조된 메시지"))));
    // the host's ops arrive as an array; last writer wins by clock
    host.fromHost("op", [{ opId: id32("op-new"), hlc: hlcNow(1), actorId: "host", targetId: B.ids.s2, kind: "SetField", field: "sticky.text", value: "버튼 색은 로즈 600으로 변경" },
      { opId: id32("op-old"), hlc: B.stamp - 1n, actorId: "host", targetId: B.ids.s2, kind: "SetField", field: "sticky.text", value: "오래된 값" }]);
    await page.waitForFunction((id) => document.querySelector(`.card[data-id="${id}"]`).textContent.includes("로즈 600"), {}, B.ids.s2);
    ok("[view link] host ops (a JSON array under \"…:op:host\", 57-bit clock values) are applied; an older clock loses", !(await page.evaluate(() => document.body.innerText.includes("오래된 값"))));
    host.fromGhost(B.ids.ghost, "cursor", { x: 860, y: 660 });
    await page.waitForSelector(".cur");
    ok("[view link] a peer's cursor is drawn with their name", (await page.evaluate(() => document.querySelector(".cur b").textContent)) === "도윤");
    // the mention chip
    const before = await geom(page);
    await page.click(`.bub .mention[data-item="${B.ids.compare}"]`);
    await sleep(500);
    const after = await geom(page), cmp = await rectOf(page, `.card[data-id="${B.ids.compare}"]`);
    ok("[view link] clicking the @mention chip pans the board to the card, selects it and keeps it in the middle",
      (after.panX !== before.panX || after.panY !== before.panY) && Math.abs(cmp.cx - (after.left + after.width / 2)) <= 1.5 && Math.abs(cmp.cy - (after.top + (after.height - 60) / 2)) <= 1.5 && (await page.evaluate((id) => document.querySelector(`.card[data-id="${id}"]`).classList.contains("sel"), B.ids.compare)),
      `pan ${before.panX},${before.panY} → ${after.panX},${after.panY}; chip text ` + (await page.evaluate(() => document.querySelector(".bub .mention").textContent)));
    await page.click('button[aria-label="화면에 맞추기"]');
    await sleep(450);
    await qa(page, "05-board-chat-dark", "dark");
    // a view link may not write to the board: every way in is closed
    const spot = await openPoint(page, 60, 40);
    const denied = await dragBubble(page, hostMsg.id, spot, { hold: () => qa(page, "06-drag-denied-dark", "dark") });
    const deniedToast = await toasts(page);
    await page.click(".msgs .acts button[data-send]");
    await sleep(100);
    const deniedToast2 = await toasts(page);
    await page.keyboard.press("n"); await page.mouse.click(spot.x, spot.y);
    await page.mouse.click(...Object.values(await rectOf(page, `.card[data-id="${B.ids.s2}"]`)).slice(4, 6));
    await page.keyboard.press("Delete");
    const s2 = await rectOf(page, `.card[data-id="${B.ids.s2}"]`);
    await page.mouse.move(s2.cx, s2.cy); await page.mouse.down(); await page.mouse.move(s2.cx + 40, s2.cy + 30, { steps: 5 }); await page.mouse.up();
    const readable = await page.evaluate((id) => {
      const card = document.querySelector(`.card[data-id="${id}"]`), ruler = card.querySelector('[role="progressbar"]');
      const marks = [...card.querySelectorAll('.todo [role="checkbox"]')];
      return ruler?.getAttribute("aria-valuenow") === "50" && ruler.getAttribute("aria-valuetext") === "2 / 4"
        && ruler.querySelectorAll("path").length === 2 && marks.map((m) => m.getAttribute("aria-checked")).join() === "true,true,false,false"
        && marks.every((m) => m.getAttribute("aria-readonly") === "true" && m.getAttribute("aria-label") === m.nextElementSibling.textContent);
    }, B.ids.md);
    ok("[view link] a reader gets the count and every read-only check with its name", readable);
    const box = await rectOf(page, `.card[data-id="${B.ids.md}"] .todo`);
    if (box) await page.mouse.click(box.x + 8, box.cy);
    await sleep(400);
    const wrote = host.frames.filter((f) => f.clientId === me.id && f.channel !== "chat");
    ok("[view link] dragging a bubble shows that this link cannot leave anything on the board", denied.ghost && denied.nodrop && denied.mode === "none" && denied.cross === "dropx no" && /보기 전용 링크에서는 보드에 남길 수 없습니다/.test(denied.hint) && deniedToast.some((t) => /보기 전용 링크에서는 보드에 남길 수 없습니다/.test(t)) && deniedToast2.length === 1 && /보기 전용 링크에서는 보드에 남길 수 없습니다/.test(deniedToast2[0]), `hint "${denied.hint}", toast "${deniedToast[0]}"`);
    ok("[view link] view-only sends no op, review, lease or cursor frame (drag, 보드로 보내기, N key, Delete, card drag, checklist click)", wrote.length === 0 && (await page.evaluate((n) => document.querySelectorAll(".card").length === n, B.count)), `frames from this guest: ${host.frames.filter((f) => f.clientId === me.id).map((f) => f.channel).join(", ")}`);
    await page.click('button[aria-label="화면에 맞추기"]');
    await page.click("header.hd > button.ib"); // to the light screen
    await calm(page);
    await qa(page, "07-board-chat-light", "light");
    await closeChat(page);
    await page.mouse.click(...Object.values(await rectOf(page, `.card[data-id="${B.ids.color}"] .chead`)).slice(4, 6));
    await qa(page, "08-board-workcard-light", "light");
    host.revoke(me.id);
    await waitGate(page, "호스트가 참가를 종료했습니다");
    ok("[view link] revoked: 호스트가 참가를 종료했습니다, and nothing of the board is left in the page", await page.evaluate(() => document.querySelector("#app").hidden && !document.querySelector(".card, .bub, .pinc, .stampv, .blk") && !document.title.includes("여름")));
    await qa(page, "09-revoked-light", "light");
    quiet("view link", host, log, host.key);
    await page.close();
  });

  /* B. a view link that may review: comments, stamps and the pen, but no cards */
  await scenario("review link", async () => {
    const host = await startHost(html, { pin: null, requireApproval: true, perms: { allowViewReview: true, allowViewCursor: true, allowViewChat: true } });
    hosts.push(host);
    const B = host.board, { page, log } = await openGuest(browser, host, host.link("view"), "light");
    await page.waitForSelector("#nick");
    await qa(page, "10-join-light", "light");
    await joinAs(page, "서준");
    await waitGate(page, "호스트 승인을 기다리는 중입니다");
    await qa(page, "11-waiting-light", "light");
    const me = host.only();
    host.approve(me.id);
    await waitLive(page, B.count);
    ok("[review link] badge 보기 with the markup tools, and no card tools", (await page.evaluate(() => document.querySelector(".hd .badge").textContent + " | " + [...document.querySelectorAll(".tools .tool")].map((b) => b.dataset.tool).join(" "))) === "보기 | select hand pen eraser laser stamp comment");
    await openChat(page);
    const m1 = B.chat[0], m2 = B.chat[1];
    // onto open board: a pin comment at the exact board point
    const g = await geom(page), spot = await openPoint(page, 60, 40), want = toBoard(g, spot.x, spot.y);
    const seen = await dragBubble(page, m1.id, spot, { hold: () => qa(page, "12-drag-pin-comment-light", "light") });
    const c1 = await until(() => host.kept(me.id, "review")[0], "the review frame");
    const pinAt = await rectOf(page, `.pinc[data-id="${c1.body.targetId}"]`);
    ok("[review link] mid-drag: a ghost with the bubble's text, a crosshair at the pointer and the hint 놓아서 핀 코멘트 생성", seen.ghost && seen.snippet === m1.text && seen.hint === "놓아서 핀 코멘트 생성" && seen.mode === "comment" && seen.cross === "dropx" && Math.abs(seen.crossAt[0] - spot.x) < 0.6 && Math.abs(seen.crossAt[1] - spot.y) < 0.6, `ghost "${seen.snippet}", hint "${seen.hint}"`);
    ok("[review link] drop on open board: a sealed review frame (AAD \"<boardId>:review:<clientId>\") with UpsertComment at the exact board (x, y) and the bubble's text",
      c1.body.kind === "UpsertComment" && c1.body.actorId === me.id && c1.body.value.x === want.x && c1.body.value.y === want.y && c1.body.value.text === m1.text && c1.body.value.author === "서준" && !("targetItemId" in c1.body.value) && c1.body.value.id === c1.body.targetId
        && pinAt && Math.abs(pinAt.x - spot.x) < 0.6 && Math.abs(pinAt.y - spot.y) < 0.6 && c1.hlc > 2n ** 53n && c1.envelope.length === 29 + Buffer.byteLength(c1.text),
      `screen (${spot.x}, ${spot.y}) → board (${c1.body.value.x}, ${c1.body.value.y}) at zoom ${g.zoom}, pan ${g.panX},${g.panY}; pin drawn at (${pinAt && pinAt.x}, ${pinAt && pinAt.y})`);
    await qa(page, "13-pin-comment-light", "light");
    // onto a card: the comment names the card
    const card = await rectOf(page, `.card[data-id="${B.ids.img2}"]`), on = { x: Math.round(card.x + 90), y: Math.round(card.y + 70) }, wantOn = toBoard(g, on.x, on.y);
    const seenOn = await dragBubble(page, m2.id, on);
    const c2 = await until(() => host.kept(me.id, "review")[1], "the second review frame");
    ok("[review link] drop on a card: the card is highlighted, the hint says so, and UpsertComment carries TargetItemId with the exact (x, y)",
      seenOn.card === B.ids.img2 && seenOn.hint === "놓아서 이 카드에 핀 코멘트 생성" && seenOn.cross === "dropx card" && c2.body.kind === "UpsertComment" && c2.body.value.targetItemId === B.ids.img2 && c2.body.value.x === wantOn.x && c2.body.value.y === wantOn.y && c2.body.value.text === m2.text,
      `targetItemId ${c2.body.value.targetItemId.slice(0, 8)}…, board (${c2.body.value.x}, ${c2.body.value.y})`);
    // the markup tools
    await page.keyboard.press("Escape");
    await page.click('.tools [data-tool="pen"]');
    const p0 = await openPoint(page, 120, 60);
    await page.mouse.move(p0.x, p0.y); await page.mouse.down(); await page.mouse.move(p0.x + 60, p0.y + 30, { steps: 8 }); await page.mouse.move(p0.x + 110, p0.y + 8, { steps: 8 }); await page.mouse.up();
    const stroke = await until(() => host.kept(me.id, "review").find((f) => f.body.kind === "UpsertStroke"), "the stroke frame");
    await page.click('.tools [data-tool="stamp"]');
    await page.waitForSelector(".stamppick button");
    await page.mouse.click(p0.x + 20, p0.y + 50);
    const stamp = await until(() => host.kept(me.id, "review").find((f) => f.body.kind === "UpsertStamp"), "the stamp frame");
    await page.click('.tools [data-tool="comment"]');
    await page.mouse.click(p0.x + 100, p0.y + 52);
    await page.waitForSelector(".cpop textarea");
    await page.type(".cpop textarea", "이 영역 정렬 확인 바랍니다");
    await page.click(".cpop .btn.pri");
    const typed = await until(() => host.kept(me.id, "review").find((f) => f.body.kind === "UpsertComment" && f.body.value.text === "이 영역 정렬 확인 바랍니다"), "the typed comment frame");
    const pw = toBoard(g, p0.x, p0.y);
    ok("[review link] pen, stamp and pin comment tools each send one review frame", stroke.body.value.points.length >= 2 && stroke.body.value.points[0].x === pw.x && stroke.body.value.points[0].y === pw.y && stroke.body.value.tool === "Pen" && typeof stamp.body.value.stampKind === "string" && typed.body.value.x === toBoard(g, p0.x + 100, p0.y + 52).x,
      `stroke of ${stroke.body.value.points.length} points from (${pw.x}, ${pw.y}), stamp "${stamp.body.value.stampKind}"`);
    // a stamp dragged out to a size, the eraser on this link's own marks, the laser both ways, Ctrl+click back to select
    await page.click('.tools [data-tool="stamp"]');
    const s0 = { x: p0.x + 10, y: p0.y + 80 }; // over whatever is there: a stamp goes on a card too
    await page.mouse.move(s0.x, s0.y); await page.mouse.down(); await page.mouse.move(s0.x + 90, s0.y + 70, { steps: 8 }); await page.mouse.up();
    const big = await until(() => host.kept(me.id, "review").filter((f) => f.body.kind === "UpsertStamp")[1], "the dragged stamp frame");
    ok("[review link] a stamp dragged out comes out bigger than a clicked one", big.body.value.w > stamp.body.value.w * 1.5 && big.body.value.h > stamp.body.value.h * 1.5,
      `clicked ${stamp.body.value.w}×${stamp.body.value.h}, dragged ${big.body.value.w}×${big.body.value.h}`);
    await page.click('.tools [data-tool="eraser"]');
    await page.mouse.move(p0.x + 30, p0.y - 12); await page.mouse.down(); await page.mouse.move(p0.x + 30, p0.y + 40, { steps: 10 }); await page.mouse.up();
    const erased = await until(() => host.kept(me.id, "review").find((f) => f.body.kind === "DeleteStroke"), "the eraser's frame");
    const mine = new Set(host.kept(me.id, "review").filter((f) => f.body.kind.startsWith("Upsert")).map((f) => f.body.targetId));
    const deletes = host.kept(me.id, "review").filter((f) => f.body.kind.startsWith("Delete"));
    ok("[review link] the eraser takes this link's own stroke away on the review channel, and nothing it did not draw", erased.body.targetId === stroke.body.targetId && deletes.every((f) => mine.has(f.body.targetId)),
      `${deletes.length} delete frame(s)`);
    // a stamp is taken by what it draws, a capsule in the middle of its box, not by the box's empty corners
    const box = big.body.value, onScreen = (x, y) => [g.left + g.panX + x * g.zoom, g.top + g.panY + y * g.zoom], gone = () => host.kept(me.id, "review").some((f) => f.body.kind === "DeleteStamp" && f.body.targetId === box.id);
    await page.mouse.click(...onScreen(box.x + 3, box.y + 3));
    await sleep(150);
    const byCorner = gone();
    await page.mouse.click(...onScreen(box.x + box.w / 2, box.y + box.h / 2));
    await until(gone, "the stamp's delete frame").catch(() => {});
    ok("[review link] the eraser takes a stamp by its capsule: a press in the empty corner of its box leaves it, one on it takes it", !byCorner && gone(), `corner ${byCorner}, middle ${gone()}`);
    await page.click('.tools [data-tool="laser"]');
    const l0 = { x: p0.x - 40, y: p0.y + 20 };
    await page.mouse.move(l0.x, l0.y); await page.mouse.down();
    for (let i = 1; i <= 5; i++) { await page.mouse.move(l0.x + i * 24, l0.y + i * 8, { steps: 2 }); await sleep(60); } // slower than the 40 ms the laser's frames are kept apart
    const ownTrail = await page.evaluate(() => document.querySelector('svg[data-layer="laser"]').childElementCount);
    await page.mouse.up();
    const lasered = await until(() => { const l = host.kept(me.id, "cursor").filter((f) => Number.isInteger(f.body.laser)); return l.length >= 2 && l; }, "the laser's cursor frames");
    await sleep(1000); // this page's own trail fades
    for (let i = 0; i < 4; i++) host.fromHost("cursor", { x: 300 + i * 20, y: 200, laser: 7 });
    const hostTrail = await until(() => page.evaluate(() => document.querySelector('svg[data-layer="laser"]').childElementCount), "the host's laser trail", 2000);
    ok("[review link] the laser draws a trail, its press goes out with the cursor, and the host's laser is drawn here too", ownTrail > 0 && lasered.every((f) => f.body.laser === lasered[0].body.laser) && hostTrail > 0,
      `own trail ${ownTrail} shapes, ${lasered.length} laser frames, host trail ${hostTrail} shapes`);
    await page.click('.tools [data-tool="pen"]');
    const strokesBefore = host.kept(me.id, "review").filter((f) => f.body.kind === "UpsertStroke").length;
    const k0 = (await openPoint(page, 40, 40)) || { x: p0.x + 140, y: p0.y };
    await page.keyboard.down("Control"); await page.mouse.click(k0.x, k0.y); await page.keyboard.up("Control");
    await sleep(150);
    const toolNow = await page.evaluate(() => document.querySelector('.tools [aria-pressed="true"]')?.dataset.tool);
    ok("[review link] Ctrl+click with the pen goes back to select and draws nothing", toolNow === "select" && host.kept(me.id, "review").filter((f) => f.body.kind === "UpsertStroke").length === strokesBefore, `tool ${toolNow}`);
    // a message while the chat window is closed: it opens, and a card says who wrote what
    await closeChat(page);
    await page.waitForFunction(() => !document.querySelector(".msgs").checkVisibility());
    host.fromHost("chat", { id: id32("arrives"), authorId: "host", authorNick: "호스트", role: "host", text: "새 시안 올렸습니다", mentionItemId: null, createdAt: Date.now() });
    const arrived = await until(() => page.evaluate(() => { const c = document.querySelector(".toast.chatn"); return c && { who: c.querySelector("b").textContent, text: c.querySelector(".chatn-m").textContent, open: document.querySelector(".msgs").checkVisibility() }; }), "the chat card");
    ok("[review link] a message while the chat is closed opens the chat and shows a card with who wrote what", arrived.open && arrived.who === "호스트" && arrived.text === "새 시안 올렸습니다", JSON.stringify(arrived));
    await qa(page, "13b-chat-arrived-light", "light");
    await page.click('.tools [data-tool="select"]');
    await page.mouse.move(p0.x + 200, p0.y - 40, { steps: 4 });
    const cur = await until(() => host.kept(me.id, "cursor")[0], "a cursor frame");
    const all = host.frames.filter((f) => f.clientId === me.id);
    ok("[review link] no op frame from a review link, and the cursor goes out sealed", !all.some((f) => f.channel === "op" || f.channel === "lease") && all.every((f) => f.kept) && Number.isFinite(cur.body.x) && Number.isFinite(cur.body.y), `frames: ${[...new Set(all.map((f) => f.channel))].join(", ")}`);
    host.stopShare();
    await waitGate(page, "공유가 종료되었습니다");
    ok("[review link] share stopped: 공유가 종료되었습니다, with no way back in offered", await page.evaluate(() => document.querySelector("#app").hidden && !document.querySelector("#gate .acts button") && !document.querySelector(".card")));
    await qa(page, "14-share-stopped-light", "light");
    quiet("review link", host, log, host.key);
    await page.close();
  });

  /* C. an edit link into an open room */
  await scenario("edit link", async () => {
    const host = await startHost(html, { pin: null, requireApproval: false });
    hosts.push(host);
    const B = host.board, { page, log } = await openGuest(browser, host, host.link("edit"), "dark");
    await joinAs(page, "지안");
    await waitLive(page, B.count);
    let me = host.only();
    ok("[edit link] badge 편집 and every tool", (await page.evaluate(() => document.querySelector(".hd .badge").textContent + " | " + [...document.querySelectorAll(".tools .tool")].map((b) => b.dataset.tool).join(" "))) === "편집 | select hand pen eraser laser stamp comment sticky markdown image");
    // moving about: Ctrl+wheel zoom between 25% and 300%, the fit button, the zoom buttons, middle-button and Space drags
    const mid = await geom(page), cx = Math.round(mid.left + mid.width / 2), cy = Math.round(mid.top + mid.height / 2);
    await page.mouse.move(cx, cy);
    await page.keyboard.down("Control");
    for (let i = 0; i < 12; i++) await page.mouse.wheel({ deltaY: -240 });
    const zIn = (await geom(page)).zoom;
    for (let i = 0; i < 24; i++) await page.mouse.wheel({ deltaY: 240 });
    const zOut = (await geom(page)).zoom;
    await page.keyboard.up("Control");
    await page.click('button[aria-label="화면에 맞추기"]');
    await sleep(400);
    const fit = await geom(page);
    await page.click('button[aria-label="축소"]');
    await sleep(400);
    const z75 = await geom(page);
    await page.mouse.move(cx, cy); await page.mouse.down({ button: "middle" }); await page.mouse.move(cx - 37, cy + 21, { steps: 4 }); await page.mouse.up({ button: "middle" });
    const panned = await geom(page);
    await page.keyboard.down("Space"); await page.mouse.down(); await page.mouse.move(cx - 37 + 12, cy + 21 - 9, { steps: 3 }); await page.mouse.up(); await page.keyboard.up("Space");
    const g = await geom(page);
    ok("[edit link] Ctrl+wheel zooms within 25–300%, fit shows the whole board, middle-button and Space drags pan",
      zIn === 3 && zOut === 0.25 && fit.zoom === 1 && z75.zoom === 0.75 && panned.panX === z75.panX - 37 && panned.panY === z75.panY + 21 && g.panX === panned.panX + 12 && g.panY === panned.panY - 9 && Math.abs(g.shown[0] - g.panX) < 0.01 && Math.abs(g.shown[2] - 0.75) < 1e-6 && (await page.evaluate(() => document.querySelector(".zv").textContent)) === "75%",
      `zoom ${zIn} … ${zOut}, then 75% at pan ${g.panX},${g.panY}`);
    await openChat(page);
    // @ autocomplete
    await page.click(".dfoot input");
    await page.type(".dfoot input", "@비교");
    await page.waitForSelector(".mpop button");
    const offered = await page.evaluate(() => [...document.querySelectorAll(".mpop button")].map((b) => b.textContent));
    await page.keyboard.press("Enter");
    await page.type(".dfoot input", "여백 수정본 올렸습니다");
    await page.keyboard.press("Enter");
    const mention = await until(() => host.kept(me.id, "chat")[0], "the chat frame with a mention");
    await page.waitForSelector(".bub.me .mention");
    ok("[edit link] @카드제목 autocomplete: the sealed chat message names the card (mentionItemId) and shows a chip", mention.body.mentionItemId === B.ids.compare && mention.body.text === "@비교 1 여백 수정본 올렸습니다" && mention.body.role === "edit", `offered: ${offered.join(" / ")}; sent "${mention.body.text}"`);
    // a bubble onto open board: a sticky note, exactly there, under a view that is zoomed and panned
    const m1 = B.chat[0], m2 = B.chat[1];
    const spot = await openPoint(page, 170, 90), want = toBoard(g, spot.x, spot.y);
    const seen = await dragBubble(page, m1.id, spot, { hold: () => qa(page, "15-drag-sticky-dark", "dark") });
    const op = await until(() => host.kept(me.id, "op")[0], "the op frame");
    const made = await rectOf(page, `.card.sticky[data-id="${op.body.targetId}"]`);
    ok("[edit link] mid-drag: ghost with the bubble's text, crosshair, hint 놓아서 포스트잇 생성", seen.ghost && seen.snippet === m1.text && seen.hint === "놓아서 포스트잇 생성" && seen.mode === "sticky" && seen.cross === "dropx" && !seen.card, `ghost "${seen.snippet}", hint "${seen.hint}"`);
    ok("[edit link] drop on open board: a sealed op frame (AAD \"<boardId>:op:<clientId>\") with UpsertItem Sticky at the exact board (x, y) and the bubble's text",
      op.body.kind === "UpsertItem" && op.body.actorId === me.id && op.body.value.kind === "Sticky" && op.body.value.x === want.x && op.body.value.y === want.y && op.body.value.sticky.text === m1.text && op.body.value.id === op.body.targetId && typeof op.body.opId === "string"
        && /"hlc":\d{16,}[,}]/.test(op.text) && op.hlc > 2n ** 53n && op.envelope[0] === 1 && op.envelope.length === 29 + Buffer.byteLength(op.text) && made && Math.abs(made.x - spot.x) < 0.6 && Math.abs(made.y - spot.y) < 0.6,
      `screen (${spot.x}, ${spot.y}) → board (${op.body.value.x}, ${op.body.value.y}) at zoom ${g.zoom}, pan ${g.panX},${g.panY}; card drawn at (${made && r2(made.x)}, ${made && r2(made.y)}); hlc ${op.hlc}`);
    // onto a card, and with Shift on open board: pin comments on the review channel
    const card = await rectOf(page, `.card[data-id="${B.ids.img}"]`), on = { x: Math.round(card.x + 60), y: Math.round(card.y + 150) }, wantOn = toBoard(g, on.x, on.y);
    const seenOn = await dragBubble(page, m2.id, on);
    const c1 = await until(() => host.kept(me.id, "review")[0], "the review frame");
    const spot2 = await openPoint(page, 60, 40), want2 = toBoard(g, spot2.x, spot2.y);
    const seenShift = await dragBubble(page, m2.id, spot2, { shift: true });
    const c2 = await until(() => host.kept(me.id, "review")[1], "the second review frame");
    ok("[edit link] drop on a card: UpsertComment with TargetItemId; Shift on open board: a pin comment instead of a sticky note",
      seenOn.card === B.ids.img && seenOn.hint === "놓아서 이 카드에 핀 코멘트 생성" && c1.body.kind === "UpsertComment" && c1.body.value.targetItemId === B.ids.img && c1.body.value.x === wantOn.x && c1.body.value.y === wantOn.y && c1.body.value.text === m2.text
        && seenShift.hint === "놓아서 핀 코멘트 생성" && c2.body.kind === "UpsertComment" && !("targetItemId" in c2.body.value) && c2.body.value.x === want2.x && c2.body.value.y === want2.y,
      `on card: board (${c1.body.value.x}, ${c1.body.value.y}); with Shift: board (${c2.body.value.x}, ${c2.body.value.y})`);
    // the button on each bubble
    await page.keyboard.press("Escape");
    await page.click(".msgs .acts button[data-send]");
    await page.waitForSelector('.pop.menu [data-mode="sticky"]');
    const menu = await page.evaluate(() => [...document.querySelectorAll(".pop.menu button")].map((b) => b.textContent));
    await page.click('.pop.menu [data-mode="sticky"]');
    const op2 = await until(() => host.kept(me.id, "op")[1], "the second op frame");
    ok("[edit link] 보드로 보내기 on a bubble offers both forms and sends the chosen one", menu.join(" | ") === "포스트잇으로 보내기 | 핀 코멘트로 보내기" && op2.body.kind === "UpsertItem" && op2.body.value.kind === "Sticky" && op2.body.value.sticky.text.length > 0, menu.join(" | "));
    // the same drop in the light screen
    await sleep(400);
    await page.click("header.hd > button.ib");
    const g3 = await geom(page), spot3 = await openPoint(page, 170, 90), want3 = toBoard(g3, spot3.x, spot3.y), n3 = host.kept(me.id, "op").length;
    const seen3 = await dragBubble(page, m2.id, spot3, { hold: () => qa(page, "16-drag-sticky-light", "light") });
    const op3 = await until(() => host.kept(me.id, "op")[n3], "the third op frame");
    ok("[edit link] the same drop in the light screen lands on its exact point too", seen3.hint === "놓아서 포스트잇 생성" && op3.body.value.kind === "Sticky" && op3.body.value.x === want3.x && op3.body.value.y === want3.y && op3.body.value.sticky.text === m2.text, `board (${op3.body.value.x}, ${op3.body.value.y})`);
    await page.click("header.hd > button.ib");
    // moving a card
    const s1 = await rectOf(page, `.card.sticky[data-id="${op.body.targetId}"]`), n0 = host.kept(me.id, "op").length;
    await page.mouse.move(s1.cx, s1.cy); await page.mouse.down(); await page.mouse.move(s1.cx + 30, s1.cy - 18, { steps: 5 }); await page.mouse.up();
    const moved = await until(() => host.kept(me.id, "op").length >= n0 + 2 && host.kept(me.id, "op").slice(n0), "the move frames");
    ok("[edit link] dragging a card sends SetField x and y, one op per envelope", moved[0].body.kind === "SetField" && moved[0].body.field === "x" && moved[0].body.value === r2(want.x + 30 / g.zoom) && moved[1].body.field === "y" && moved[1].body.value === r2(want.y - 18 / g.zoom) && moved[0].body.batchId === moved[1].body.batchId, `x ${want.x} → ${moved[0].body.value}, y ${want.y} → ${moved[1].body.value}`);
    // a checklist line
    await page.click('button[aria-label="화면에 맞추기"]');
    await sleep(400);
    const n1 = host.kept(me.id, "op").length, todo = await rectOf(page, `.card[data-id="${B.ids.md}"] .todo:nth-of-type(3)`) || await rectOf(page, `.card[data-id="${B.ids.md}"] .todo`);
    await page.mouse.click(todo.x + 8, todo.cy);
    const tick = await until(() => host.kept(me.id, "op")[n1], "the checklist frame");
    ok("[edit link] ticking a checklist line sends SetField markdown.text", tick.body.kind === "SetField" && tick.body.field === "markdown.text" && tick.body.targetId === B.ids.md && (tick.body.value.match(/\[x\]/g) || []).length !== 2);
    // an upload: sealed chunk by chunk, then a card for it
    const upBytes = makePng(300, 200, (x, y) => mix([108, 182, 240], [201, 167, 242], (x + y) / 500)), upSha = sha256(upBytes), upPath = join(tmpdir(), "bloom-verify-upload.png");
    writeFileSync(upPath, upBytes);
    const n2 = host.kept(me.id, "op").length;
    await (await page.$('input[type="file"]')).uploadFile(upPath);
    const upOp = await until(() => host.kept(me.id, "op")[n2], "the uploaded image's op frame");
    const put = host.http.find((h) => h.method === "PUT");
    await page.waitForFunction((id) => { const i = document.querySelector(`.card[data-id="${id}"] img`); return !!i && i.naturalWidth === 300; }, {}, upOp.body.targetId);
    ok("[edit link] an image upload: PUT /blob/<sha256>/0 sealed with the blob AAD (the host opens it and the SHA-256 matches), then UpsertItem Image",
      put && put.status === 204 && put.url.startsWith(`/blob/${upSha}/0?`) && put.headers["x-bloom-ticket"] === me.ticket && host.blobs.has(upSha) && host.blobs.get(upSha).equals(upBytes) && upOp.body.value.kind === "Image" && upOp.body.value.image.assetHash === upSha && upOp.body.value.image.extension === "png" && upOp.body.value.image.originalWidth === 300,
      `${upBytes.length} bytes, sha256 ${upSha.slice(0, 12)}…`);
    await page.click('button[aria-label="화면에 맞추기"]');
    await calm(page);
    await qa(page, "17-edit-board-chat-dark", "dark");
    // the document view
    await page.click('.hd [data-view="doc"]');
    await page.waitForFunction(() => document.querySelector(".docv").checkVisibility() && document.querySelectorAll(".docv .blk").length > 0);
    await qa(page, "18-doc-dark", "dark");
    await page.click("header.hd > button.ib");
    await qa(page, "19-doc-light", "light");
    await page.click('.hd [data-view="board"]');
    await closeChat(page);
    await page.mouse.click(...Object.values(await rectOf(page, `.card[data-id="${B.ids.md}"] .chead`)).slice(4, 6));
    await qa(page, "20-edit-board-workcard-light", "light");
    // the connection drops and comes back
    const oldId = me.id;
    host.drop(oldId);
    await page.waitForFunction(() => document.querySelector(".hd .e2e").textContent !== "종단간 암호화", { timeout: 5000 });
    const banner = await page.evaluate(() => document.querySelector(".banner").checkVisibility() && document.querySelector(".banner").textContent);
    await page.waitForFunction(() => document.querySelector(".hd .e2e").textContent === "종단간 암호화", { timeout: 15000 });
    await sleep(400);
    me = host.only();
    await openChat(page);
    await sendChatLine(page, "다시 연결되었습니다");
    const again = await until(() => host.kept(me.id, "chat")[0], "a chat frame after the reconnect");
    ok("[edit link] a dropped connection is shown, then rejoined with a new id, and frames are sealed for the new id", /연결이 끊어졌습니다/.test(banner || "") && me.id !== oldId && again.body.authorId === me.id && (await page.evaluate(() => document.querySelectorAll(".card").length)) >= B.count, `banner "${banner}"`);
    const refused = host.frames.filter((f) => !f.kept);
    ok("[edit link] the host kept every frame this page sent (sender-bound labels, actor ids, clock range)", refused.length === 0, refused.map((f) => `${f.channel}: ${f.reason}`).join(", ") || `${host.frames.length} frames, ${new Set(host.frames.filter((f) => f.envelope).map((f) => f.envelope.subarray(1, 13).toString("hex"))).size} distinct nonces`);
    quiet("edit link", host, log, host.key);
    await page.close();
  });

  /* F. the floating panels as Bloom's board has them: the work card beside the selection, the chat window and its width */
  await scenario("panels", async () => {
    const host = await startHost(html, { pin: null, requireApproval: false });
    hosts.push(host);
    const B = host.board, link = host.link("edit"), { page, log } = await openGuest(browser, host, link, "dark");
    await joinAs(page, "지안");
    await waitLive(page, B.count);
    const panels = () => page.evaluate(() => {
      const box = (el) => { if (!el || el.hidden || getComputedStyle(el).visibility === "hidden") return null; const r = el.getBoundingClientRect(); return { left: r.left, top: r.top, right: r.right, bottom: r.bottom, w: r.width, h: r.height }; };
      return { work: box(document.querySelector(".workc")), chat: box(document.querySelector(".chatw")), sel: box(document.querySelector(".card.sel")), plate: box(document.querySelector(".plate")), vw: innerWidth, vh: innerHeight,
        pressed: document.querySelector(".tools > button.tgl").getAttribute("aria-pressed"), dock: !!document.querySelector(".dockp"), empty: document.body.innerText.includes("카드를 선택하면"),
        kept: localStorage.getItem("bloom.board.chatWidth") };
    });
    /** Bloom's placement rule (BoardWorkCardFloat.Where), in page pixels. */
    const where = (q) => {
      const s = q.sel, P = q.plate, w = q.work.w, hh = q.work.h, right = P.right - 12 - (q.chat ? q.chat.w + 12 : 0), bottom = P.bottom - 76;
      const top = Math.min(Math.max(s.top, P.top + 12), Math.max(P.top + 12, bottom - hh));
      if (s.right + 12 + w <= right) return { x: s.right + 12, y: top, side: "right" };
      if (s.left - 12 - w >= P.left + 12) return { x: s.left - 12 - w, y: top, side: "left" };
      const x = Math.min(Math.max(s.left, P.left + 12), Math.max(P.left + 12, right - w));
      if (s.bottom + 12 + hh <= bottom) return { x, y: s.bottom + 12, side: "below" };
      if (s.top - 12 - hh >= P.top + 12) return { x, y: s.top - 12 - hh, side: "above" };
      return { x, y: top, side: "clamped" };
    };
    const placed = (q) => { if (!q.work || !q.sel) return null; const w = where(q); return Math.abs(q.work.left - w.x) <= 1 && Math.abs(q.work.top - w.y) <= 1 && w.side; };
    const inside = (q) => q.work.left >= q.plate.left + 11 && q.work.right <= q.plate.right - 11 && q.work.top >= q.plate.top + 11 && q.work.bottom <= q.plate.bottom - 75;
    const apart = (a, b) => !a || !b || Math.min(a.right, b.right) - Math.max(a.left, b.left) <= 0 || Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) <= 0;
    const say = (q) => JSON.stringify({ work: q.work && [q.work.left, q.work.top, q.work.w, q.work.h].map(Math.round), sel: q.sel && [q.sel.left, q.sel.top, q.sel.right, q.sel.bottom].map(Math.round), chat: q.chat && [q.chat.left, q.chat.top, q.chat.w, q.chat.bottom].map(Math.round) });
    /** A card fully in sight whose right side has room for the work card ("right"), or only its left ("left"); a spot on it to press. */
    const pick = (side, chatRoom = 0) => page.evaluate((side, chatRoom) => {
      const p = document.querySelector(".plate").getBoundingClientRect();
      for (const c of document.querySelectorAll(".card")) {
        const r = c.getBoundingClientRect();
        if ((c.getAttribute("style") || "").includes("rotate") || r.left < p.left + 12 || r.top < p.top + 12 || r.right > p.right - 12 - chatRoom || r.bottom > p.bottom - 90) continue;
        const right = r.right + 12 + 304 <= p.right - 12 - chatRoom, left = r.left - 12 - 304 >= p.left + 12;
        if (side === "right" ? !right : right || !left) continue;
        for (const [x, y] of [[r.left + 14, r.top + 8], [r.left + r.width / 2, r.top + 8], [r.left + 14, r.bottom - 8]]) {
          const hit = document.elementFromPoint(x, y);
          if (hit && hit.closest(".card") === c && !hit.closest("button, a, input, textarea, [data-oui], [data-act], .pinc, .stampv")) return { id: c.dataset.id, x: Math.round(x), y: Math.round(y) };
        }
      }
      return null;
    }, side, chatRoom);
    const press = async (spot) => { await page.mouse.click(spot.x, spot.y); await page.waitForFunction((id) => document.querySelector(`.card[data-id="${id}"]`).classList.contains("sel") && !document.querySelector(".workc").hidden && getComputedStyle(document.querySelector(".workc")).visibility !== "hidden", {}, spot.id); await sleep(60); };

    const none = await panels();
    ok("[panels] no dock and no empty panel: with nothing selected there is no work card", !none.dock && !none.empty && !none.work && !none.chat && none.pressed === "false" && Math.round(none.plate.w) === 1440, `board ${Math.round(none.plate.w)} px wide`);
    const r1 = await pick("right");
    await press(r1);
    const q1 = await panels();
    ok("[panels] a selected card with room on its right gets the 304 px work card there, top level with the card, inside the board and above the tool pill",
      q1.work && q1.work.w === 304 && placed(q1) === "right" && Math.abs(q1.work.left - (q1.sel.right + 12)) <= 1 && inside(q1), say(q1));
    await qa(page, "27-panels-workcard-dark", "dark");
    // a drag on the board hides it until the drag ends; then it is beside the card where the view put it
    const spot = await openPoint(page, 60, 60);
    await page.mouse.move(spot.x, spot.y); await page.mouse.down(); await page.mouse.move(spot.x - 30, spot.y + 20, { steps: 6 });
    const mid = await panels();
    await page.mouse.up();
    await sleep(60);
    const q2 = await panels();
    ok("[panels] while the board is dragged the work card is hidden; let go, it is beside the card again where the pan put it",
      !mid.work && q2.work && placed(q2) && Math.abs(q2.sel.left - q1.sel.left + 30) <= 1 && Math.abs(q2.sel.top - q1.sel.top - 20) <= 1, `${say(mid)} → ${say(q2)}`);
    // a wheel pan: it follows at once
    await page.mouse.move(spot.x, spot.y);
    await page.mouse.wheel({ deltaY: 40 });
    await sleep(60);
    const q3 = await panels();
    ok("[panels] a wheel pan moves the work card with the card", q3.work && placed(q3) && Math.abs(q3.sel.top - q2.sel.top + 40) <= 1, say(q3));
    // a zoom: hidden until the zoom has been still a moment
    await page.keyboard.down("Control"); await page.mouse.wheel({ deltaY: -120 }); await page.keyboard.up("Control");
    await sleep(40);
    const zooming = await panels();
    await sleep(400);
    const q4 = await panels();
    ok("[panels] a zoom hides the work card, and once the zoom is still it is placed beside the card again", !zooming.work && q4.work && !!placed(q4) && inside(q4), `${say(zooming)} → ${say(q4)}`);
    await page.click('button[aria-label="화면에 맞추기"]');
    await sleep(450);
    const l1 = await pick("left");
    if (l1) {
      await press(l1);
      const q5 = await panels();
      ok("[panels] a card with no room on its right gets the work card on its left", q5.work && placed(q5) === "left" && Math.abs(q5.work.right - (q5.sel.left - 12)) <= 1 && inside(q5), say(q5));
    }
    await page.keyboard.press("Escape");
    await sleep(60);
    ok("[panels] Escape lets go of the card and the work card goes", !(await panels()).work);
    // the chat window: opened by the header button, closed by its own
    await page.click(".tools > button.tgl");
    await page.waitForSelector(".chatw", { visible: true });
    const c1 = await panels();
    ok("[panels] 채팅 opens a window 12 px from the header, the right edge and above the tool pill, 360 px wide at first",
      c1.chat && c1.pressed === "true" && c1.chat.top === c1.plate.top + 12 && c1.chat.right === c1.vw - 12 && c1.chat.bottom === c1.plate.bottom - 76 && c1.chat.w === 360 && c1.kept === null, say(c1));
    const r2 = await pick("right", c1.chat.w + 12);
    await press(r2);
    const c2 = await panels();
    ok("[panels] with the chat open the work card keeps clear of it, inside the board", c2.work && placed(c2) && apart(c2.work, c2.chat) && inside(c2), say(c2));
    await qa(page, "28-panels-chat-workcard-dark", "dark");
    await page.click("header.hd > button.ib");
    await qa(page, "29-panels-chat-workcard-light", "light");
    await page.click("header.hd > button.ib");
    await closeChat(page);
    await sleep(60);
    const c3 = await panels();
    ok("[panels] the chat's close button closes it and the header button shows it closed", !c3.chat && c3.pressed === "false" && c3.work && placed(c3), say(c3));
    // the width: dragged by the left edge between 300 and 640, never leaving less than 240 px of the board, kept in this browser
    await page.click(".tools > button.tgl");
    await page.waitForSelector(".chatw", { visible: true });
    const pull = async (toX) => { const g = await rectOf(page, ".cgrip"); await page.mouse.move(g.cx, g.cy); await page.mouse.down(); await page.mouse.move(toX, g.cy, { steps: 8 }); await page.mouse.up(); await sleep(60); return (await panels()).chat.w; };
    const wide = await pull(2), narrow = await pull(1438);
    await page.setViewport({ width: 800, height: 900, deviceScaleFactor: 1 });
    await sleep(200);
    const small = await pull(2);
    await page.setViewport({ width: 1440, height: 900, deviceScaleFactor: 1 });
    await sleep(200);
    const g0 = await rectOf(page, ".cgrip"), w0 = (await panels()).chat.w;
    const set = await pull(Math.round(g0.cx - (452 - w0)));
    const kept = (await panels()).kept;
    ok("[panels] the chat's left edge drags it 640 px wide at most and 300 px at least, and on an 800 px window no wider than leaves 240 px of the board",
      wide === 640 && narrow === 300 && small === 800 - 24 - 240 && set === 452 && kept === "452", `${wide}, ${narrow}, ${small} on 800 px, then ${set} kept as ${kept}`);
    // the document view keeps the chat, down to the bottom
    await page.click('.hd [data-view="doc"]');
    await page.waitForFunction(() => document.querySelector(".docv").checkVisibility());
    await sleep(60);
    const d1 = await panels();
    ok("[panels] the document view keeps the chat window, 12 px from the bottom, and shows no work card", d1.chat && d1.chat.bottom === d1.vh - 12 && d1.chat.w === 452 && !d1.work, say(d1));
    await qa(page, "30-panels-doc-chat-dark", "dark", 40); // the chat covers part of the page
    // the page opened again: the width is still there
    await page.goto("about:blank");
    await page.goto(link);
    await page.waitForSelector("#nick");
    await page.$eval("#nick", (i) => { i.value = ""; });
    await joinAs(page, "지안");
    await waitLive(page, B.count);
    await page.click(".tools > button.tgl");
    await page.waitForSelector(".chatw", { visible: true });
    const again = await panels();
    ok("[panels] opened again in this browser, the chat comes back at the width it was let go at", again.chat && again.chat.w === 452, say(again));
    quiet("panels", host, log, host.key);
    await page.close();
  });

  /* E. a live card: an edit link fills it in, a view link watches */
  await scenario("live card", async () => {
    const host = await startHost(html, { pin: null, requireApproval: false, live: true });
    hosts.push(host);
    const B = host.board, card = `.card.live[data-id="${B.ids.ui}"]`, ui = B.doc.items.find((i) => i.kind === "Ui").ui;
    // a press at a control's own place on the screen (a click helper that scrolls would move the board view instead)
    const tap = async (p, sel, i = 0) => {
      const at = await p.evaluate((s, i) => { const b = document.querySelectorAll(s)[i]; if (!b) return null; const q = b.getBoundingClientRect(); return { x: q.left + Math.min(12, q.width / 2), y: q.top + q.height / 2 }; }, sel, i);
      if (!at) throw new Error("nothing at " + sel);
      await p.mouse.click(at.x, at.y);
    };
    const viewer = await openGuest(browser, host, host.link("view"), "dark");
    await joinAs(viewer.page, "민서");
    await waitLive(viewer.page, B.count);
    const watcher = host.only();
    const { page, log } = await openGuest(browser, host, host.link("edit"), "dark");
    await joinAs(page, "지안");
    await waitLive(page, B.count);
    const me = host.only();
    const look = (p) => p.evaluate((sel) => {
      const el = document.querySelector(sel), img = el && el.querySelector(".ouiimg img"), btn = (t) => el && [...el.querySelectorAll("button.ouib")].find((b) => b.textContent === t);
      const ask = btn("남은 일 AI에게 묻기"), wipe = btn("메모 비우기"), copy = btn("색 복사"), go = btn("자료 열기"), bad = btn("잘못된 주소");
      return el && { head: el.querySelector(".lhead").textContent, checks: [...el.querySelectorAll(".ouichk")].map((b) => b.getAttribute("aria-checked") === "true"), off: [...el.querySelectorAll(".ouichk, .ouichip, .ouiin")].every((b) => b.disabled),
        bar: el.querySelector('.prog [role="progressbar"]').getAttribute("aria-valuenow") + "%", memo: el.querySelector("textarea.ouiin").value, radios: [...el.querySelectorAll(".ouichip")].map((b) => b.getAttribute("aria-checked") === "true"),
        img: img ? img.naturalWidth : 0, ask: ask ? ask.disabled + " " + ask.title : "", lock: el.querySelector(".ouilock")?.textContent || "", swatch: el.querySelector(".ouisw")?.title || "",
        wipeOff: wipe ? wipe.disabled : null, copyOff: copy ? copy.disabled : null, goOff: go ? go.disabled : null, badOff: bad ? bad.disabled : null };
    }, card);
    const first = await look(page);
    ok("[live card] drawn: title and 라이브 chip, the picture from ui.images through the sealed blob path, progress 60% over five checks, memo, choice, swatch",
      first && first.head === "촬영 준비 체크리스트라이브" && first.img === 96 && first.bar === "60%" && first.checks.join() === "true,true,true,false,false" && first.memo === "오전 빛이 좋은 공간으로" && first.radios.join() === "true,false" && first.swatch === "#FF7A9E 복사" && !first.off
        && host.http.some((r) => r.url.startsWith(`/blob/${ui.images[COVER].slice(0, 64)}/0?`)),
      JSON.stringify(first));
    ok("[live card] the agent button is off for a guest, with 호스트만 실행할 수 있습니다", first.ask === "true 호스트만 실행할 수 있습니다" && first.lock === "AI 버튼은 호스트만 실행할 수 있습니다", `${first.ask} | ${first.lock}`);
    ok("[live card] the buttons that only set a value, copy or open a link work for an edit link", first.wipeOff === false && first.copyOff === false && first.goOff === false && first.badOff === false, JSON.stringify([first.wipeOff, first.copyOff, first.goOff, first.badOff]));
    const parts = await page.evaluate((sel) => {
      const el = document.querySelector(sel);
      return el && { rows: el.querySelectorAll(".dvtbl tbody tr").length, bars: el.querySelectorAll(".dvchart svg path.dvbar").length };
    }, card);
    ok("[live card] its Table and BarChart nodes are drawn in the card body (two rows, the chart as SVG with its bars)", parts && parts.rows === 2 && parts.bars >= 2, JSON.stringify(parts));
    await page.click('button[aria-label="화면에 맞추기"]');
    await sleep(400);
    // a check: sent at once as the whole persistable state
    const n0 = host.kept(me.id, "op").length;
    await tap(page, `${card} .ouichk`, 3);
    const tick = await until(() => host.kept(me.id, "op")[n0], "the live card's op frame");
    ok("[live card] an edit link's check is sealed as SetField ui.state on the card, and the host opens the whole new state",
      tick.body.kind === "SetField" && tick.body.field === "ui.state" && tick.body.targetId === B.ids.ui && JSON.stringify(tick.body.value) === JSON.stringify({ $done: { concept: true, model: true, place: true, props: true } }), tick.text.slice(0, 160));
    await page.waitForFunction((sel) => document.querySelector(sel + ' .prog [role="progressbar"]').getAttribute("aria-valuenow") === "80", {}, card);
    await viewer.page.waitForFunction((sel) => document.querySelectorAll(sel + ' .ouichk[aria-checked="true"]').length === 4, { timeout: 5000 }, card);
    ok("[live card] the view link sees the check and the progress bar follow, live", (await look(viewer.page)).bar === "80%");
    // a choice: at once
    const n1 = host.kept(me.id, "op").length;
    await tap(page, `${card} .ouichip`, 1);
    const pick = await until(() => host.kept(me.id, "op")[n1], "the choice's op frame");
    ok("[live card] a choice is sent at once ($mood calm, the earlier check kept)", pick.body.field === "ui.state" && pick.body.value.$mood === "calm" && pick.body.value.$done.props === true && !("$memo" in pick.body.value), JSON.stringify(pick.body.value));
    // typing: kept here until the keys stop, and laid over a change from the host that comes in meanwhile
    const n2 = host.kept(me.id, "op").length;
    await tap(page, `${card} textarea.ouiin`);
    await page.keyboard.press("End");
    await page.keyboard.type(" 확인");
    const early = host.kept(me.id, "op").length === n2;
    const remote = { ...pick.body.value, $done: { ...pick.body.value.$done, concept: false } };
    host.fromHost("op", [{ opId: id32("ui-remote"), hlc: hlcNow(1), actorId: "host", targetId: B.ids.ui, kind: "SetField", field: "ui.state", value: remote }]);
    await page.waitForFunction((sel) => document.querySelector(sel + " .ouichk").getAttribute("aria-checked") === "false", {}, card);
    const during = await page.evaluate((sel) => ({ memo: document.querySelector(sel + " textarea.ouiin").value, focused: document.activeElement === document.querySelector(sel + " textarea.ouiin") }), card);
    const typed = await until(() => host.kept(me.id, "op")[n2], "the memo's op frame");
    ok("[live card] typed text waits for the keys to stop (400 ms), stays on screen and focused over the host's change, then goes out on top of it",
      early && during.memo === "오전 빛이 좋은 공간으로 확인" && during.focused && typed.body.value.$memo === "오전 빛이 좋은 공간으로 확인" && typed.body.value.$done.concept === false && typed.body.value.$done.props === true,
      JSON.stringify(during) + " → " + JSON.stringify(typed.body.value.$memo));
    // the buttons that stay on this page: a link opens only as http or https, a copy goes to the clipboard, neither sends a frame
    await page.evaluate(() => { window.__opened = []; window.open = (u) => { window.__opened.push(String(u)); return null; }; });
    const n3 = host.kept(me.id, "op").length;
    await tap(page, `${card} button.ouib`, 3);
    await tap(page, `${card} button.ouib`, 4);
    await tap(page, `${card} button.ouib`, 2);
    await sleep(300);
    const opened = await page.evaluate(() => window.__opened);
    ok("[live card] @OpenUrl opens an https address and drops a javascript: one; @CopyToClipboard says so; none sends a frame",
      opened.join() === "https://example.com/ref" && await page.evaluate(() => [...document.querySelectorAll(".toast")].some((t) => /복사/.test(t.textContent))) && host.kept(me.id, "op").length === n3,
      `${opened.join(" ") || "nothing opened"}; ${host.kept(me.id, "op").length - n3} frames`);
    await page.click('button[aria-label="화면에 맞추기"]');
    await calm(page);
    await qa(page, "23-live-card-dark", "dark");
    await page.click("header.hd > button.ib");
    await qa(page, "24-live-card-light", "light");
    // the document view draws the same card read only
    await page.click('.hd [data-view="doc"]');
    await page.waitForFunction(() => document.querySelector(".docv").checkVisibility() && !!document.querySelector(".docv .blk .oui .ouichk"));
    ok("[live card] the document view draws the card read only", await page.evaluate(() => { const b = [...document.querySelectorAll(".docv .oui .ouichk, .docv .oui .ouiin")]; return b.length > 0 && b.every((x) => x.disabled); }));
    await page.evaluate(() => document.querySelector(".docv .blk .oui").closest(".blk").scrollIntoView({ block: "start" })); // the document view scrolls; the card is near its end
    await qa(page, "26-live-card-doc-light", "light", 20);
    await page.click('.hd [data-view="board"]');
    await page.waitForFunction(() => document.querySelector(".plate").checkVisibility());
    // its work card: who made it and when it changed, as Bloom's says
    await tap(page, `${card} .lhead`);
    await page.waitForSelector(".workc .kv", { visible: true });
    const rows = await page.evaluate(() => [...document.querySelectorAll(".workc .kv")].map((k) => k.textContent));
    ok("[live card] selected, it gets the work card beside it with 만든 곳 보드 AI and 바뀐 때", rows.includes("만든 곳보드 AI") && rows.some((r) => /^바뀐 때(방금|\d+분 전)$/.test(r)), rows.join(" | "));
    await page.keyboard.press("Escape");
    // the view link: it shows the card and sends nothing
    const v1 = await look(viewer.page);
    await viewer.page.click('button[aria-label="화면에 맞추기"]');
    await sleep(300);
    const sentByViewer = host.frames.filter((f) => f.clientId === watcher.id && f.channel !== "chat");
    ok("[live card] a view link shows the card and sends no frame", v1 && v1.head === first.head && sentByViewer.length === 0, `frames from the view link: ${sentByViewer.map((f) => f.channel).join(", ") || "none"}`);
    await tap(viewer.page, `${card} .ouichk`);
    await tap(viewer.page, `${card} .ouichip`);
    await tap(viewer.page, `${card} button.ouib`, 1);
    await sleep(300);
    const sentAfter = host.frames.filter((f) => f.clientId === watcher.id && f.channel !== "chat");
    ok("[live card] a view link shows the values with every control off (the AI and the setting buttons too), and pressing one sends no frame",
      v1.off && v1.memo === "오전 빛이 좋은 공간으로 확인" && v1.wipeOff === true && v1.copyOff === false && v1.goOff === false && sentAfter.length === 0, JSON.stringify([v1.off, v1.memo, v1.wipeOff, v1.copyOff, sentAfter.length]));
    await qa(viewer.page, "25-live-card-view-dark", "dark");
    // a button that sets a value works for the edit link: the memo is cleared and the view link follows
    const n4 = host.kept(me.id, "op").length;
    await tap(page, `${card} button.ouib`, 1);
    const wiped = await until(() => host.kept(me.id, "op")[n4], "the clear button's op frame");
    await viewer.page.waitForFunction((sel) => document.querySelector(sel + " textarea.ouiin").value === "", { timeout: 5000 }, card);
    ok("[live card] @Set from a button is sent as ui.state ($memo empty) and the view link follows", wiped.body.field === "ui.state" && wiped.body.value.$memo === "" && wiped.body.value.$done.props === true, JSON.stringify(wiped.body.value.$memo));
    const refused = host.frames.filter((f) => !f.kept);
    ok("[live card] the host kept every frame the edit link sent", refused.length === 0, refused.map((f) => `${f.channel}: ${f.reason}`).join(", ") || `${host.kept(me.id, "op").length} ops`);
    quiet("live card, edit link", host, log, host.key);
    quiet("live card, view link", host, viewer.log, host.key);
    await viewer.page.close();
    await page.close();
  });

  /* D. the ways in that must fail, each with its own words */
  await scenario("endings", async () => {
    const host = await startHost(html, { pin: "2468", requireApproval: true });
    hosts.push(host);
    const B = host.board, full = host.link("view"), bare = full.slice(0, full.indexOf("#"));
    { // no key in the address: nothing to open the board with, until the whole link is given
      const { page } = await openGuest(browser, host, bare, "dark");
      await waitGate(page, "암호화 키가 없는 주소입니다");
      await qa(page, "21-no-key-dark", "dark");
      await page.type("#link", full);
      await page.keyboard.press("Enter");
      await waitGate(page, "Bloom 보드 참가");
      ok("[endings] an address without #k= asks for the whole link, and takes it without keeping it on the page", await page.evaluate((k) => !document.documentElement.outerHTML.includes(k) && !location.href.includes(k), b64url(host.key)));
      await page.close();
    }
    { // another key: the snapshot does not open
      const { page } = await openGuest(browser, host, bare + "#k=" + b64url(randomBytes(32)), "dark");
      await joinAs(page, "민서"); await waitGate(page, "PIN 입력"); await typePin(page, "2468"); await waitGate(page, "호스트 승인을 기다리는 중입니다");
      host.approve(host.only().id);
      await waitGate(page, "암호화 키가 맞지 않습니다");
      ok("[endings] a wrong key: 암호화 키가 맞지 않습니다, and no card is drawn", await page.evaluate(() => document.querySelector("#app").hidden && !document.querySelector(".card")));
      await page.close();
    }
    { // the host says no
      const { page } = await openGuest(browser, host, full, "light");
      await joinAs(page, "서준"); await waitGate(page, "PIN 입력"); await typePin(page, "2468"); await waitGate(page, "호스트 승인을 기다리는 중입니다");
      host.reject(host.only().id);
      await waitGate(page, "참가 요청이 거절되었습니다");
      await qa(page, "22-rejected-light", "light");
      ok("[endings] rejected: 참가 요청이 거절되었습니다, with 다시 요청", (await page.evaluate(() => document.querySelector("#gate .acts button")?.textContent)) === "다시 요청");
      await page.close();
    }
    { // five wrong PINs
      const { page } = await openGuest(browser, host, full, "dark");
      await joinAs(page, "지안"); await waitGate(page, "PIN 입력");
      for (let i = 0; i < 5; i++) { await typePin(page, "111" + i); if (i < 4) await page.waitForFunction((n) => (document.querySelector("#gate .err")?.textContent || "").includes(`남은 시도 ${n}회`), {}, 4 - i); }
      await waitGate(page, "PIN 입력 횟수를 초과했습니다");
      ok("[endings] five wrong PINs: PIN 입력 횟수를 초과했습니다", true);
      await page.close();
    }
    { // a link the host does not know
      const { page } = await openGuest(browser, host, full.replace(/t=[^#]+/, "t=" + token(24)), "dark");
      await joinAs(page, "민서");
      await waitGate(page, "보드에 연결할 수 없습니다", 15000);
      ok("[endings] an unknown link: 보드에 연결할 수 없습니다", true);
      await page.close();
    }
    { // a file that is not what its name says is not shown
      host.blobs.set(B.hero, Buffer.concat([B.blobs.get(B.hero).subarray(0, 4096), Buffer.from("x")]));
      const { page } = await openGuest(browser, host, full, "dark");
      await joinAs(page, "민서"); await waitGate(page, "PIN 입력"); await typePin(page, "2468"); await waitGate(page, "호스트 승인을 기다리는 중입니다");
      host.approve(host.only().id);
      await page.waitForFunction((id) => !!document.querySelector(`.card[data-id="${id}"] .ph`), { timeout: 15000 }, B.ids.img);
      ok("[endings] a file whose bytes do not match its SHA-256 name is refused", await page.evaluate((id) => !document.querySelector(`.card[data-id="${id}"] img`) && document.querySelector(`.card[data-id="${id}"] .ph`).textContent === "이미지를 불러오지 못했습니다", B.ids.img));
      await page.close();
    }
  });

  /* E. what a hostile participant or relay must not manage, and an edit link writing a move and a delete as Bloom does */
  await scenario("hardening", async () => {
    const host = await startHost(html, { pin: null, requireApproval: false });
    hosts.push(host);
    const B = host.board, ghost = B.ids.ghost;
    // the script policy: only the stamped tag runs
    {
      const { page, response } = await openGuest(browser, host, host.link("edit"), "dark");
      await page.waitForSelector("#nick");
      const policy = response.headers()["content-security-policy"] || "", scriptSrc = (/script-src ([^;]*)/.exec(policy) || [])[1] || "", sent = host.http[host.http.length - 1].nonce;
      const tag = await page.evaluate(() => ({ nonce: document.querySelector("script").nonce, count: document.scripts.length, csp: window.__csp.length }));
      ok("[hardening] the page runs under script-src 'nonce-…' alone (no 'unsafe-inline', no 'self') with no violation", scriptSrc === `'nonce-${sent}'` && tag.nonce === sent && tag.count === 1 && tag.csp === 0 && (await gateTitle(page)) === "Bloom 보드 참가", "script-src " + scriptSrc.replace(sent, "…"));
      const blocked = await page.evaluate(async () => {
        const el = document.createElement("div"); el.setAttribute("onclick", "window.__ranAttr = 1"); document.body.appendChild(el); el.click();
        const tagEl = document.createElement("script"); tagEl.textContent = "window.__ranTag = 1"; document.head.appendChild(tagEl);
        const a = document.createElement("a"); a.href = "javascript:window.__ranUrl = 1"; document.body.appendChild(a); a.click();
        await new Promise((r) => setTimeout(r, 150));
        return { ran: [window.__ranAttr, window.__ranTag, window.__ranUrl].filter(Boolean).length, csp: window.__csp.map((v) => v.split(" ")[0]) };
      });
      ok("[hardening] that policy is in force: an on…= attribute, an injected script tag and a javascript: address run nothing", blocked.ran === 0 && blocked.csp.length >= 3, "blocked: " + [...new Set(blocked.csp)].join(", "));
      await page.close();
    }
    const { page, log } = await openGuest(browser, host, host.link("edit"), "dark");
    await joinAs(page, "지안");
    await waitLive(page, B.count);
    const me = host.only();
    let tick = 20, opN = 0;
    const H = () => hlcNow(tick++);
    const opText = (o) => `{"opId":"${o.opId || id32("hardening-op-" + ++opN)}","hlc":${o.hlc || H()},"actorId":"${o.actorId || "host"}","targetId":"${o.targetId}","kind":"${o.kind}"` + (o.field != null ? `,"field":${JSON.stringify(o.field)}` : "") + (o.raw !== undefined ? `,"value":${o.raw}` : "") + "}";
    const hostOps = (...ops) => host.fromHost("op", "[" + ops.map(opText).join(",") + "]");
    const textOf = (id) => page.evaluate((id) => { const c = document.querySelector(`.card[data-id="${id}"]`); return c ? c.textContent : null; }, id);
    const has = (sel) => page.evaluate((s) => !!document.querySelector(s), sel);

    // 1. field names and kinds that reach a prototype, from the host and from a guest
    const sky = id32("sky"), odd = id32("st-odd");
    hostOps(
      { targetId: B.ids.s1, kind: "SetField", field: "__proto__.signal", raw: "1" },
      { targetId: B.ids.s1, kind: "SetField", field: "__proto__", raw: '{"signal":1}' },
      { targetId: B.ids.s1, kind: "SetField", field: "sticky.__proto__", raw: '{"signal":1}' },
      { targetId: B.ids.s1, kind: "SetField", field: "constructor.prototype", raw: '{"signal":1}' },
      { targetId: sky, kind: "UpsertItem", raw: `{"id":"${sky}","kind":"Sticky","x":20,"y":790,"w":200,"h":84,"z":40,"rotation":0,"locked":false,"createdAt":${Date.now()},"__proto__":{"signal":1},"constructor":{"prototype":{"signal":1}},"sticky":{"text":"필드 이름 점검","colorSlot":"Sky","__proto__":{"signal":1}}}` },
      { targetId: B.ids.s2, kind: "constructor" }, { targetId: B.ids.s2, kind: "toString" }, { targetId: B.ids.s2, kind: "__proto__" },
      { targetId: odd, kind: "UpsertStamp", raw: `{"id":"${odd}","stampKind":"constructor","x":680,"y":790,"w":98,"h":32,"rotation":0,"createdAt":${Date.now()}}` });
    host.fromGhost(ghost, "op", opText({ actorId: ghost, targetId: B.ids.s1, kind: "SetField", field: "__proto__.signal", raw: "1" }));
    host.fromGhost(ghost, "op", opText({ actorId: ghost, targetId: sky, kind: "SetField", field: "sticky.text", raw: '"필드 이름 점검 끝"' }));
    await page.waitForFunction((id) => (document.querySelector(`.card[data-id="${id}"]`)?.textContent || "").includes("점검 끝"), {}, sky);
    const proto = await page.evaluate(() => ({ signal: Object.prototype.signal === undefined && ({}).signal === undefined && !("signal" in {}), cards: document.querySelectorAll(".card").length }));
    ok("[hardening] SetField(\"__proto__.signal\", 1) from the host and from a guest, and prototype keys inside an upserted card, change nothing: Object.prototype.signal is undefined and the card beside them is drawn",
      proto.signal && proto.cards === B.count + 1 && (await textOf(B.ids.s1)).includes("로고는 왼쪽 정렬로 통일"), `cards ${proto.cards}`);
    ok("[hardening] an op whose kind is constructor / toString / __proto__ deletes nothing, and a stamp of the kind \"constructor\" is drawn as a name, not as an error",
      (await has(`.card[data-id="${B.ids.s2}"]`)) && (await page.evaluate((id) => document.querySelector(`.stampv[data-id="${id}"] text`)?.textContent, odd)) === "construc" && !log.errors.length, log.errors.slice(0, 3).join("\n"));

    // 2. clock values with spaces: the newer of two ops that differ by 1 past 2^53 wins (as numbers they would tie, and the tie would go to the other)
    const X = (BigInt(Date.now()) << 16n) | 0x4000n;
    host.fromHost("op", `[ { "opId" : "${id32("sp1")}" , "hlc" : ${X + 1n} , "actorId" : "host" , "targetId" : "${B.ids.s1}" , "kind" : "SetField" , "field" : "sticky.text" , "value" : "가장 새로운 값" } , { "opId" : "${id32("sp2")}" , "hlc":\t${X} , "actorId" : "host" , "targetId" : "${B.ids.s1}" , "kind" : "SetField" , "field" : "sticky.text" , "value" : "힣 하나 앞선 값" } ]`);
    hostOps({ targetId: sky, kind: "SetField", field: "sticky.text", raw: '"시계 값 점검 끝"', hlc: X + 2n });
    await page.waitForFunction((id) => (document.querySelector(`.card[data-id="${id}"]`)?.textContent || "").includes("시계 값 점검 끝"), {}, sky);
    ok("[hardening] \"hlc\" : <18 digits> written with spaces keeps every digit: of two ops one tick apart the later wins", Number(X) === Number(X + 1n) && (await textOf(B.ids.s1)).includes("가장 새로운 값"), `${X + 1n} over ${X}; card says "${(await textOf(B.ids.s1)).slice(0, 12)}"`);

    // 3. chat: a message cannot call itself this page's own, date itself far away or turn its text round; a lease holds a minute at most
    await openChat(page);
    const far = Date.now() + 10 * 86400000, mineId = id32("chat-mine"), oldId = id32("chat-old"), hostMine = id32("chat-host-mine");
    host.fromGhost(ghost, "chat", { id: mineId, authorId: ghost, authorNick: "도윤", role: "edit", text: "시안 B도 \u202E함께\u202C 검토\u0007 바랍니다\u2066", mine: true, createdAt: far });
    host.fromGhost(ghost, "chat", { id: oldId, authorId: ghost, authorNick: "도윤", role: "edit", text: "날짜가 맞지 않는 메시지", mine: true, createdAt: 1000 });
    host.fromHost("chat", { id: hostMine, authorId: me.id, authorNick: "하린", role: "host", text: "호스트가 보낸 메시지", mine: true, createdAt: Date.now() });
    await page.waitForFunction((ids) => ids.every((id) => document.querySelector(`.bub[data-mid="${id}"]`)), {}, [mineId, oldId, hostMine]);
    const chat = await page.evaluate((ids, far) => ({
      mine: ids.map((id) => document.querySelector(`.bub[data-mid="${id}"]`).classList.contains("me")), text: document.querySelector(`.bub[data-mid="${ids[0]}"]`).textContent,
      days: [...document.querySelectorAll(".msgs .day")].map((d) => d.textContent), farDay: new Intl.DateTimeFormat("ko-KR", { year: "numeric", month: "long", day: "numeric" }).format(new Date(far)),
    }), [mineId, oldId, hostMine], far);
    ok("[hardening] an inbound message that says mine: true is still drawn as someone else's (a guest's and the host's)", chat.mine.every((m) => m === false), `drawn as mine: ${chat.mine.join(", ")}`);
    ok("[hardening] an inbound message dated ten days ahead or in 1970 is placed within five minutes of now, and direction marks and control characters are taken out of its text",
      chat.text === "시안 B도 함께 검토 바랍니다" && !chat.days.some((d) => d === chat.farDay || /19\d\d/.test(d)), `days shown: ${chat.days.join(", ")}; text "${chat.text}"`);
    await closeChat(page);
    host.fromGhost(ghost, "lease", { itemId: B.ids.md, lease: { actorId: ghost, nickname: "도윤", leaseUntilUtcMs: Date.now() + 3600000 } });
    await page.waitForFunction((id) => !!document.querySelector(`.card[data-id="${id}"] .lease`), {}, B.ids.md);
    const leaseChip = await page.evaluate((id) => document.querySelector(`.card[data-id="${id}"] .lease`).textContent, B.ids.md);
    await page.evaluate(() => { window.__now = Date.now; Date.now = () => window.__now.call(Date) + 61000; }); // this page's clock, 61 seconds on
    hostOps({ targetId: sky, kind: "SetField", field: "sticky.text", raw: '"임대 시간 점검"' });
    let leaseGone = true;
    try { await page.waitForFunction((id) => !document.querySelector(`.card[data-id="${id}"] .lease`), { timeout: 4000 }, B.ids.md); } catch { leaseGone = false; }
    await page.evaluate(() => { Date.now = window.__now; });
    ok("[hardening] a lease that asks for an hour holds the card for a minute at most", leaseChip === "도윤 편집 중" && leaseGone, `shown as "${leaseChip}", gone 61 s later: ${leaseGone}`);

    // 4. the stamp pack and a palette token, as Bloom draws them
    const stampAt = (name, kind, x, y) => ({ targetId: id32("st-" + name), kind: "UpsertStamp", raw: `{"id":"${id32("st-" + name)}","stampKind":"${kind}","x":${x},"y":${y},"w":98,"h":32,"rotation":0,"createdAt":${Date.now()}}` });
    const pal = id32("palette"), five = ["#E27896", "#F8D696", "#EDA796", "#1F2336", "#B2D05C"];
    hostOps(stampAt("star", "star", 20, 736), stampAt("idea", "idea", 125, 736), stampAt("question", "question", 230, 736), stampAt("check", "check", 335, 736), stampAt("none", "", 580, 790),
      { targetId: pal, kind: "UpsertItem", raw: JSON.stringify({ id: pal, kind: "ColorToken", x: 760, y: 660, w: 320, h: 150, z: 41, rotation: 0, locked: false, createdAt: Date.now(), colorToken: { sourceMode: "Selection", seedHex: five[0], scaleSteps: [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950], paletteHex: five } }) });
    await page.waitForFunction((id) => !!document.querySelector(`.card[data-id="${id}"] .strip`), {}, pal);
    const words = await page.evaluate((ids) => ids.map((id) => { const s = document.querySelector(`.stampv[data-id="${id}"]`); return s ? s.querySelector("text").textContent : null; }), ["star", "idea", "question", "check", "none"].map((n) => id32("st-" + n)));
    await page.click('.tools [data-tool="stamp"]');
    await page.waitForSelector(".stamppick button");
    const pick = await page.evaluate(() => [...document.querySelectorAll(".stamppick button")].map((b) => b.getAttribute("aria-label").replace(" 스탬프", "") + "=" + b.querySelector("text").textContent));
    const icons = await page.evaluate(() => new Set([...document.querySelectorAll(".stamppick button g")].map((g) => g.innerHTML)).size);
    ok("[hardening] the stamp pack is Bloom's eight, each with its word and an icon of its own, and a stamp with no kind is 표시",
      words.join(" | ") === "중요 | 아이디어 | 질문 | 확인 | 표시" && pick.join(" ") === "승인=승인 수정=수정 질문=질문 좋음=좋음 중요=중요 확인=확인 아이디어=아이디어 보류=보류" && icons === 8, `drawn: ${words.join(" | ")}; picker: ${pick.join(" ")}, ${icons} icons`);
    const strip = await page.evaluate((id) => { const c = document.querySelector(`.card[data-id="${id}"]`); const hex = (v) => "#" + v.match(/\d+/g).slice(0, 3).map((n) => (+n).toString(16).padStart(2, "0")).join("").toUpperCase();
      return { colors: [...c.querySelectorAll(".strip .step")].map((s) => hex(getComputedStyle(s).backgroundColor)), labels: [...c.querySelectorAll(".steplab")].map((s) => s.textContent).join(" "), from: c.querySelector(".chead .cnote").textContent }; }, pal);
    ok("[hardening] a colour token made from chosen cards shows its own five colours, not an 11-step scale of the first", strip.colors.join() === five.join() && strip.labels === five.join(" ") && strip.from === "선택한 카드", `${strip.colors.join(" ")} (${strip.from})`);
    await page.click('button[aria-label="화면에 맞추기"]');
    await qa(page, "23-stamps-palette-dark", "dark");
    await page.click('.tools [data-tool="select"]');

    // 5. an SVG the board holds: its blob: URL is plain bytes
    const svg = Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><script>window.top.__svgRan = 1</script><rect width="40" height="40" fill="#E27896"/></svg>'), svgSha = sha256(svg), pin = id32("svg-pin");
    host.blobs.set(svgSha, svg);
    hostOps({ targetId: pin, kind: "UpsertItem", raw: JSON.stringify({ id: pin, kind: "FilePin", x: 240, y: 790, w: 320, h: 72, z: 42, rotation: 0, locked: false, createdAt: Date.now(), filePin: { fileName: "logo_mark.svg", extension: "SVG", bytes: svg.length, storageMode: "Embedded", sha256: svgSha } }) });
    await page.waitForSelector(`.card[data-id="${pin}"]`);
    await (await page.createCDPSession()).send("Page.setDownloadBehavior", { behavior: "deny" }); // nothing is written to this PC's download folder
    await page.mouse.click(...Object.values(await rectOf(page, `.card[data-id="${pin}"] .pthumb`)).slice(4, 6));
    await page.waitForSelector(".workc .rowb .btn.raised", { visible: true });
    await page.click(".workc .rowb .btn.raised");
    const blobTypes = await until(async () => { const list = await page.evaluate(() => window.__blobs); return list.some((b) => b.size === svg.length) && list; }, "the SVG's blob: URL");
    ok("[hardening] an .svg file's blob: URL is application/octet-stream (never image/svg+xml), while the board's pictures keep image/png and image/bmp",
      blobTypes.find((b) => b.size === svg.length).type === "application/octet-stream" && !blobTypes.some((b) => /svg|html|xml/i.test(b.type)) && blobTypes.some((b) => b.type === "image/png") && blobTypes.some((b) => b.type === "image/bmp") && !(await page.evaluate(() => window.__svgRan)),
      [...new Set(blobTypes.map((b) => b.type))].join(", "));
    await page.keyboard.press("Escape");
    await calm(page);

    // 6. moving a card as Bloom's board does: its frame, and the stroke, stamp and comment stuck to it, in one batch
    const frameCount = () => page.evaluate((id) => document.querySelector(`.layer > div[data-id="${id}"] .ftag span`)?.textContent || "", B.ids.frame);
    const dragCard = async (id, sdx, sdy, grab) => {
      await page.keyboard.press("Escape"); // the work card of the card moved last would cover the next one
      await sleep(60);
      const g = await geom(page), box = await rectOf(page, `.card[data-id="${id}"]`), from = { x: Math.round(box.x + grab[0] * g.zoom), y: Math.round(box.y + box.h - grab[1] * g.zoom) }, n0 = host.kept(me.id, "op").length;
      const at = await page.evaluate((x, y) => { const el = document.elementFromPoint(x, y), card = el && el.closest(".card"); return card && !el.closest("button, a, [data-act]") ? card.dataset.id : null; }, from.x, from.y);
      if (at !== id) throw new Error(`the grab point (${from.x}, ${from.y}) is not on the card: ${at}`);
      await page.mouse.move(from.x, from.y); await page.mouse.down(); await page.mouse.move(from.x + sdx, from.y + sdy, { steps: 6 }); await page.mouse.up();
      await until(() => host.kept(me.id, "op").length >= n0 + 2, "the move's frames");
      for (let n = -1; n !== host.kept(me.id, "op").length; ) { n = host.kept(me.id, "op").length; await sleep(200); } // every op of the batch has arrived
      return { g, ops: host.kept(me.id, "op").slice(n0).map((f) => f.body) };
    };
    const img = B.doc.items.find((i) => i.id === B.ids.img), k1 = B.doc.strokes[0], c1 = B.doc.comments[0], st2 = B.doc.stamps[1], color = B.doc.items.find((i) => i.id === B.ids.color);
    const countBefore = await frameCount(), pinBefore = await rectOf(page, `.pinc[data-id="${c1.id}"]`);
    const z0 = (await geom(page)).zoom, up = -Math.round(190 * z0);
    const out = await dragCard(B.ids.img, 24, up, [40, 90]);
    const nx = r2(img.x + 24 / out.g.zoom), ny = r2(img.y + up / out.g.zoom), dx = nx - img.x, dy = ny - img.y;
    const find = (ops, targetId, field) => ops.find((o) => o.targetId === targetId && o.field === field);
    const pts = find(out.ops, k1.id, "points"), pinAfter = await rectOf(page, `.pinc[data-id="${c1.id}"]`);
    ok("[hardening] dragging a card out of its frame: one batch with x, y, frameId null, the stuck stroke's points and the pinned comment's place, each moved by the same distance",
      out.ops.length === 6 && out.ops.every((o) => o.kind === "SetField" && o.batchId && o.batchId === out.ops[0].batchId) && find(out.ops, img.id, "x").value === nx && find(out.ops, img.id, "y").value === ny
        && find(out.ops, img.id, "frameId") && find(out.ops, img.id, "frameId").value === null && pts && pts.value.length === k1.points.length && pts.value.every((p, i) => p.x === r2(k1.points[i].x + dx) && p.y === r2(k1.points[i].y + dy) && p.p === k1.points[i].p)
        && find(out.ops, c1.id, "x").value === r2(c1.x + dx) && find(out.ops, c1.id, "y").value === r2(c1.y + dy) && Math.abs(pinAfter.x - pinBefore.x - 24) < 0.6 && Math.abs(pinAfter.y - pinBefore.y - up) < 0.6 && countBefore === "6" && (await frameCount()) === "5",
      `${out.ops.map((o) => (o.targetId === img.id ? "card" : o.targetId === k1.id ? "stroke" : "comment") + "." + o.field).join(" ")}; by (${r2(dx)}, ${r2(dy)}); frame ${countBefore} → ${await frameCount()}`);
    const back = await dragCard(B.ids.img, 0, -up, [40, 90]);
    ok("[hardening] dragged back in: frameId is the frame its centre lands in", find(back.ops, img.id, "frameId") && find(back.ops, img.id, "frameId").value === B.ids.frame && (await frameCount()) === "6", `frameId ${String(find(back.ops, img.id, "frameId")?.value).slice(0, 8)}…`);
    const stampBefore = await rectOf(page, `.stampv[data-id="${st2.id}"]`);
    const within = await dragCard(B.ids.color, 12, 10, [40, 30]);
    const cx = r2(color.x + 12 / within.g.zoom) - color.x, cy = r2(color.y + 10 / within.g.zoom) - color.y, stampAfter = await rectOf(page, `.stampv[data-id="${st2.id}"]`);
    ok("[hardening] dragging a card inside its frame: the stamp stuck to it moves with it, and no frameId is written",
      within.ops.length === 4 && !find(within.ops, color.id, "frameId") && find(within.ops, st2.id, "x").value === r2(st2.x + cx) && find(within.ops, st2.id, "y").value === r2(st2.y + cy) && within.ops.every((o) => o.batchId === within.ops[0].batchId) && Math.abs(stampAfter.cx - stampBefore.cx - 12) < 0.6 && Math.abs(stampAfter.cy - stampBefore.cy - 10) < 0.6,
      `${within.ops.map((o) => (o.targetId === color.id ? "card" : "stamp") + "." + o.field).join(" ")}; stamp x ${st2.x} → ${find(within.ops, st2.id, "x")?.value}`);

    // 7. deleting a card: its links in the same batch, and the markup stuck to it no longer drawn
    const st1 = B.doc.stamps[0], c2 = B.doc.comments[1];
    const linkSel = `svg.layer g[data-id="${B.ids.l1}"]`, hadLink = (await has(linkSel)) && (await has(`.stampv[data-id="${st1.id}"]`));
    const cmpBox = await rectOf(page, `.card[data-id="${B.ids.compare}"]`), nDel = host.kept(me.id, "op").length;
    await page.mouse.click(Math.round(cmpBox.x + 30), Math.round(cmpBox.y + cmpBox.h - 60));
    await page.waitForFunction((id) => document.querySelector(`.card[data-id="${id}"]`).classList.contains("sel"), {}, B.ids.compare);
    await page.keyboard.press("Delete");
    await until(() => host.kept(me.id, "op").length >= nDel + 2, "the delete's frames");
    await page.waitForFunction((id) => !document.querySelector(`.card[data-id="${id}"]`), {}, B.ids.compare);
    await sleep(200);
    const del = host.kept(me.id, "op").slice(nDel).map((f) => f.body);
    ok("[hardening] deleting a card: DeleteItem and a DeleteLink for the link that ran to it, in one batch; the link and the stamp stuck to the card are gone from the screen",
      hadLink && del.length === 2 && del[0].kind === "DeleteItem" && del[0].targetId === B.ids.compare && del[1].kind === "DeleteLink" && del[1].targetId === B.ids.l1 && del[0].batchId && del[0].batchId === del[1].batchId && !("value" in del[0])
        && !(await has(linkSel)) && !(await has(`.stampv[data-id="${st1.id}"]`)) && (await has(`svg.layer g[data-id="${B.ids.l2}"]`)), del.map((o) => o.kind).join(" + "));
    // the same for a card someone else deletes, and for markup that names a card the board does not have
    const strokeSel = `svg.layer path[data-id="${k1.id}"]`, hadMarks = (await has(strokeSel)) && (await has(`.pinc[data-id="${c1.id}"]`)) && (await has(`.pinc[data-id="${c2.id}"]`));
    hostOps({ targetId: B.ids.img, kind: "DeleteItem" }, { targetId: B.ids.md, kind: "DeleteItem" },
      { targetId: id32("st-orphan"), kind: "UpsertStamp", raw: `{"id":"${id32("st-orphan")}","stampKind":"hold","x":900,"y":736,"w":62,"h":32,"rotation":0,"attachedToItemId":"${id32("no such card")}","createdAt":${Date.now()}}` },
      { targetId: id32("st-kept"), kind: "UpsertStamp", raw: `{"id":"${id32("st-kept")}","stampKind":"hold","x":980,"y":736,"w":62,"h":32,"rotation":0,"createdAt":${Date.now()}}` });
    await page.waitForSelector(`.stampv[data-id="${id32("st-kept")}"]`);
    ok("[hardening] CardGone: when the host deletes cards, the stroke and the comments stuck to them leave the screen; a stamp that names a card the board lacks is not drawn, one stuck to nothing is",
      hadMarks && !(await has(strokeSel)) && !(await has(`.pinc[data-id="${c1.id}"]`)) && !(await has(`.pinc[data-id="${c2.id}"]`)) && !(await has(`.stampv[data-id="${id32("st-orphan")}"]`)) && (await has(`svg.layer path[data-id="${B.ids.k2}"]`)));
    const refused = host.frames.filter((f) => !f.kept);
    ok("[hardening] the host kept every frame this page sent", refused.length === 0, refused.map((f) => `${f.channel}: ${f.reason}`).join(", ") || `${host.frames.length} frames`);

    // 8. revoked: the decrypted fonts leave document.fonts with the rest
    const fonts = () => page.evaluate(() => [...document.fonts].filter((f) => f.family.replace(/"/g, "").startsWith("bloom-")).length);
    const fontsBefore = await fonts();
    host.revoke(me.id);
    await waitGate(page, "호스트가 참가를 종료했습니다");
    await sleep(200);
    if (B.font) ok("[hardening] revoked: the board's decrypted font is taken out of document.fonts, and no card, mark or file is left", fontsBefore >= 1 && (await fonts()) === 0 && (await page.evaluate(() => !document.querySelector(".card, .bub, .pinc, .stampv, .blk"))), `board fonts ${fontsBefore} → ${await fonts()}`);
    quiet("hardening", host, log, host.key);
    await page.close();
  });

  /* F. a live card's table and the nine charts (66-livecard-data.js): each drawn from a program, then its SVG or table
        counted and placed against the numbers LiveCardCharts.layout gives for the same props and width */
  await scenario("data parts", async () => {
    const section = (head) => {
      const from = html.indexOf(`/* ---- ${head}`), to = html.indexOf("\n/* ---- ", from + 10);
      if (from < 0 || to < 0) throw new Error(`viewer.html holds no ${head}`);
      return html.slice(from, to);
    };
    const css = html.slice(html.indexOf("<style>") + 7, html.indexOf("</style>"));
    const script = `(() => {\n"use strict";\n${["OPENUI_LIBRARY", "00-util.js", "61-livecard-library.js", "62-openui-core.js", "63-livecard-charts.js", "66-livecard-data.js"].map(section).join("\n")}\n`
      + "window.dvt = { OpenUi, LiveCardLibrary, LiveCardCharts, uiDataPart, dvMeasure, found: {} };\n})();";
    const W = 272; // a card 300 wide with the 14px side padding of a live card's body
    const rowNumbers = Array.from({ length: 25 }, (_, i) => i + 1), rowNames = rowNumbers.map((i) => `행 ${i}`);
    const program = `root = Stack([tbl, split, bar, bar6, hbar, line, area, pie, radial, radar, scatter])
tbl = Table([Col("번호", ${JSON.stringify(rowNumbers)}, "number"), Col("이름", ${JSON.stringify(rowNames)})])
split = SingleStackedBarChart(["스튜디오", "모델", "소품", "보정", "식비"], [120, 90, 45, 60, 25])
bar = BarChart(["1주", "2주", "3주", "4주"], [Series("계획", [80, 90, 100, 70]), Series("집행", [75, 96, 60, null])], "grouped", null, "만 원")
bar6 = BarChart(["가", "나"], [Series("a", [1, 2]), Series("b", [2, 3]), Series("c", [3, 4]), Series("d", [4, 5]), Series("e", [5, 6]), Series("f", [6, 7])], "stacked")
hbar = HorizontalBarChart(["인스타그램 릴스", "유튜브 쇼츠", "뉴스레터", "블로그"], [Series("저장 수", [412, 268, 147, 63])])
line = LineChart(["월", "화", "수", "목", "금", "토", "일"], [Series("인스타그램", [12, 18, 15, 22, 30, 41, 36]), Series("뉴스레터", [8, 9, null, 11, 13, 9, 7])], "linear", "요일", "문의 수")
area = AreaChart(["1주", "2주", "3주", "4주", "5주", "6주"], [Series("인스타그램", [120, 180, 240, 310, 420, 390]), Series("뉴스레터", [80, 90, 140, 120, 160, 150])], "linear", null, "방문 수")
pie = PieChart(["a", "b", "c", "d", "e", "f", "g", "h"], [30, 25, 20, 10, 6, 4, 3, 2], "donut")
radial = RadialChart(["인스타그램", "유튜브", "뉴스레터", "블로그"], [92, 71, 54, 0])
radar = RadarChart(["가독성", "색감", "여백", "일관성", "개성"], [Series("시안 A", [8, 6, 7, 9, 5]), Series("시안 B", [6, 9, 5, 6, 8])])
scatter = ScatterChart([ScatterSeries("릴스", [Point(12, 140), Point(18, 260), Point(24, 310), Point(31, 280, 4), Point(45, 190)]), ScatterSeries("쇼츠", [Point(15, 90), Point(22, 150), Point(38, 170), Point(52, 120)])], "길이(초)", "저장 수")`;
    const ids = ["tbl", "split", "bar", "bar6", "hbar", "line", "area", "pie", "radial", "radar", "scatter"];
    const context = await browser.createBrowserContext(), page = await context.newPage();
    lastPage = page;
    const problems = [];
    page.on("pageerror", (e) => problems.push("page error: " + (e && e.message ? e.message : e)));
    page.on("console", (m) => { if (["error", "warn", "warning"].includes(m.type())) problems.push(`console ${m.type()}: ${m.text()}`); });
    page.on("request", (r) => { if (!r.url().startsWith("about:") && !r.url().startsWith("data:")) problems.push("request: " + r.url()); });
    await page.setViewport({ width: 332, height: 2800, deviceScaleFactor: 1 });
    await page.setContent(`<!doctype html><html lang="ko" data-theme="dark"><head><meta charset="utf-8"><style>${css}</style></head><body><div id="m"></div></body></html>`);
    await page.addScriptTag({ content: script });
    // a body the way a live card's is: the card ground, 14px of padding at the sides, a part under each other
    const mount = (lang) => page.evaluate((program, W, lang) => {
      document.documentElement.lang = lang;
      const { OpenUi, LiveCardLibrary, uiDataPart, found } = window.dvt, data = new Set(["Table", "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "PieChart", "RadarChart", "RadialChart", "ScatterChart", "SingleStackedBarChart"]);
      const session = OpenUi.open(OpenUi.loadLibrary(LiveCardLibrary.spec, LiveCardLibrary.functions), program);
      for (const k of Object.keys(found)) delete found[k];
      const walk = (v) => { if (Array.isArray(v)) v.forEach(walk); else if (v && typeof v === "object" && typeof v.type === "string" && v.props) { if (data.has(v.type)) found[v.statementId] = v; else walk(v.props); } else if (v && typeof v === "object") Object.values(v).forEach(walk); };
      walk(session.root);
      const m = document.getElementById("m");
      m.replaceChildren();
      for (const [id, node] of Object.entries(found)) {
        const card = document.createElement("div");
        card.className = "tcard"; card.dataset.id = id;
        card.style.cssText = `width:${W + 28}px;padding:12px 14px 14px;background:var(--card);margin-bottom:10px;color:var(--text);font-size:12.5px`;
        card.appendChild(uiDataPart(node, { key: "verify" }));
        m.appendChild(card);
      }
      return { ids: Object.keys(found), errors: session.errors.map((e) => `${e.code}: ${e.message}`) };
    }, program, W, lang);
    const drawn = () => page.waitForFunction((n) => document.querySelectorAll(".tcard .dv svg, .tcard .dv table").length === n, { timeout: 10000 }, ids.length);
    const made = await mount("ko");
    await drawn();
    ok("[data parts] the program holds a table and each of the nine charts, and the core reads it without an error", made.ids.join() === ids.join() && made.errors.length === 0, `${made.ids.join(" ")} | ${made.errors.join("; ")}`);

    const inspect = () => page.evaluate((W) => {
      const { LiveCardCharts: C, dvMeasure, found } = window.dvt, out = [];
      const el = (id) => document.querySelector(`.tcard[data-id="${id}"] .dv`);
      const check = (name, cond, detail) => out.push([name, !!cond, detail === undefined ? "" : String(detail)]);
      const near = (a, b) => Math.abs(a - b) <= 0.06, sum = (xs, f) => xs.reduce((n, x) => n + f(x), 0);
      const measure = dvMeasure(el("bar"), 10), all = (id, sel) => [...el(id).querySelectorAll(sel)], svgOf = (id) => el(id).querySelector("svg");
      const sized = (id, L) => { const g = svgOf(id); return +g.getAttribute("width") === W && near(+g.getAttribute("height"), L.height) && g.getAttribute("viewBox") === `0 0 ${W} ${Math.round(L.height * 100) / 100}`; };
      const titles = (id) => all(id, "title").map((t) => t.textContent);
      const bbox = (node) => node.getBBox();
      // a bar chart
      let L = C.layout.barChart(found.bar.props, W, measure), bars = all("bar", "path.dvbar"), lab = svgOf("bar").getAttribute("aria-label");
      check("BarChart: one SVG of the layout's size, a path per bar placed where the layout puts it", sized("bar", L) && bars.length === L.bars.length && bars.length === 7
        && bars.every((p, i) => { const b = bbox(p), e = L.bars[i]; return near(b.x, e.x) && near(b.y, e.y) && near(b.width, e.width) && near(b.height, e.height); }), `${bars.length} bars of ${L.bars.length}, ${W}x${L.height}`);
      check("BarChart: a hover text per bar (label, series, value), a legend entry per series, a line and number per tick, an axis name",
        titles("bar").length === L.bars.length && titles("bar")[0] === `${L.bars[0].label}, ${L.bars[0].series}, ${L.bars[0].valueText}` && all("bar", "rect.dvsw").length === L.legend.items.length
        && all("bar", "line.dvgrid, line.dvaxis").length === L.yTicks.length && all("bar", "text").filter((t) => t.textContent === "만 원").length === 1, titles("bar")[0]);
      check("BarChart: named for a screen reader by its kind, its axis and its series", lab === "막대 차트, 세로축 만 원, 계열 계획, 집행", lab);
      // a bar chart of six series
      L = C.layout.barChart(found.bar6.props, W, measure);
      const six = all("bar6", "path.dvbar"), fills = [0, 1, 2, 3, 4, 5].map((k) => getComputedStyle(six.find((p) => p.classList.contains("m" + (k + 1)))).fill);
      check("BarChart (stacked, six series): a bar per mark, each series in a colour of its own", six.length === L.bars.length && six.length === 12 && new Set(fills).size === 6, fills.join(" "));
      // a horizontal bar chart
      L = C.layout.horizontalBarChart(found.hbar.props, W, measure);
      bars = all("hbar", "path.dvbar");
      check("HorizontalBarChart: a path per bar placed by the layout, a value after each, a name per row", sized("hbar", L) && bars.length === L.bars.length && bars.length === 4
        && bars.every((p, i) => { const b = bbox(p), e = L.bars[i]; return near(b.x, e.x) && near(b.y, e.y) && near(b.width, e.width) && near(b.height, e.height); })
        && all("hbar", "text.dvv").length === L.valueLabels.length && all("hbar", "line.dvgrid, line.dvaxis").length === L.xTicks.length, `${bars.length} bars`);
      // a line chart: a gap where a value is null
      L = C.layout.lineChart(found.line.props, W, measure);
      let dots = all("line", "circle.dvpt");
      check("LineChart: a polyline per unbroken run (the null cuts one), a dot per value at the layout's place, a hover text per dot",
        sized("line", L) && all("line", "polyline.dvln").length === sum(L.series, (s) => s.segments.length) && all("line", "polyline.dvln").length === 3 && dots.length === sum(L.series, (s) => s.points.length) && dots.length === 13
        && dots.every((d, i) => { const pts = L.series.flatMap((s) => s.points); return near(+d.getAttribute("cx"), pts[i].x) && near(+d.getAttribute("cy"), pts[i].y); }) && titles("line").length === dots.length, `${dots.length} dots`);
      check("LineChart: both axis names are drawn", all("line", "text.dvaxt").map((t) => t.textContent).sort().join() === "문의 수,요일");
      // an area chart (two series stack)
      L = C.layout.areaChart(found.area.props, W, measure);
      const bands = all("area", "polygon.dvband"), cols = all("area", "rect.dvhit"), first = cols[0] ? cols[0].querySelector("title").textContent : "";
      check("AreaChart: a band and an upper line per series, and a hover column per label that lists every series", sized("area", L) && L.stacked && bands.length === sum(L.series, (s) => s.bands.length) && bands.length === 2
        && all("area", "polyline.dvln").length === 2 && cols.length === 6 && first === "1주\n인스타그램, 120\n뉴스레터, 80", JSON.stringify(first));
      // a pie chart: the rest folded into 기타
      L = C.layout.pieChart(found.pie.props, W);
      const slices = all("pie", "path.dvslice"), rows = all("pie", "g.dvrow"), words = all("pie", "text").map((t) => t.textContent);
      check("PieChart: a path per slice (the sixth folds the rest), a row per slice, the folded one named 기타", sized("pie", L) && slices.length === L.slices.length && slices.length === 6 && rows.length === L.rows.length
        && words.includes("기타") && !words.includes("other") && titles("pie").some((t) => t.startsWith("기타, 9, 9%")) && L.slices[5].foldedCount === 3, `${slices.length} slices, ${rows.length} rows, texts ${words.slice(0, 18).join("|")}`);
      check("PieChart: each slice path starts at the layout's arc start", slices.every((p, i) => p.getAttribute("d").startsWith(`M${Math.round(L.slices[i].startX * 100) / 100},${Math.round(L.slices[i].startY * 100) / 100}A`)));
      // a single stacked bar
      L = C.layout.singleStackedBarChart(found.split.props, W);
      bars = all("split", "path.dvbar");
      check("SingleStackedBarChart: a segment per item placed by the layout, a row of value and share per item", sized("split", L) && bars.length === L.slices.length && bars.length === 5 && all("split", "g.dvrow").length === L.rows.length
        && bars.every((p, i) => { const b = bbox(p), e = L.slices[i]; return near(b.x, e.x) && near(b.width, e.width) && near(b.height, e.height); }) && all("split", "text.dvpc").length === 5, `${bars.length} segments`);
      // a radial chart
      L = C.layout.radialChart(found.radial.props, W);
      check("RadialChart: a ring per item with its track, an arc for each ring that has a value (the 0 keeps only its track), a row per item",
        sized("radial", L) && all("radial", "g.dvring").length === L.rings.length && all("radial", "path.dvtrack").length === L.rings.length && all("radial", "path.dvarc").length === L.rings.filter((r) => r.hasArc).length && L.rings.filter((r) => r.hasArc).length === 3
        && all("radial", "g.dvrow").length === L.rows.length && all("radial", "text.dvpc").length === 0, `${all("radial", "g.dvring").length} rings`);
      // a radar chart
      L = C.layout.radarChart(found.radar.props, W, measure);
      check("RadarChart: a grid ring per tick, an axis line and a name per axis, a filled shape per series, a dot per value", sized("radar", L) && !L.empty
        && all("radar", "polygon.dvgrid").length === L.rings.length && all("radar", "line.dvgrid").length === L.axes.length && all("radar", "polygon.dvser").length === L.series.length
        && all("radar", "circle.dvpt").length === sum(L.series, (s) => s.vertices.filter((v) => v.hasValue).length) && all("radar", "circle.dvpt").length === 10, `${L.rings.length} rings, ${L.axes.length} axes`);
      // a scatter chart
      L = C.layout.scatterChart(found.scatter.props, W, measure);
      dots = all("scatter", "circle.dvpt");
      check("ScatterChart: a dot per point at the layout's place, a hover text naming the set and both values (and z), a grid line per tick, both axis names",
        sized("scatter", L) && dots.length === L.totalPoints && dots.length === 9 && dots.every((d, i) => { const pts = L.datasets.flatMap((s) => s.points); return near(+d.getAttribute("cx"), pts[i].x) && near(+d.getAttribute("cy"), pts[i].y); })
        && titles("scatter").includes("릴스, x 31, y 280, z 4") && all("scatter", "line.dvgrid").length === L.xTicks.length + L.yTicks.length && all("scatter", "text.dvaxt").length === 2, titles("scatter")[3]);
      // a table of 25 rows: ten to a page
      const page = (n) => { const t = el("tbl"); return { rows: t.querySelectorAll("tbody tr").length, label: t.querySelector(".dvpg span")?.textContent, first: t.querySelector("tbody td")?.textContent, prev: t.querySelector(".pv")?.disabled, next: t.querySelector(".nx")?.disabled }; };
      L = C.layout.table(found.tbl.props, W, dvMeasure(el("tbl"), 11));
      const t = el("tbl"), cs = [...t.querySelectorAll("col")].map((c) => parseFloat(c.style.width));
      check("Table: the first of three pages, ten rows of the layout's columns, the number column on the right, 1 / 3", L.pageCount === 3 && t.querySelectorAll("th").length === L.columns.length && cs.join() === L.columns.map((c) => c.width).join() && Math.abs(sum(cs, (v) => v) - W) <= 1
        && JSON.stringify(page()) === JSON.stringify({ rows: 10, label: "1 / 3", first: "1", prev: true, next: false }) && getComputedStyle(t.querySelector("td.n")).textAlign === "right" && t.querySelectorAll("td.n").length === 10, JSON.stringify(page()));
      return out;
    }, W);
    for (const [name, pass, detail] of await inspect()) ok("[data parts] " + name, pass, detail);

    // the pager: Next twice (a page of five), Back once, and a redraw of the card keeps the page
    const tableAt = () => page.evaluate(() => { const t = document.querySelector('.tcard[data-id="tbl"] .dv'); return { rows: t.querySelectorAll("tbody tr").length, label: t.querySelector(".dvpg span").textContent, first: t.querySelector("tbody td").textContent, prev: t.querySelector(".pv").disabled, next: t.querySelector(".nx").disabled, focus: document.activeElement && document.activeElement.className }; });
    const press = (cls) => page.evaluate((c) => document.querySelector(`.tcard[data-id="tbl"] .${c}`).click(), cls);
    await press("nx"); const second = await tableAt();
    await press("nx"); const third = await tableAt();
    await press("pv"); const back = await tableAt();
    ok("[data parts] Table: Next goes to 2 / 3 (rows 11 to 20) and 3 / 3 (five rows, Next off, focus on Back), Back returns to 2 / 3",
      JSON.stringify([second.rows, second.label, second.first, second.prev]) === '[10,"2 / 3","11",false]' && JSON.stringify([third.rows, third.label, third.first, third.next, third.focus]) === '[5,"3 / 3","21",true,"pv"]' && back.label === "2 / 3" && back.first === "11",
      JSON.stringify([second, third, back]));
    await mount("ko");
    await drawn();
    const kept = await tableAt();
    ok("[data parts] Table: the card drawn again shows the page it was on", kept.label === "2 / 3" && kept.first === "11", JSON.stringify(kept));

    // the series colours: the accent first, then the ring of Palette.cs, in both themes
    const palette = readFileSync(join(here, "..", "..", "Ui", "Theme", "Palette.cs"), "utf8"), accents = {};
    for (const m of palette.matchAll(/new\("(\w+)",\s*Tr\([^)]*\),\s*0x[0-9A-F]{2}([0-9A-F]{6}),\s*0x[0-9A-F]{2}([0-9A-F]{6})/gi)) accents[m[1]] = { dark: "#" + m[2].toUpperCase(), light: "#" + m[3].toUpperCase() };
    const ring = ["sky", "mint", "lemon", "rose", "lavender"], rgb = (hex) => `rgb(${[1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)).join(", ")})`;
    const shades = (theme) => page.evaluate((theme) => {
      document.documentElement.dataset.theme = theme;
      const probe = document.createElement("i");
      document.body.appendChild(probe);
      const read = (v) => { probe.style.color = v; return getComputedStyle(probe).color; };
      const out = { series: [1, 2, 3, 4, 5, 6].map((k) => read(`var(--s${k})`)), accent: read("var(--accent)") };
      probe.remove();
      return out;
    }, theme);
    for (const theme of ["dark", "light"]) {
      const got = await shades(theme);
      ok(`[data parts] series colours in the ${theme} theme: the accent, then sky, mint, lemon, rose, lavender from Palette.cs`,
        got.series[0] === got.accent && got.series.slice(1).join() === ring.map((k) => rgb(accents[k][theme])).join(), got.series.join(" | "));
    }

    // colours and contrast of what is drawn, in both themes, and a picture of each
    const contrast = (a, b) => ratio(a, b);
    for (const theme of ["dark", "light"]) {
      await page.evaluate((theme) => { document.documentElement.dataset.theme = theme; }, theme);
      const seen = await page.evaluate(() => {
        const rgba = (v) => (v.match(/[\d.]+/g) || []).map(Number), pure = [], words = new Map(), ground = rgba(getComputedStyle(document.querySelector(".tcard")).backgroundColor);
        for (const e of document.querySelectorAll(".tcard *")) {
          const cs = getComputedStyle(e), svg = e instanceof SVGElement, hasText = [...e.childNodes].some((n) => n.nodeType === 3 && n.nodeValue.trim());
          for (const [prop, v] of [["fill", svg ? cs.fill : "none"], ["stroke", svg ? cs.stroke : "none"], ["color", hasText && !svg ? cs.color : "none"], ["background", cs.backgroundColor], ["border", parseFloat(cs.borderBottomWidth) > 0 ? cs.borderBottomColor : "none"]]) {
            const c = rgba(v);
            if (c.length >= 3 && (c[3] === undefined || c[3] > 0) && c[0] === c[1] && c[1] === c[2] && (c[0] === 0 || c[0] === 255)) pure.push(`${e.tagName}.${e.getAttribute("class")} ${prop} ${v}`);
          }
          if (hasText && !e.closest("button:disabled") && !(e instanceof SVGTitleElement)) words.set(svg ? cs.fill : cs.color, e.textContent.trim().slice(0, 12));
        }
        return { pure, ground, words: [...words].map(([c, t]) => ({ c: rgba(c), t })) };
      });
      const low = seen.words.filter((w) => contrast(w.c.slice(0, 3), seen.ground.slice(0, 3)) < 4.5);
      ok(`[data parts] ${theme}: no pure white or black anywhere, and every text colour reads at 4.5:1 on the card`, !seen.pure.length && !low.length && seen.words.length >= 3,
        [...seen.pure.slice(0, 4), ...low.map((w) => `${w.t} ${contrast(w.c.slice(0, 3), seen.ground.slice(0, 3)).toFixed(2)}`)].join("\n") || `${seen.words.length} text colours, lowest ${Math.min(...seen.words.map((w) => contrast(w.c.slice(0, 3), seen.ground.slice(0, 3)))).toFixed(2)}:1`);
      writeFileSync(join(SHOTS, `40-data-parts-${theme}.png`), Buffer.from(await page.screenshot({ type: "png", fullPage: true })));
    }

    // the page's own language names the folded slice and the parts
    await page.evaluate(() => { document.documentElement.dataset.theme = "dark"; });
    await mount("en");
    await drawn();
    const english = await page.evaluate(() => ({ other: [...document.querySelectorAll('.tcard[data-id="pie"] text')].map((t) => t.textContent).includes("Other"), label: document.querySelector('.tcard[data-id="pie"] svg').getAttribute("aria-label"), back: document.querySelector('.tcard[data-id="tbl"] .pv').getAttribute("aria-label") }));
    ok("[data parts] with <html lang=\"en\"> the folded slice is Other and the names are English", english.other && /^Pie chart/.test(english.label) && english.back === "Previous page", JSON.stringify(english));
    ok("[data parts] no console or page error and no request (nothing else loaded)", !problems.length, problems.slice(0, 6).join("\n"));
    await page.close();
    await context.close();
  });
} finally {
  await browser.close();
  for (const h of hosts) await h.close();
}
console.log(`\n${passed + failed} checks: ${passed} passed, ${failed} failed${leftOut ? `, ${leftOut} left for the parts not built yet` : ""}`);
console.log(`viewer.html ${Buffer.byteLength(html)} bytes, sha256 ${sha256(Buffer.from(html))}`);
process.exit(failed ? 1 : 0);
