// How cards, frames, links and stamps look on the board: the measures Bloom's own board paints with, in board units, and
// the small parts made from them. The classes they come from are in Ui/Board: BoardCardHeader, BoardPaintKit,
// BoardEdgeMarks, BoardImageStrip, BoardCardPainter, BoardPaper, BoardMarkupPainter and BoardStampLook. Colours, and the
// sizes only the style sheet needs, are the --cd-* and --st-* variables at the top of styles.css.
const CARD = Object.freeze({
  strip: 26,                                    // the title strip
  nameAt: 36, end: 10, gap: 8, nameSize: 13.5,  // in it: where the name starts, the room kept at the right end and between things there
  leastName: 96,                                // a name with less room than this gets nothing more beside it
  noteShare: 0.45, leastNote: 72,               // plain words beside a name: the share of the strip they may always have, and the least worth showing
  tagMost: 90, linkMost: 128, linkShare: 0.4, leaseShare: 0.45, // the widest plates in the strip
  small: 12, pillPad: 7, pillLead: 15,          // plates: their words, the room at each side, and an icon's or a dot's before the words
  pad: 12,                                      // from a card's side to what is in it
});
const EDGE = Object.freeze({ inset: 12, pin: 22, gap: 4 }); // the marks across the top edge of a card without a title strip
const PICTURE = Object.freeze({ strip: 24, leastBody: 56, most: 8, plateTall: 36, platesWide: 120, plateInset: 8 });
const BAND = Object.freeze({ top: 4, foot: 12, labels: 27, pair: 34, labelGap: 3, withPair: 40, withLabels: 24, sample: 46 }); // a colour card
const PAPER = Object.freeze({ padX: 14, padY: 13, line: 21, head: 15, headGap: 6, fold: 20 }); // a note
const TASKS = Object.freeze({ top: 6, foot: 4, done: 39, row: 30, line: 23 }); // a checklist: its rows with room to spare, and any other line

// Match the board's rounding at a half step, including the number printed above the strokes.
const nearestEven = (n) => n % 1 === 0.5 ? 2 * Math.round((n - 0.5) / 2) : Math.round(n);

/** BoardCardPainter.DrawRuler and RulerBar: one path per ink, and the last mark only when everything is done. */
function taskRuler(label, share, width, height, count) {
  const w = clamp(num(width, 240), 8, 8000), quarter = Math.max(1, nearestEven(w / 24)), last = quarter * 4;
  const reached = share <= 0 ? -1 : share >= 1 ? last : Math.min(nearestEven(share * last), last - 1);
  let lit = "", rest = "";
  for (let i = 0; i <= last; i++) {
    const inset = i % quarter ? (height === 8 ? 2 : 2.5) : 1;
    const stroke = "M" + (1 + i * (w - 2) / last).toFixed(2) + " " + inset + "V" + (height - inset);
    if (i <= reached) lit += stroke; else rest += stroke;
  }
  return h("div.taskruler", { role: "progressbar", "aria-label": label, "aria-valuemin": 0, "aria-valuemax": 100,
    "aria-valuenow": nearestEven(share * 100), "aria-valuetext": count },
    s("svg", { width: "100%", height, viewBox: `0 0 ${w} ${height}`, preserveAspectRatio: "none", "aria-hidden": "true", "stroke-width": 2, "stroke-linecap": "round" },
      lit && s("path", { d: lit, stroke: "var(--accent-fill)" }), rest && s("path", { d: rest, stroke: "var(--cd-track)" })));
}
const LINK = Object.freeze({ width: 1.8, dash: "5.4 4.5", least: 24, most: 160, neck: 8, head: 10, half: 5, dot: 3.5 });
const FRAME_STRIP = Object.freeze({ colours: 8, wide: 28, near: 0.05 }); // a frame's own colours at its foot
const STAMP = Object.freeze({ side: 72, reach: 1.4, tilt: -7, tall: 30, lead: 11, icon: 13, gap: 7, word: 13.5, end: 13 });
const CODE_FONT = 'Consolas, "Cascadia Mono", monospace', NARROW_FONT = '"Segoe UI", Roboto, sans-serif'; // a colour's HEX, and where that is too wide for its cell
const CARD_ICON = dict({ Image: "camera", ColorToken: "palette", Compare: "swap", Typo: "letters", FilePin: "clip", Markdown: "file", Ui: "sliders", AiTask: "sparkle" });

