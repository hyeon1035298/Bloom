// Colour maths for the colour token card: the 50–950 OKLCH scale (as Bloom.Board.Design.TonalScale lays it out, used
// only when a card carries no colours of its own), WCAG 2 contrast and APCA Lc.
const SCALE_STEPS = [50, 100, 200, 300, 400, 500, 600, 700, 800, 900, 950];
const ANCHOR_L = [0.975, 0.94, 0.875, 0.795, 0.7, 0.605, 0.515, 0.425, 0.335, 0.245, 0.175];
const toLin = (c) => { c /= 255; return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4; };
const toSrgb = (c) => { c = clamp(c, 0, 1); return Math.round(255 * (c <= 0.0031308 ? 12.92 * c : 1.055 * c ** (1 / 2.4) - 0.055)); };
function parseHex(hex) {
  let t = str(hex).trim().replace(/^#/, "");
  if (/^[0-9a-fA-F]{3}$/.test(t)) t = t.split("").map((c) => c + c).join("");
  if (/^[0-9a-fA-F]{8}$/.test(t)) t = t.slice(0, 6);
  if (!/^[0-9a-fA-F]{6}$/.test(t)) return null;
  return [0, 2, 4].map((i) => parseInt(t.slice(i, i + 2), 16));
}
const toHex = (rgb) => "#" + rgb.map((x) => clamp(Math.round(x), 0, 255).toString(16).padStart(2, "0")).join("").toUpperCase();
/** A hex colour safe to put in a style; null when it is not one. */
const cssHex = (hex) => { const c = parseHex(hex); return c ? toHex(c) : null; };
/** A mark's colour with the two extremes pulled in a hair, so a stroke left at the default pure black draws as ink, not as a hole. */
function inkHex(hex, fallback) {
  const c = parseHex(hex);
  if (!c) return fallback;
  if (c[0] + c[1] + c[2] <= 30) return "#18181B";
  if (c[0] + c[1] + c[2] >= 750) return "#FAFAFA";
  return toHex(c);
}
function toOklch([r, g, b]) {
  r = toLin(r); g = toLin(g); b = toLin(b);
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b), m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b), sv = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
  const L = 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * sv, a = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * sv, bb = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * sv;
  return [L, Math.hypot(a, bb), (Math.atan2(bb, a) * 180 / Math.PI + 360) % 360];
}
function oklchToLinear(L, C, hDeg) {
  const a = C * Math.cos(hDeg * Math.PI / 180), b = C * Math.sin(hDeg * Math.PI / 180);
  const l = (L + 0.3963377774 * a + 0.2158037573 * b) ** 3, m = (L - 0.1055613458 * a - 0.0638541728 * b) ** 3, sv = (L - 0.0894841775 * a - 1.291485548 * b) ** 3;
  return [4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * sv, -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * sv, -0.0041960863 * l - 0.7034186147 * m + 1.707614701 * sv];
}
function oklchToRgb(L, C, hDeg) {
  let c = C;
  for (let i = 0; i < 60; i++) { const v = oklchToLinear(L, c, hDeg); if (v.every((x) => x >= -0.0005 && x <= 1.0005)) return v.map(toSrgb); c *= 0.97; }
  return oklchToLinear(L, 0, hDeg).map(toSrgb);
}
const oklchLabel = (rgb) => { const [L, C, H] = toOklch(rgb); return `oklch(${L.toFixed(2)} ${C.toFixed(2)} ${H.toFixed(0)})`; };
const chromaBell = (L) => Math.sin(Math.PI * clamp((L - 0.06) / 0.94, 0.04, 0.96));
/** The 11 steps for a seed, the seed kept verbatim at its nearest lightness anchor; { colors: [rgb], seedIndex }. */
function tonalScale(seedRgb) {
  const [sL, sC, sH] = toOklch(seedRgb);
  let seedIndex = 0;
  ANCHOR_L.forEach((l, i) => { if (Math.abs(l - sL) < Math.abs(ANCHOR_L[seedIndex] - sL)) seedIndex = i; });
  const neutral = sC < 0.005;
  const peak = neutral ? 0 : Math.min(0.32, Math.max(sC, sC / Math.max(0.35, chromaBell(sL))));
  const top = ANCHOR_L[0], bottom = ANCHOR_L[10], anchor = ANCHOR_L[seedIndex];
  const colors = ANCHOR_L.map((al, i) => {
    if (i === seedIndex) return seedRgb.slice();
    const L = clamp(i < seedIndex ? sL + (top - sL) * ((al - anchor) / (top - anchor)) : sL - (sL - bottom) * ((anchor - al) / (anchor - bottom)), 0, 1);
    return oklchToRgb(L, neutral ? 0 : peak * chromaBell(L), sH);
  });
  return { colors, seedIndex };
}
const PALETTE_MAX = 16;
/** The colours a colour token card shows, as { steps, colors, seedIndex, palette }:
    its own palette when it has one colour per step; for a card whose colours were taken from a frame or from chosen
    cards (sourceMode other than Seed), those colours as they are, numbered from 1 (`palette` true), never a scale
    made again from one of them; else the scale made from its seed. */
