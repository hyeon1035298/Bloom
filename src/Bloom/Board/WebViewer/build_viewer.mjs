// Builds viewer.html, the one self-contained page BoardHostServer serves at /b/<boardId>, from src/:
//   src/shell.html   the page with /*{{CSS}}*/ and /*{{JS}}*/ slots
//   src/styles.css   all the styles
//   src/js/NN-*.js   the script, joined in name order inside one function scope
//   ../A2ui/Catalogs  the live cards' catalogs and icon table (the files the C# core embeds), put in before
//                     62-a2ui-core.js as A2UI_DATA without their prose (descriptions, instructions, titles)
//   ../OpenUi/Library the live cards' OpenUI library (the file the C# side embeds), put in before
//                     61-livecard-library.js as OPENUI_LIBRARY, also without its prose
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

const catalogs = join(here, "..", "A2ui", "Catalogs");
const library = join(here, "..", "OpenUi", "Library", "bloom-board.library.json");
// Schema keywords that only explain (JSON Schema annotations and the catalog's notes for agents); a renderer reads
// none of them, so the page leaves them out. Only string values go: a property that happens to be called "title" or
// "description" is a schema object and stays.
const PROSE = new Set(["description", "instructions", "title", "$schema"]);
const lean = (v) => (Array.isArray(v) ? v.map(lean) : v && typeof v === "object"
  ? Object.fromEntries(Object.entries(v).filter(([k, x]) => !(PROSE.has(k) && typeof x === "string")).map(([k, x]) => [k, lean(x)])) : v);
/** The catalogs and icons the page carries: { basic, board, icons }. */
function a2uiData() {
  const json = (name) => JSON.parse(read(join(catalogs, name + ".json")));
  return { basic: lean(json("basic-v1.catalog")), board: lean(json("bloom-board-v1.catalog")), icons: json("icons").icons };
}

export function build() {
  const shell = read(join(src, "shell.html"));
  const css = read(join(src, "styles.css")).trim();
  const files = readdirSync(join(src, "js")).filter((f) => /^\d\d-[\w-]+\.js$/.test(f)).sort();
  const data = `const A2UI_DATA = ${JSON.stringify(a2uiData())};`;
  const parts = files.map((f) => `/* ---- ${f} ---- */\n${read(join(src, "js", f)).trim()}`);
  const core = files.findIndex((f) => f.startsWith("62-"));
  if (core < 0) throw new Error("build_viewer: 62-a2ui-core.js is missing");
  parts.splice(core, 0, `/* ---- A2UI_DATA from Board/A2ui/Catalogs ---- */\n${data}`);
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
console.log(`  from shell.html + styles.css + ${files.length} scripts: ${files.join(", ")} + the A2UI catalogs`);