let cardRuler = null, cardFont = "";
/** How wide one line of `text` is at `px` in the page's font, or in `font`. */
function wide(text, px, weight = 400, font = "") {
  if (!cardRuler) { cardRuler = document.createElement("canvas").getContext("2d"); cardFont = getComputedStyle(document.body).fontFamily; }
  cardRuler.font = `${weight} ${px}px ${font || cardFont}`;
  return cardRuler.measureText(text).width;
}
/** Words on a small plate of their own, with an icon or a dot before them when given. */
function pill(words, { cls = "", glyph, dot, most } = {}) {
  return h("span.cpill" + cls, { style: most ? { maxWidth: most + "px" } : null },
    glyph ? h("i", { html: ic(glyph, 11, 2) }) : dot ? h("i.cpdot", { style: { background: dot } }) : null, h("span.cut", words));
}
const pillWidth = (words, lead, most = Infinity) => Math.min(most, Math.ceil(wide(words, CARD.small)) + CARD.pillPad * 2 + (lead ? CARD.pillLead : 0));
/** The site a card came from, as its link mark names it (the host's Bloom keeps the address with the card); "" for none. */
function sourceHost(it) {
  const url = str(it.sourceUrl).trim();
  if (!url) return "";
  try { return new URL(url).hostname.replace(/^www\./i, "") || "출처"; } catch { return "출처"; }
}
/** No title strip: a note is written on from its top, and a picture in a frame takes its whole card. */
const isFramedPicture = (it, v) => it.kind === "Image" && !!str(it.frameId) && v.frames.some((f) => f.id === it.frameId);

/** A card's title strip: its kind's icon, its name, and at the right end what there is room for, the first of these
    nearest the end: a pin, the site it came from, 라이브, who is writing on it, a colour's HEX, and a faint note. */
function cardHead(it, name, { live, lease, hex, note, role } = {}) {
  const right = [];
  let room = it.w - CARD.nameAt - CARD.end; // what the name has left
  const put = (el, w) => { right.unshift(el); room -= w + CARD.gap; };
  const plate = (words, most, glyph, cls) => { if (room > CARD.leastName) put(pill(words, { cls, glyph, most }), pillWidth(words, !!glyph, most)); };
  const plain = (words, cls, font, data) => {
    if (!words || room <= CARD.leastName) return;
    const most = Math.max(room * CARD.noteShare, room - wide(name, CARD.nameSize, 600) - CARD.gap), w = wide(words, CARD.small, 400, font);
    if (most < CARD.leastNote && w > most) return; // only a stub of them would fit
    put(h("span.cnote.cut" + cls, { data, style: { maxWidth: Math.ceil(most) + "px" } }, words), Math.min(w, most));
  };
  if (it.locked) put(h("i.cpin", { title: "고정됨", html: ic("pin", 13, 1.8) }), 13);
  if (sourceHost(it)) plate(sourceHost(it), Math.min(CARD.linkMost, it.w * CARD.linkShare), "link");
  if (live) plate("라이브", CARD.tagMost);
  if (lease) plate(`${lease.nick} 편집 중`, it.w * CARD.leaseShare, "pen", ".lease");
  plain(hex, ".mono", CODE_FONT);
  plain(note, "", "", role ? { role } : null);
  return h("div.chead" + (live ? ".lhead" : ""), h("i.cicon", { html: ic(CARD_ICON[it.kind] || "file", 14, 1.7) }), h("b.grow.cut", name), right);
}
/** The same marks on a card without a title strip: across its top edge at the left, clear of its words. */
function edgeMarks(it) {
  const host = sourceHost(it), at = it.locked ? EDGE.pin + EDGE.gap : 0;
  if (!it.locked && !host) return null;
  return h("div.cedge", it.locked ? h("i.cpin", { title: "고정됨", html: ic("pin", 12, 1.9) }) : null,
    host ? pill(host, { glyph: "link", most: Math.min(CARD.linkMost, it.w - EDGE.inset * 2 - at) }) : null);
}
/** Off-white or near-black, whichever reads better on `rgb`. */
const inkOn = (rgb) => (wcagRatio([250, 250, 250], rgb) >= wcagRatio([20, 20, 24], rgb) ? "#FAFAFA" : "#141418");

