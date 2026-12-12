// Builds viewer.html, the one self-contained page BoardHostServer serves at /b/<boardId>, from src/:
//   src/shell.html   the page with /*{{CSS}}*/ and /*{{JS}}*/ slots
//   src/styles.css   all the styles, then the charts' series colours written from the accent table (Ui/Theme)
//   src/js/NN-*.js   the script, joined in name order inside one function scope
//   ../OpenUi/Library the live cards' OpenUI library (the file the C# side embeds), put in before
//                     61-livecard-library.js as OPENUI_LIBRARY without its prose (descriptions, titles)
// No dependency, no network, no timestamp: the same sources always give the same bytes.
// The page is made to run under `script-src 'nonce-…'` with no 'unsafe-inline': it holds the text <script> exactly
// once (BoardHostServer puts the response's nonce there) and no inline event handler; the build fails otherwise.
// usage: node build_viewer.mjs            writes viewer.html and prints its size and SHA-256
//        node build_viewer.mjs --check    exit 1 when viewer.html is not what the sources build now
import { readFileSync, writeFileSync, readdirSync, existsSync } from "node:fs";
import { createHash } from "node:crypto";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const src = join(here, "src");
const read = (p) => readFileSync(p, "utf8").replace(/^﻿/, "").replace(/\r\n?/g, "\n");

const library = join(here, "..", "OpenUi", "Library", "bloom-board.library.json");
// Schema keywords that only explain (JSON Schema annotations and the library's notes for agents); a renderer reads
// none of them, so the page leaves them out. Only string values go: a property that happens to be called "title" or
// "description" is a schema object and stays.
const PROSE = new Set(["description", "instructions", "title", "$schema"]);
const lean = (v) => (Array.isArray(v) ? v.map(lean) : v && typeof v === "object"
  ? Object.fromEntries(Object.entries(v).filter(([k, x]) => !(PROSE.has(k) && typeof x === "string")).map(([k, x]) => [k, lean(x)])) : v);

// The series colours of the live cards' charts (--s1 to --s6), one block of styles written from the accent table of
// Ui/Theme/Palette.cs so that no colour value lives twice. Series 1 is the page's accent; the others follow the ring
// rose, lavender, tangerine, sky, mint, lemon from the accent on. The page's accent is rose, so the ring goes
// lavender, tangerine, sky, mint, lemon after it; the build stops when styles.css names another accent.
const palette = join(here, "..", "..", "Ui", "Theme", "Palette.cs");
const SERIES_RING = ["rose", "lavender", "tangerine", "sky", "mint", "lemon"];
function seriesColours(css) {
  const found = new Map();
  for (const m of read(palette).matchAll(/new\("(\w+)",\s*Tr\([^)]*\),\s*0x[0-9A-F]{2}([0-9A-F]{6}),\s*0x[0-9A-F]{2}([0-9A-F]{6})/gi)) found.set(m[1], { dark: "#" + m[2].toUpperCase(), light: "#" + m[3].toUpperCase() });
  const missing = SERIES_RING.filter((k) => !found.has(k));
  if (missing.length) throw new Error("build_viewer: the accent table has no " + missing.join(", "));
  const accent = (scope) => new RegExp(`${scope}\\s*\\{[^}]*?--accent:\\s*(#[0-9A-Fa-f]{6})`).exec(css)?.[1]?.toUpperCase();
  if (accent(":root") !== found.get("rose").dark || accent('html\\[data-theme="light"\\]') !== found.get("rose").light) {
    throw new Error("build_viewer: the page's accent is no longer the rose of the accent table, so the series ring would start in the wrong place");
  }
  const set = (theme) => ["  --s1: var(--accent);", ...SERIES_RING.slice(1).map((k, i) => `  --s${i + 2}: ${found.get(k)[theme]};`)].join("\n");
  return `/* series colours of the live cards' charts, from the accent table by build_viewer.mjs */\n:root {\n${set("dark")}\n}\nhtml[data-theme="light"] {\n${set("light")}\n}`;
}
export function build() {
  const shell = read(join(src, "shell.html"));
  const style = read(join(src, "styles.css")).trim();
  const css = style + "\n\n" + seriesColours(style);
  const files = readdirSync(join(src, "js")).filter((f) => /^\d\d-[\w-]+\.js$/.test(f)).sort();
  const parts = files.map((f) => `/* ---- ${f} ---- */\n${read(join(src, "js", f)).trim()}`);
  const libraryAt = files.findIndex((f) => f.startsWith("61-"));
  if (libraryAt < 0) throw new Error("build_viewer: 61-livecard-library.js is missing");
  parts.splice(libraryAt, 0, `/* ---- OPENUI_LIBRARY from Board/OpenUi/Library ---- */\nconst OPENUI_LIBRARY = ${JSON.stringify(lean(JSON.parse(read(library))))};`);
  const js = parts.join("\n\n");
  const fail = (m) => { throw new Error("build_viewer: " + m); };
  if (/<\/script/i.test(js)) fail("the script holds a closing script tag");
  if (/<\/style/i.test(css)) fail("the styles hold a closing style tag");
  for (const [name, text] of [["styles.css", css], ["js", js], ["shell.html", shell]]) {
    if (/@import|url\(\s*["']?(?:https?:)?\/\//i.test(text)) fail(`${name} points outside the page`);
    if (/<(?:link|script|img|iframe)\b[^>]*\b(?:src|href)\s*=\s*(?!["']?data:)/i.test(text)) fail(`${name} loads a file`);
  }
  if (!shell.includes("/*{{CSS}}*/") || !shell.includes("/*{{JS}}*/")) fail("shell.html lost a slot");
  if (!shell.includes("<script>\n/*{{JS}}*/\n</script>")) fail("shell.html must hold the script slot in a bare <script> tag");
  for (const [name, text] of [["js", js], ["shell.html", shell]]) {
    if (/<[a-z][^<>]*\son[a-z]+\s*=\s*["'`]/i.test(text)) fail(`${name} holds an inline event handler (an on…= attribute)`);
    if (/\bjavascript:/i.test(text)) fail(`${name} holds a javascript: address`);
  }
  if (/setAttribute\(\s*["'`]on/i.test(js) || /\b(?:eval|Function)\s*\(/.test(js) || /set(?:Timeout|Interval)\(\s*["'`]/.test(js)) fail("the script makes script from text (an on… attribute, eval, Function or a timer string)");
  const html = shell.replace("/*{{CSS}}*/", () => css).replace("/*{{JS}}*/", () => `(() => {\n"use strict";\n${js}\n})();`);
  if (html.split("<script>").length !== 2 || (html.match(/<script\b/gi) || []).length !== 1) fail("the page must hold exactly one <script> tag, written <script>: the host stamps its nonce there");
  return { html, files };
}

const out = join(here, "viewer.html");
const { html, files } = build();
const bytes = Buffer.from(html, "utf8");
const sha = createHash("sha256").update(bytes).digest("hex");
if (process.argv.includes("--check")) {
  const same = existsSync(out) && readFileSync(out).equals(bytes);
  console.log(same ? `viewer.html is current (${bytes.length} bytes, sha256 ${sha})` : "viewer.html is STALE: run node build_viewer.mjs");
  process.exit(same ? 0 : 1);
}
writeFileSync(out, bytes);
console.log(`viewer.html  ${bytes.length} bytes (${(bytes.length / 1024).toFixed(1)} KB)  sha256 ${sha}`);
console.log(`  from shell.html + styles.css + ${files.length} scripts: ${files.join(", ")} + the OpenUI library`);