function tokenScale(token) {
  const steps = Array.isArray(token.scaleSteps) && token.scaleSteps.length ? token.scaleSteps.filter((n) => Number.isFinite(n)).slice(0, 16) : SCALE_STEPS;
  const listed = (Array.isArray(token.paletteHex) ? token.paletteHex : []).map(parseHex);
  const seed = parseHex(token.seedHex);
  const seedAt = (colors) => { let at = -1; if (seed) colors.forEach((c, i) => { if (c.join() === seed.join()) at = i; }); return at; };
  if (listed.length === steps.length && listed.every(Boolean)) return { steps, colors: listed, seedIndex: seedAt(listed), palette: false };
  if (str(token.sourceMode) && token.sourceMode !== "Seed") {
    const colors = listed.filter(Boolean).slice(0, PALETTE_MAX);
    if (colors.length) return { steps: colors.map((_, i) => i + 1), colors, seedIndex: seedAt(colors), palette: true };
  }
  if (!seed) return { steps: [], colors: [], seedIndex: -1, palette: false };
  const made = tonalScale(seed);
  return { steps: SCALE_STEPS, colors: made.colors, seedIndex: made.seedIndex, palette: false };
}
const relLum = (c) => 0.2126 * toLin(c[0]) + 0.7152 * toLin(c[1]) + 0.0722 * toLin(c[2]);
const wcagRatio = (a, b) => { const x = relLum(a), y = relLum(b); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
const apcaY = (c) => { const y = 0.2126729 * (c[0] / 255) ** 2.4 + 0.7151522 * (c[1] / 255) ** 2.4 + 0.072175 * (c[2] / 255) ** 2.4; return y < 0.022 ? y + (0.022 - y) ** 1.414 : y; };
function apcaLc(text, bg) {
  const yt = apcaY(text), yb = apcaY(bg);
  if (yb > yt) { const v = (yb ** 0.56 - yt ** 0.57) * 1.14; return v < 0.1 ? 0 : (v - 0.027) * 100; }
  const v = (yb ** 0.65 - yt ** 0.62) * 1.14; return v > -0.1 ? 0 : (v + 0.027) * 100;
}
function contrastOf(fg, bg) {
  const wc = wcagRatio(fg, bg);
  return { wc, lc: Math.round(Math.abs(apcaLc(fg, bg))), grade: wc >= 7 ? "AAA" : wc >= 4.5 ? "AA" : "미달" };
}
/** Up to five colours an image is made of, for a pasted image's palette strip. */
function imagePalette(bitmap) {
  const n = 24, cv = document.createElement("canvas");
  cv.width = n; cv.height = n;
  const ctx = cv.getContext("2d", { willReadFrequently: true });
  ctx.drawImage(bitmap, 0, 0, n, n);
  const px = ctx.getImageData(0, 0, n, n).data, buckets = new Map();
  for (let i = 0; i < px.length; i += 4) {
    if (px[i + 3] < 128) continue;
    const key = (px[i] >> 5) << 6 | (px[i + 1] >> 5) << 3 | (px[i + 2] >> 5);
    const b = buckets.get(key) || [0, 0, 0, 0];
    b[0] += px[i]; b[1] += px[i + 1]; b[2] += px[i + 2]; b[3]++;
    buckets.set(key, b);
  }
  return Array.from(buckets.values()).sort((a, b) => b[3] - a[3]).slice(0, 5).map((b) => toHex([b[0] / b[3], b[1] / b[3], b[2] / b[3]]));
}