/* ---- stamps: a capsule with an icon and a word, the same colours in either theme ---- */
// The built-in stamp pack. `box` is how wide a stamp set with one click is stored, STAMP_BOX high.
const STAMP_BOX = 32;
const STAMPS = dict({
  approve: { text: "승인", icon: "check", box: 92, color: "#4FC47F", ink: "#10281A" },
  revise: { text: "수정", icon: "pencil", box: 62, color: "#EE8378", ink: "#351312" },
  question: { text: "질문", icon: "ask", box: 84, color: "#DBAB4C", ink: "#2F2002" },
  good: { text: "좋음", icon: "thumb", box: 92, color: "#4FC47F", ink: "#10281A" },
  star: { text: "중요", icon: "star", box: 91, color: "#DBAB4C", ink: "#2F2002" },
  check: { text: "확인", icon: "eye", box: 92, color: "#66B5EB", ink: "#0C2536" },
  idea: { text: "아이디어", icon: "bulb", box: 98, color: "#B49CEF", ink: "#231B35" },
  hold: { text: "보류", icon: "pause", box: 62, color: "#B4B4BA", ink: "#232324" },
});
const STAMP_ALIAS = dict({ ok: "approve", approved: "approve", fix: "revise", edit: "revise", ask: "question", checked: "check", like: "good" });
const stampWords = new Map(); // how wide each word is, measured once: the eraser asks for every stamp as it moves
/** A stamp's looks and the width of its capsule, which is STAMP.tall high. A kind from a newer Bloom shows its name. */
function stampLook(kind) {
  const name = str(kind).trim(), known = STAMPS[STAMPS[name] ? name : STAMP_ALIAS[name]];
  const look = known || { text: Array.from(name || "표시").slice(0, 8).join(""), icon: "flag", color: STAMPS.hold.color, ink: STAMPS.hold.ink };
  if (!stampWords.has(look.text)) stampWords.set(look.text, Math.ceil(wide(look.text, STAMP.word, 600)));
  return { ...look, w: STAMP.lead + STAMP.icon + STAMP.gap + stampWords.get(look.text) + STAMP.end };
}
/** The capsule by itself, upright, `w` by STAMP.tall. */
function stampSvg(kind) {
  const { text, icon: name, color, ink, w } = stampLook(kind), T = STAMP.tall;
  const plate = (x, y, across, fill, opacity) => s("rect", { x, y, width: across, height: T, rx: T / 2, fill, "fill-opacity": opacity });
  const svg = s("svg", { viewBox: `0 0 ${w} ${T}`, width: "100%", height: "100%", preserveAspectRatio: "xMidYMid meet", "data-art": "" },
    plate(2, 4, w - 4, "#141418", 0.125), plate(1, 2, w - 2, "#141418", 0.22), plate(0, 0, w, color)); // its shadow, the farther the fainter
  const k = STAMP.icon / 24, g = s("g", { transform: `translate(${STAMP.lead} ${(T - STAMP.icon) / 2}) scale(${k})`, stroke: "currentColor", "stroke-width": 2, "stroke-linecap": "round", "stroke-linejoin": "round" });
  g.innerHTML = ICON[name];
  const t = s("text", { x: STAMP.lead + STAMP.icon + STAMP.gap, y: T / 2 + STAMP.word * 0.355, "font-size": STAMP.word, "font-weight": 600, fill: "currentColor" });
  t.textContent = text;
  svg.append(g, t);
  svg.style.color = ink;
  return { svg, w };
}
/** Where the capsule of the stamp `o` stands in its box: its width and scale, the middle it lies about, and its whole
    turn. Bloom's board sets stamps in a square; a box clearly wider than tall is one set on a page like this, whose
    height is the capsule's own. */
function stampPlace(o) {
  const { w } = stampLook(o.stampKind), side = o.w > o.h * 1.5 ? o.h * STAMP.side / STAMP_BOX : Math.min(o.w, o.h);
  return { w, scale: Math.min(side / STAMP.side, o.w * STAMP.reach / w), x: o.x + o.w / 2, y: o.y + o.h / 2, turn: STAMP.tilt + num(o.rotation) };
}
/** Whether the board point `p` is on the stamp as it is drawn: on its capsule, or in the box of one with a picture of its own. */
function hitsStamp(o, p) {
  if (isSha256(o.customAssetHash)) return p.x >= o.x && p.y >= o.y && p.x <= o.x + o.w && p.y <= o.y + o.h;
  const { w, scale, x, y, turn } = stampPlace(o), a = -turn * Math.PI / 180, dx = p.x - x, dy = p.y - y, R = STAMP.tall / 2;
  const cx = (dx * Math.cos(a) - dy * Math.sin(a)) / scale, cy = (dx * Math.sin(a) + dy * Math.cos(a)) / scale; // on the upright capsule, from its middle
  return Math.hypot(cx - clamp(cx, R - w / 2, w / 2 - R), cy) <= R;
}

/* ---- frames and links ---- */
/** The colours that come up most among a frame's cards, a card's first colours counting most and near-equal ones
    counted together. */
function frameColours(cards) {
  const found = [];
  const lab = (c) => { const [L, C, H] = toOklch(c), a = H * Math.PI / 180; return [L, C * Math.cos(a), C * Math.sin(a)]; };
  const count = (hex, weight) => {
    const c = parseHex(hex);
    if (!c) return;
    const at = lab(c), near = found.find((f) => Math.hypot(f.at[0] - at[0], f.at[1] - at[1], f.at[2] - at[2]) < FRAME_STRIP.near);
    if (near) near.weight += weight; else if (found.length < 64) found.push({ hex: toHex(c), at, weight });
  };
  for (const it of cards) {
    const own = it.image || it.colorToken;
    if (it.colorToken && str(it.colorToken.seedHex)) count(it.colorToken.seedHex, 6);
    if (own && Array.isArray(own.paletteHex)) own.paletteHex.forEach((hex, i) => count(hex, Math.max(1, 6 - i)));
  }
  return found.sort((a, b) => b.weight - a.weight).slice(0, FRAME_STRIP.colours).map((f) => f.hex);
}
/** A link between two boxes: out of the sides that face each other, whichever way has the wider gap. Returns its curve,
    its arrowhead and where it starts. */
function linkPath(a, b) {
  const gapX = Math.max(b.x - a.x - a.w, a.x - b.x - b.w), gapY = Math.max(b.y - a.y - a.h, a.y - b.y - b.h);
  const ca = { x: a.x + a.w / 2, y: a.y + a.h / 2 }, cb = { x: b.x + b.w / 2, y: b.y + b.h / 2 }, along = gapX >= gapY;
  const way = (along ? cb.x >= ca.x : cb.y >= ca.y) ? 1 : -1, ux = along ? way : 0, uy = along ? 0 : way;
  const from = { x: ca.x + ux * a.w / 2, y: ca.y + uy * a.h / 2 }, to = { x: cb.x - ux * b.w / 2, y: cb.y - uy * b.h / 2 };
  // by the distance along the way it leaves, so two ends close together don't loop back on themselves
  const reach = clamp(Math.abs((to.x - from.x) * ux + (to.y - from.y) * uy) / 2, LINK.least, LINK.most);
  const at = (p, d, side = 0) => `${r2(p.x + ux * d - uy * side)} ${r2(p.y + uy * d + ux * side)}`;
  return { from, line: `M${at(from, 0)}C${at(from, reach)} ${at(to, -reach)} ${at(to, -LINK.neck)}`, head: `M${at(to, 0)}L${at(to, -LINK.head, LINK.half)} ${at(to, -LINK.head, -LINK.half)}Z` };
}
