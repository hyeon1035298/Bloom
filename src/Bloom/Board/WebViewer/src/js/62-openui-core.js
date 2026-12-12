// Live cards: the OpenUI Lang 1.0 interpreter, matching the rules and limits of Bloom.Board.OpenUi (C#).
// Zero dependencies, no dynamic code generation, no network, no timers, and no DOM access, so it runs
// identically under a browser nonce CSP and inside Node vm.Script.
//
// Public API (OpenUi):
//   OpenUi.limits                                           frozen limit constants (OpenUiLimits)
//   OpenUi.loadLibrary(spec, functions?)                    compiles a LibrarySpec JSON and optional host functions
//   OpenUi.validateLibrary(spec)                            checks a LibrarySpec JSON and returns an array of issues
//   OpenUi.parse(library, program)                          batch-parses a program into a ParseResult
//   OpenUi.stream(library)                                  creates a chunked StreamParser ({ push, set, getResult, finish, open })
//   OpenUi.merge(oldProgram, patch)                         merges a statement patch into an existing program (section 7)
//   OpenUi.tryMerge(oldProgram, patch)                      merges a patch, returning { ok, program, error } on limit errors
//   OpenUi.open(library, program, persistedState?)          opens a reactive Session for rendering and user interaction
//   OpenUi.openResult(library, parseResult, persistedState?) opens a Session from an existing ParseResult
//   OpenUi.validate(value, rules)                           runs validation rules; returns null when valid or an error string
//   OpenUi.regexReason(pattern)                             returns null when a pattern rule regex is safe, or a rejection code
//   OpenUi.parseMessage(raw, streaming?)                    extracts active program content from optional ]]>openui: markers
//   OpenUi.summarize(target, library?)                      canonical JSON summary used by conformance fixtures
//   OpenUi.deepEquals(a, b)                                 structural value comparison
//   OpenUi.isNode(v) / OpenUi.isBinding(v) / OpenUi.isActionPlan(v)
//
// Session API (returned by OpenUi.open):
//   session.root                                            evaluated root OpenUiNode, or null when nothing renders
//   session.errors                                          OpenUiError[] from parsing, evaluation, and actions
//   session.unresolved                                      string[] of unresolved statement references
//   session.orphans                                         string[] of value statements unreachable from the entry
//   session.incomplete                                      boolean true when input ended inside a string or bracket
//   session.defaults                                        declared and auto-declared $state defaults
//   session.state()                                         full current store snapshot
//   session.getState(name)                                  reads one key from the store
//   session.getField(formName, fieldName)                   reads an unbound form or page-level field value
//   session.getFieldError(formName, fieldName)              reads the last validation error for a form field, or null
//   session.persistableState()                              only keys in the store whose values differ from defaults
//   session.setBinding(targetOrBinding, value)              writes a $variable binding and re-evaluates root
//   session.setField(formNameOrNode, name, value, type?)    writes a form or page-level field and re-evaluates root
//   session.trigger(nodeOrStatementId, propName?)           validates enclosing form, runs action plan, returns writes and events
//   session.summarize()                                     canonical conformance summary of the session
const OpenUi = (() => {
  "use strict";

  const L = Object.freeze({
    languageVersion: "1.0", maxProgramBytes: 64 * 1024, maxStatements: 400, maxExpressionDepth: 32,
    maxNodes: 600, maxEvaluationSteps: 20000, maxEachItems: 200, maxStateBytes: 64 * 1024,
    maxStateDepth: 32, maxStringLength: 8000, maxPatternLength: 256,
    maxRegexValueLength: 8000, maxRegexRepeat: 65535, maxRegexSteps: 200000,
  });

  /* ---- private tags so program data can never pose as AST, nodes, bindings, or action plans ---- */
  const SYM_AST = Symbol("openui.ast"), SYM_NODE = Symbol("openui.node"), SYM_PLAN = Symbol("openui.plan");
  const SYM_BIND = Symbol("openui.binding"), SYM_LIB = Symbol("openui.library"), INVALID = Symbol("openui.invalid");

  const isAST = (v) => v !== null && typeof v === "object" && v[SYM_AST] === true;
  const isNode = (v) => v !== null && typeof v === "object" && v[SYM_NODE] === true;
  const isActionPlan = (v) => v !== null && typeof v === "object" && v[SYM_PLAN] === true;
  const isBinding = (v) => v !== null && typeof v === "object" && v[SYM_BIND] === true;
  const isLibrary = (v) => v !== null && typeof v === "object" && v[SYM_LIB] === true;

  /* ---- prototype-safe dictionary and value helpers ---- */
  const FORBIDDEN = new Set(["__proto__", "constructor", "prototype"]);
  const isForbiddenKey = (k) => typeof k === "string" && FORBIDDEN.has(k);
  const dict = () => Object.create(null);
  const hasOwn = (o, k) => o !== null && typeof o === "object" && Object.prototype.hasOwnProperty.call(o, k);
  const putPlain = (o, k, v) => {
    if (!isForbiddenKey(k)) Object.defineProperty(o, k, { value: v, writable: true, enumerable: true, configurable: true });
    return o;
  };
  const isPlainObj = (v) =>
    v !== null && typeof v === "object" && !Array.isArray(v) && !isAST(v) && !isNode(v) && !isActionPlan(v) && !isBinding(v);

  function utf8Bytes(text) {
    let bytes = 0;
    for (let i = 0; i < text.length; i++) {
      const c = text.charCodeAt(i);
      if (c < 0x80) bytes += 1;
      else if (c < 0x800) bytes += 2;
      else if (c >= 0xd800 && c <= 0xdbff && i + 1 < text.length) {
        const d = text.charCodeAt(i + 1);
        if (d >= 0xdc00 && d <= 0xdfff) { bytes += 4; i++; } else bytes += 3;
      } else bytes += 3;
    }
    return bytes;
  }

  function deepEquals(a, b) {
    if (Object.is(a, b)) return true;
    if (a === null || b === null || typeof a !== "object" || typeof b !== "object") return false;
    if (Array.isArray(a) !== Array.isArray(b)) return false;
    if (Array.isArray(a)) {
      if (a.length !== b.length) return false;
      for (let i = 0; i < a.length; i++) if (!deepEquals(a[i], b[i])) return false;
      return true;
    }
    const ka = Object.keys(a), kb = Object.keys(b);
    if (ka.length !== kb.length) return false;
    for (let i = 0; i < ka.length; i++) {
      const k = ka[i];
      if (!hasOwn(b, k) || !deepEquals(a[k], b[k])) return false;
    }
    return true;
  }

  /** Deep-clones data into null-prototype objects while stripping forbidden keys. */
  function cloneSafe(v, depth = 0) {
    if (v === undefined || v === null || typeof v !== "object") return v === undefined ? null : v;
    if (depth > L.maxStateDepth + 4) return null;
    if (Array.isArray(v)) return v.map((item) => cloneSafe(item, depth + 1));
    if (isNode(v) || isActionPlan(v) || isBinding(v) || isAST(v)) return v;
    const out = dict();
    for (const k of Object.keys(v)) if (!isForbiddenKey(k)) out[k] = cloneSafe(v[k], depth + 1);
    return out;
  }

  /** Converts internal null-prototype data back to standard objects for host callers and events. */
  function toPlainData(v) {
    if (v === undefined) return undefined;
    if (v === null || typeof v !== "object") return v;
    if (Array.isArray(v)) return v.map((item) => { const x = toPlainData(item); return x === undefined ? null : x; });
    const out = {};
    for (const k of Object.keys(v)) {
      if (isForbiddenKey(k)) continue;
      const x = toPlainData(v[k]);
      if (x !== undefined) putPlain(out, k, x);
    }
    return out;
  }

  class LimitFault extends Error {
    constructor(source, code, message, statementId, component) {
      super(message);
      this.error = makeError(source, code, message, { statementId, component });
    }
  }
  const failLimit = (source, code, message, statementId, component) => {
    throw new LimitFault(source, code, message, statementId, component);
  };

  function makeError(source, code, message, extra) {
    const err = { source, code, message };
    if (extra) {
      if (extra.statementId != null) err.statementId = extra.statementId;
      if (extra.component) err.component = extra.component;
      if (extra.path) err.path = extra.path;
      if (extra.toolName != null) err.toolName = extra.toolName;
      if (extra.hint != null) err.hint = extra.hint;
      if (extra.severity != null) err.severity = extra.severity;
    }
    return err;
  }

  function checkStringLength(s, source, statementId, component) {
    if (typeof s === "string" && s.length > L.maxStringLength) {
      failLimit(source, "size-limit", `String length ${s.length} exceeds the limit of ${L.maxStringLength} characters.`, statementId, component);
    }
    return s;
  }

  /** Validates a state map against size, depth, string-length, and prototype-key rules. */
  function validateStateObject(obj, source = "runtime") {
    if (obj === null || typeof obj !== "object" || Array.isArray(obj)) failLimit(source, "size-limit", "State must be an object.");
    function walk(node, depth) {
      if (node === null || node === undefined) return;
      if (typeof node === "string") {
        if (node.length > L.maxStringLength) failLimit(source, "size-limit", `A state string exceeds ${L.maxStringLength} characters.`);
        return;
      }
      if (typeof node !== "object") return;
      if (depth >= L.maxStateDepth) failLimit(source, "depth-limit", `State nesting exceeds ${L.maxStateDepth} levels.`);
      if (Array.isArray(node)) { for (let i = 0; i < node.length; i++) walk(node[i], depth + 1); return; }
      for (const k of Object.keys(node)) {
        if (isForbiddenKey(k)) failLimit(source, "size-limit", `The state key "${k}" is not allowed.`);
        if (k.length > L.maxStringLength) failLimit(source, "size-limit", `A state key exceeds ${L.maxStringLength} characters.`);
        walk(node[k], depth + 1);
      }
    }
    walk(obj, 0);
    const json = JSON.stringify(obj);
    const bytes = utf8Bytes(json === undefined ? "null" : json);
    if (bytes > L.maxStateBytes) failLimit(source, "size-limit", `State size ${bytes} bytes exceeds the limit of ${L.maxStateBytes}.`);
  }

  /* ---- message framing & source text preparation (language.md 1.2, prompt.md 7) ---- */
  const MARKER_PREFIX = "]]>openui:";
  const RX_MARKER = /^\]\]>openui:([a-z]+)(?:\?(.*))?$/;
  const RX_RETRY = /([^\n])(?=\]\]>openui:content(?:\?|\r?\n|$))/g;
  const RX_RETRY_CUT = /[^\n](\]\]>[a-z:]*)$/;

  function decodeQueryPart(s) {
    try { return decodeURIComponent(s.replace(/\+/g, " ")); } catch { return s; }
  }

  function readMarkerAttributes(query = "") {
    const out = {};
    if (!query) return out;
    for (const pair of query.split("&")) {
      const eq = pair.indexOf("=");
      const key = decodeQueryPart(eq === -1 ? pair : pair.slice(0, eq));
      if (key && !isForbiddenKey(key)) putPlain(out, key, eq === -1 ? "" : decodeQueryPart(pair.slice(eq + 1)));
    }
    return out;
  }

  /** Extracts active program text from optional `]]>openui:` host marker lines. */
  function parseMessage(raw, streaming = false) {
    if (!raw.includes("]]>")) {
      const nl = raw.lastIndexOf("\n");
      const last = raw.slice(nl + 1).replace(/\r$/, "");
      const held = streaming && last !== "" && MARKER_PREFIX.startsWith(last);
      const content = held ? raw.slice(0, Math.max(nl, 0)).replace(/\r$/, "") : raw;
      return { content, context: null, attributes: {}, end: false };
    }
    let text = raw.replace(RX_RETRY, "$1\n");
    const cut = streaming ? RX_RETRY_CUT.exec(text) : null;
    if (cut && `${MARKER_PREFIX}content`.startsWith(cut[1])) text = text.slice(0, cut.index + 1);
    const lines = text.split("\n");
    const last = lines[lines.length - 1].replace(/\r$/, "");
    const held = streaming && last !== "" && (last.startsWith(MARKER_PREFIX) || MARKER_PREFIX.startsWith(last));
    if (held) lines.pop();

    const sections = [{ kind: null, attributes: {}, lines: [] }];
    const closeSection = () => {
      const body = sections[sections.length - 1].lines;
      if (body.length) body[body.length - 1] = body[body.length - 1].replace(/\r$/, "");
    };
    let endAt = -1;
    for (let i = 0; i < lines.length; i++) {
      const line = lines[i];
      const match = RX_MARKER.exec(line.replace(/\r$/, ""));
      if (!match) { sections[sections.length - 1].lines.push(line); continue; }
      closeSection();
      if (match[1] === "end") {
        endAt = sections.length - 1;
        if (i === lines.length - 2 && lines[i + 1] === "") break;
        continue;
      }
      sections.push({ kind: match[1], attributes: readMarkerAttributes(match[2]), lines: [] });
    }
    if (held) closeSection();

    let win = 0, ctx = -1;
    for (let i = 0; i < sections.length; i++) {
      if (sections[i].kind === "content") win = i;
      if (sections[i].kind === "context") ctx = i;
    }
    let context = ctx > win ? sections[ctx].lines.join("\n") : null;
    if (typeof context === "string") { try { context = JSON.parse(context); } catch { /* keep raw text */ } }
    const winner = sections[win];
    return { content: winner.lines.join("\n"), context, attributes: winner.attributes, end: endAt >= win };
  }

  const RX_STMT_START = /^\s*\$?[A-Za-z_]\w*\s*=(?!=)/;
  const RX_FENCE_LINE = /^[ \t]*```[ \t]*([\w.+-]*)[ \t]*(.*?)[ \t]*\r?$/;

  function openerCode(tag, rest) {
    if (RX_STMT_START.test(rest)) return rest;
    if (tag && /^=(?!=)/.test(rest)) return tag + " " + rest;
    return null;
  }

  function scanCodeLine(line, state) {
    for (let i = 0; i < line.length; i++) {
      const c = line[i];
      if (state.open) {
        if (c === "\\") i++;
        else if (c === '"') state.open = false;
      } else if (c === '"') state.open = true;
      else if (c === "(" || c === "[" || c === "{") state.depth++;
      else if ((c === ")" || c === "]" || c === "}") && state.depth > 0) state.depth--;
    }
  }

  const startsProgramBlock = (block) => RX_STMT_START.test(block.replace(/^(\s*(\/\/|#)[^\n]*\n)+/, ""));

  /** Extracts OpenUI Lang code from markdown fences, skipping `openui-js` blocks and prose. */
  function stripFences(input) {
    if (!input.includes("```")) return input;
    const blocks = [], outside = [];
    let body = null, script = false;
    const scan = { open: false, depth: 0 };
    for (const line of input.split("\n")) {
      const fence = scan.open ? null : RX_FENCE_LINE.exec(line);
      if (!fence) {
        if (script) continue;
        (body ?? outside).push(line);
        if (scan.open || scan.depth > 0 || body !== null || RX_STMT_START.test(line)) scanCodeLine(line, scan);
        continue;
      }
      scan.depth = 0;
      const tag = fence[1] ?? "", rest = fence[2] ?? "";
      if (body !== null) {
        if (!script) blocks.push(body.join("\n"));
        body = null; script = false;
        continue;
      }
      if (rest.includes("```")) continue;
      const code = openerCode(tag, rest);
      script = tag.toLowerCase() === "openui-js";
      body = code === null ? [] : [code];
    }
    if (body !== null && !script) blocks.push(body.join("\n"));
    if (blocks.some(startsProgramBlock)) return blocks.join("\n");
    const unfenced = outside.some((l) => RX_STMT_START.test(l));
    return unfenced || blocks.every((b) => b.trim() === "") ? outside.join("\n") : blocks.join("\n");
  }

  /** Strips `//` and `#` comments outside single- and double-quoted strings (including multi-line strings). */
  function stripComments(input) {
    let inStr = "";
    return input.split("\n").map((line) => {
      for (let i = 0; i < line.length; i++) {
        const c = line[i];
        if (inStr) {
          if (c === "\\" && i + 1 < line.length) { i++; continue; }
          if (c === inStr) inStr = "";
          continue;
        }
        if (c === '"' || c === "'") { inStr = c; continue; }
        if ((c === "/" && line[i + 1] === "/") || c === "#") return line.slice(0, i).trimEnd();
      }
      return line;
    }).join("\n");
  }

  const normalizeNewlines = (s) => (s.includes("\r") ? s.replace(/\r\n/g, "\n") : s);
  function preprocess(raw, streaming = false) {
    const content = normalizeNewlines(parseMessage(String(raw ?? ""), streaming).content);
    return stripComments(stripFences(content.trim())).trim();
  }

  /* ---- lexer (language.md 1.3) ---- */
  const T = Object.freeze({
    Newline: 0, LParen: 1, RParen: 2, LBrack: 3, RBrack: 4, LBrace: 5, RBrace: 6, Comma: 7, Colon: 8,
    Equals: 9, True: 10, False: 11, Null: 12, EOF: 13, Str: 14, Num: 15, Ident: 16, Type: 17, StateVar: 18,
    Dot: 19, Plus: 20, Minus: 21, Star: 22, Slash: 23, Percent: 24, EqEq: 25, NotEq: 26, Greater: 27,
    Less: 28, GreaterEq: 29, LessEq: 30, And: 31, Or: 32, Not: 33, Question: 34, BuiltinCall: 35,
  });

  const isAlpha = (c) => (c >= "a" && c <= "z") || (c >= "A" && c <= "Z") || c === "_";
  const isWord = (c) => isAlpha(c) || (c >= "0" && c <= "9");
  const isHex = (c) => (c >= "0" && c <= "9") || (c >= "a" && c <= "f") || (c >= "A" && c <= "F");

  function decodeDoubleString(body) {
    if (!body.includes("\\")) return body;
    let out = "";
    for (let i = 0; i < body.length; i++) {
      const c = body[i];
      if (c !== "\\") { out += c; continue; }
      if (i + 1 >= body.length) break;
      const esc = body[++i];
      switch (esc) {
        case '"': out += '"'; break;
        case "\\": out += "\\"; break;
        case "/": out += "/"; break;
        case "b": out += "\b"; break;
        case "f": out += "\f"; break;
        case "n": out += "\n"; break;
        case "r": out += "\r"; break;
        case "t": out += "\t"; break;
        case "u": {
          const hex = body.slice(i + 1, i + 5);
          if (hex.length === 4 && isHex(hex[0]) && isHex(hex[1]) && isHex(hex[2]) && isHex(hex[3])) {
            out += String.fromCharCode(parseInt(hex, 16)); i += 4;
          } else out += "u";
          break;
        }
        default: out += esc; break;
      }
    }
    return out;
  }

  function tokenize(src) {
    const tokens = [], n = src.length;
    let i = 0;
    while (i < n) {
      while (i < n && (src[i] === " " || src[i] === "\t" || src[i] === "\r")) i++;
      if (i >= n) break;
      const c = src[i];
      if (c === "\n") { tokens.push({ t: T.Newline, start: i }); i++; continue; }
      if (c === "(") { tokens.push({ t: T.LParen }); i++; continue; }
      if (c === ")") { tokens.push({ t: T.RParen }); i++; continue; }
      if (c === "[") { tokens.push({ t: T.LBrack }); i++; continue; }
      if (c === "]") { tokens.push({ t: T.RBrack }); i++; continue; }
      if (c === "{") { tokens.push({ t: T.LBrace }); i++; continue; }
      if (c === "}") { tokens.push({ t: T.RBrace }); i++; continue; }
      if (c === ",") { tokens.push({ t: T.Comma }); i++; continue; }
      if (c === ":") { tokens.push({ t: T.Colon }); i++; continue; }
      if (c === ".") { tokens.push({ t: T.Dot }); i++; continue; }
      if (c === "?") { tokens.push({ t: T.Question }); i++; continue; }
      if (c === "+") { tokens.push({ t: T.Plus }); i++; continue; }
      if (c === "*") { tokens.push({ t: T.Star }); i++; continue; }
      if (c === "%") { tokens.push({ t: T.Percent }); i++; continue; }
      if (c === "=") { if (src[i + 1] === "=") { tokens.push({ t: T.EqEq }); i += 2; } else { tokens.push({ t: T.Equals }); i++; } continue; }
      if (c === "!") { if (src[i + 1] === "=") { tokens.push({ t: T.NotEq }); i += 2; } else { tokens.push({ t: T.Not }); i++; } continue; }
      if (c === ">") { if (src[i + 1] === "=") { tokens.push({ t: T.GreaterEq }); i += 2; } else { tokens.push({ t: T.Greater }); i++; } continue; }
      if (c === "<") { if (src[i + 1] === "=") { tokens.push({ t: T.LessEq }); i += 2; } else { tokens.push({ t: T.Less }); i++; } continue; }
      if (c === "&") { tokens.push({ t: T.And }); i += src[i + 1] === "&" ? 2 : 1; continue; }
      if (c === "|") { tokens.push({ t: T.Or }); i += src[i + 1] === "|" ? 2 : 1; continue; }
      if (c === "#" || (c === "/" && src[i + 1] === "/")) { while (i < n && src[i] !== "\n") i++; continue; }
      if (c === "/") { tokens.push({ t: T.Slash }); i++; continue; }

      if (c === '"') {
        const bodyStart = ++i;
        let bodyEnd = n;
        while (i < n) {
          if (src[i] === "\\") i += 2;
          else if (src[i] === '"') { bodyEnd = i; i++; break; }
          else i++;
        }
        const val = decodeDoubleString(src.slice(bodyStart, Math.min(bodyEnd, n)));
        checkStringLength(val, "parser");
        tokens.push({ t: T.Str, v: val });
        continue;
      }
      if (c === "'") {
        i++;
        let result = "";
        while (i < n) {
          if (src[i] === "\\") {
            i++;
            if (i < n) {
              const esc = src[i++];
              result += esc === "'" ? "'" : esc === "\\" ? "\\" : esc === "n" ? "\n" : esc === "t" ? "\t" : esc;
            }
          } else if (src[i] === "'") { i++; break; }
          else result += src[i++];
        }
        checkStringLength(result, "parser");
        tokens.push({ t: T.Str, v: result });
        continue;
      }
      if (c === "-") {
        const prev = tokens.length > 0 ? tokens[tokens.length - 1] : null;
        const afterValue = prev !== null && (
          prev.t === T.Num || prev.t === T.Str || prev.t === T.Ident || prev.t === T.Type || prev.t === T.RParen ||
          prev.t === T.RBrack || prev.t === T.True || prev.t === T.False || prev.t === T.Null || prev.t === T.StateVar || prev.t === T.BuiltinCall
        );
        if (afterValue || !(i + 1 < n && src[i + 1] >= "0" && src[i + 1] <= "9")) { tokens.push({ t: T.Minus }); i++; continue; }
      }
      if ((c >= "0" && c <= "9") || (c === "-" && i + 1 < n && src[i + 1] >= "0" && src[i + 1] <= "9")) {
        const start = i;
        if (src[i] === "-") i++;
        while (i < n && src[i] >= "0" && src[i] <= "9") i++;
        if (i + 1 < n && src[i] === "." && src[i + 1] >= "0" && src[i + 1] <= "9") { i++; while (i < n && src[i] >= "0" && src[i] <= "9") i++; }
        if (i < n && (src[i] === "e" || src[i] === "E")) {
          i++;
          if (i < n && (src[i] === "+" || src[i] === "-")) i++;
          while (i < n && src[i] >= "0" && src[i] <= "9") i++;
        }
        const rawNum = Number(src.slice(start, i));
        tokens.push({ t: T.Num, v: Number.isNaN(rawNum) || rawNum === 0 ? 0 : rawNum });
        continue;
      }
      if (c === "$" && i + 1 < n && isAlpha(src[i + 1])) {
        const start = i++;
        while (i < n && isWord(src[i])) i++;
        tokens.push({ t: T.StateVar, v: src.slice(start, i), start });
        continue;
      }
      if (isAlpha(c)) {
        const start = i++;
        while (i < n && isWord(src[i])) i++;
        const word = src.slice(start, i);
        if (word === "true") tokens.push({ t: T.True });
        else if (word === "false") tokens.push({ t: T.False });
        else if (word === "null") tokens.push({ t: T.Null });
        else tokens.push({ t: c >= "A" && c <= "Z" ? T.Type : T.Ident, v: word, start });
        continue;
      }
      if (c === "@" && i + 1 < n && isAlpha(src[i + 1])) {
        const start = ++i;
        while (i < n && isWord(src[i])) i++;
        tokens.push({ t: T.BuiltinCall, v: src.slice(start, i) });
        continue;
      }
      i++;
    }
    tokens.push({ t: T.EOF, start: n });
    return tokens;
  }

  /* ---- statements & implicit closing (language.md 1.4, 4) ---- */
  function autoClose(input) {
    const stack = [];
    let inStr = "", esc = false;
    for (let i = 0; i < input.length; i++) {
      const c = input[i];
      if (esc) { esc = false; continue; }
      if (c === "\\" && inStr) { esc = true; continue; }
      if (inStr) { if (c === inStr) inStr = ""; continue; }
      if (c === '"' || c === "'") { inStr = c; continue; }
      if (c === "(" || c === "[" || c === "{") {
        stack.push(c);
        if (stack.length > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Bracket nesting exceeds ${L.maxExpressionDepth} levels.`);
      } else if (c === ")" && stack[stack.length - 1] === "(") stack.pop();
      else if (c === "]" && stack[stack.length - 1] === "[") stack.pop();
      else if (c === "}" && stack[stack.length - 1] === "{") stack.pop();
    }
    const wasIncomplete = inStr !== "" || stack.length > 0;
    if (!wasIncomplete) return { text: input, wasIncomplete: false };
    let out = input;
    if (inStr) { if (esc) out += "\\"; out += inStr; }
    for (let j = stack.length - 1; j >= 0; j--) out += stack[j] === "(" ? ")" : stack[j] === "[" ? "]" : "}";
    return { text: out, wasIncomplete: true };
  }

  function splitStatements(tokens, checkLimit = true) {
    const stmts = [];
    let pos = 0;
    while (pos < tokens.length) {
      while (pos < tokens.length && tokens[pos].t === T.Newline) pos++;
      if (pos >= tokens.length || tokens[pos].t === T.EOF) break;
      const tok = tokens[pos];
      if (tok.t !== T.Ident && tok.t !== T.Type && tok.t !== T.StateVar) {
        while (pos < tokens.length && tokens[pos].t !== T.Newline && tokens[pos].t !== T.EOF) pos++;
        continue;
      }
      const id = tok.v, idTokenType = tok.t;
      pos++;
      if (pos >= tokens.length || tokens[pos].t !== T.Equals) {
        while (pos < tokens.length && tokens[pos].t !== T.Newline && tokens[pos].t !== T.EOF) pos++;
        continue;
      }
      pos++;
      const expr = [];
      let depth = 0, ternaryDepth = 0, branchEmpty = false;
      while (pos < tokens.length && tokens[pos].t !== T.EOF) {
        const tt = tokens[pos].t;
        if (tt === T.Newline && depth <= 0 && ternaryDepth <= 0 && !branchEmpty) {
          let peek = pos + 1;
          while (peek < tokens.length && tokens[peek].t === T.Newline) peek++;
          const nextT = peek < tokens.length ? tokens[peek].t : T.EOF;
          if (nextT === T.Question) { pos++; continue; }
          break;
        }
        if (tt === T.Newline) { pos++; continue; }
        if (tt === T.LParen || tt === T.LBrack || tt === T.LBrace) {
          if (++depth > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Expression nesting exceeds ${L.maxExpressionDepth} levels.`, id);
          branchEmpty = false;
        } else if ((tt === T.RParen || tt === T.RBrack || tt === T.RBrace) && depth > 0) {
          depth--; branchEmpty = false;
        } else if (tt === T.Question && depth === 0) {
          ternaryDepth++; branchEmpty = true;
        } else if (tt === T.Colon && depth === 0 && ternaryDepth > 0) {
          ternaryDepth--; branchEmpty = true;
        } else branchEmpty = false;
        expr.push(tokens[pos++]);
      }
      if (expr.length > 0) {
        stmts.push({ id, idTokenType, tokens: expr, start: tok.start, end: tokens[pos]?.start });
        if (checkLimit && stmts.length > L.maxStatements) failLimit("parser", "size-limit", `Program exceeds the limit of ${L.maxStatements} statements.`);
      }
    }
    return stmts;
  }

  /* ---- ECMA coercions, built-in calls, and AST helpers ---- */
  function toNumber(val) {
    if (typeof val === "number") return Number.isNaN(val) || val === 0 ? 0 : val;
    if (typeof val === "string") { const n = Number(val); return Number.isNaN(n) || n === 0 ? 0 : n; }
    return typeof val === "boolean" ? (val ? 1 : 0) : 0;
  }

  /** Safe string conversion that also handles null-prototype objects without throwing. */
  function asStr(v) {
    if (v === null || v === undefined) return "";
    if (typeof v === "string") return v;
    if (typeof v === "number" || typeof v === "boolean") return String(v);
    if (Array.isArray(v)) return v.map(asStr).join(",");
    return "[object Object]";
  }

  /** ECMA loose equality that handles null-prototype objects without invoking missing ToPrimitive methods. */
  function looseEq(a, b) {
    const ao = a !== null && typeof a === "object", bo = b !== null && typeof b === "object";
    if (ao && !bo) return b === null || b === undefined ? false : asStr(a) == b;
    if (bo && !ao) return a === null || a === undefined ? false : a == asStr(b);
    return a == b;
  }

  function readOwnProp(obj, key) {
    if (obj === null || obj === undefined || isForbiddenKey(key) || isNode(obj)) return null;
    if (Array.isArray(obj)) {
      if (key === "length") return obj.length;
      const idx = Number(key);
      return Number.isInteger(idx) && idx >= 0 && idx < obj.length && String(idx) === key ? (obj[idx] ?? null) : null;
    }
    if (typeof obj === "string") {
      if (key === "length") return obj.length;
      const idx = Number(key);
      return Number.isInteger(idx) && idx >= 0 && idx < obj.length && String(idx) === key ? obj[idx] : null;
    }
    return typeof obj === "object" && hasOwn(obj, key) ? (obj[key] ?? null) : null;
  }

  function resolveDotPath(obj, path) {
    if (!path || obj == null) return undefined;
    if (!path.includes(".")) return readOwnProp(obj, path);
    let cur = obj;
    for (const part of path.split(".")) { if (cur == null) return undefined; cur = readOwnProp(cur, part); }
    return cur;
  }

  function elementwiseNumeric(value, fn, charge, depth = 0) {
    if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Array nesting exceeds ${L.maxExpressionDepth} levels.`);
    if (Array.isArray(value)) {
      charge(value.length + 1);
      return value.map((item) => elementwiseNumeric(item, fn, charge, depth + 1));
    }
    const r = fn(toNumber(value));
    return r === 0 ? 0 : r;
  }

  const ACTION_STEPS = Object.freeze({ Run: "run", ToAssistant: "continue_conversation", OpenUrl: "open_url", Set: "set", Reset: "reset" });

  const BUILTIN_FUNCTIONS = Object.freeze({
    Count: { params: ["array"], fn: ({ array }) => (Array.isArray(array) ? array.length : 0) },
    First: { params: ["array"], fn: ({ array }) => (Array.isArray(array) && array.length > 0 ? (array[0] ?? null) : null) },
    Last: { params: ["array"], fn: ({ array }) => (Array.isArray(array) && array.length > 0 ? (array[array.length - 1] ?? null) : null) },
    Sum: {
      params: ["numbers"],
      fn: ({ numbers }, charge) => {
        if (!Array.isArray(numbers)) return 0;
        charge(numbers.length);
        let sum = 0;
        for (let i = 0; i < numbers.length; i++) sum += toNumber(numbers[i]);
        return sum === 0 ? 0 : sum;
      },
    },
    Avg: {
      params: ["numbers"],
      fn: ({ numbers }, charge) => {
        if (!Array.isArray(numbers) || numbers.length === 0) return 0;
        charge(numbers.length);
        let sum = 0;
        for (let i = 0; i < numbers.length; i++) sum += toNumber(numbers[i]);
        const avg = sum / numbers.length;
        return avg === 0 ? 0 : avg;
      },
    },
    Min: {
      params: ["numbers"],
      fn: ({ numbers }, charge) => {
        if (!Array.isArray(numbers) || numbers.length === 0) return 0;
        charge(numbers.length);
        let m = toNumber(numbers[0]);
        for (let i = 1; i < numbers.length; i++) m = Math.min(m, toNumber(numbers[i]));
        return m === 0 ? 0 : m;
      },
    },
    Max: {
      params: ["numbers"],
      fn: ({ numbers }, charge) => {
        if (!Array.isArray(numbers) || numbers.length === 0) return 0;
        charge(numbers.length);
        let m = toNumber(numbers[0]);
        for (let i = 1; i < numbers.length; i++) m = Math.max(m, toNumber(numbers[i]));
        return m === 0 ? 0 : m;
      },
    },
    Sort: {
      params: ["array", "field", "direction"],
      fn: ({ array, field, direction }, charge) => {
        if (!Array.isArray(array)) return array ?? null;
        charge(array.length * 2);
        const f = asStr(field), desc = (direction == null ? "asc" : asStr(direction)) === "desc";
        return [...array].sort((a, b) => {
          const av = f ? resolveDotPath(a, f) : a, bv = f ? resolveDotPath(b, f) : b;
          const aNum = typeof av === "number" || (typeof av === "string" && av !== "" && !Number.isNaN(Number(av)));
          const bNum = typeof bv === "number" || (typeof bv === "string" && bv !== "" && !Number.isNaN(Number(bv)));
          if (aNum && bNum) { const diff = toNumber(av) - toNumber(bv); return desc ? -diff : diff; }
          const cmp = asStr(av).localeCompare(asStr(bv));
          return desc ? -cmp : cmp;
        });
      },
    },
    Filter: {
      params: ["array", "field", "operator", "value"],
      fn: ({ array, field, operator, value }, charge) => {
        if (!Array.isArray(array)) return [];
        charge(array.length);
        const f = asStr(field), op = operator == null ? "==" : asStr(operator);
        return array.filter((item) => {
          const v = f ? resolveDotPath(item, f) : item;
          switch (op) {
            case "==": return looseEq(v, value);
            case "!=": return !looseEq(v, value);
            case ">": return toNumber(v) > toNumber(value);
            case "<": return toNumber(v) < toNumber(value);
            case ">=": return toNumber(v) >= toNumber(value);
            case "<=": return toNumber(v) <= toNumber(value);
            case "contains": return asStr(v).includes(asStr(value));
            default: return false;
          }
        });
      },
    },
    Round: {
      params: ["number", "decimals"],
      fn: ({ number, decimals }, charge) => {
        const factor = Math.pow(10, decimals != null ? toNumber(decimals) : 0);
        return elementwiseNumeric(number, (n) => Math.round(n * factor) / factor, charge);
      },
    },
    Abs: { params: ["number"], fn: ({ number }, charge) => elementwiseNumeric(number, Math.abs, charge) },
    Floor: { params: ["number"], fn: ({ number }, charge) => elementwiseNumeric(number, Math.floor, charge) },
    Ceil: { params: ["number"], fn: ({ number }, charge) => elementwiseNumeric(number, Math.ceil, charge) },
    Each: { params: ["array", "varName", "template"], lazy: true },
  });

  const BUILTIN_STEP_DEFS = Object.freeze({
    Run: { params: ["ref"], lazy: true },
    ToAssistant: {
      params: ["message", "context"],
      step: ({ message, context }, statementId) => {
        const msg = checkStringLength(asStr(message), "runtime", statementId, "ToAssistant");
        return { type: ACTION_STEPS.ToAssistant, message: msg, context: context == null ? undefined : context };
      },
    },
    OpenUrl: {
      params: ["url"],
      step: ({ url }, statementId) => ({ type: ACTION_STEPS.OpenUrl, url: checkStringLength(asStr(url), "runtime", statementId, "OpenUrl") }),
    },
    Set: { params: ["variable", "value"], lazy: true },
    Reset: { params: ["variable"], lazy: true },
  });

  const BUILTIN_CALLS = new Map();
  for (const [name, b] of Object.entries(BUILTIN_FUNCTIONS)) {
    BUILTIN_CALLS.set(name, { kind: "function", params: b.params.map((p) => ({ name: p, required: false })), builtin: true, lazy: !!b.lazy });
  }
  for (const [name, s] of Object.entries(BUILTIN_STEP_DEFS)) {
    BUILTIN_CALLS.set(name, { kind: "action", params: s.params.map((p) => ({ name: p, required: false })), builtin: true, lazy: !!s.lazy });
  }
  BUILTIN_CALLS.set("Action", { kind: "action", params: [{ name: "steps", required: true }], builtin: true, lazy: true });

  const RESERVED_CALLS = new Set(["Query", "Mutation"]);
  const isBuiltin = (name) => BUILTIN_CALLS.has(name);
  const isReservedCall = (name) => RESERVED_CALLS.has(name);
  const isBuiltinStep = (name) => BUILTIN_CALLS.get(name)?.kind === "action";

  const ast = (k, fields, height = 1) => ({ [SYM_AST]: true, k, h: height, ...fields });

  function isRuntimeExpr(node) {
    if (!isAST(node)) return false;
    switch (node.k) {
      case "StateRef": case "RuntimeRef": case "BinOp": case "UnaryOp": case "Ternary": case "Member": case "Index": case "Assign":
        return true;
      default:
        return false;
    }
  }

  function walkAST(root, visit) {
    if (!isAST(root)) return;
    const seen = new Set();
    function walk(n) {
      if (!isAST(n) || seen.has(n)) return;
      seen.add(n);
      visit(n);
      switch (n.k) {
        case "Comp":
          for (const a of n.args) walk(a);
          if (n.mappedProps) for (const k of Object.keys(n.mappedProps)) walk(n.mappedProps[k]);
          break;
        case "Arr": for (const e of n.els) walk(e); break;
        case "Obj": for (const [, v] of n.entries) walk(v); break;
        case "BinOp": walk(n.left); walk(n.right); break;
        case "UnaryOp": walk(n.operand); break;
        case "Ternary": walk(n.cond); walk(n.then); walk(n.else); break;
        case "Member": walk(n.obj); break;
        case "Index": walk(n.obj); walk(n.index); break;
        case "Assign": walk(n.value); break;
      }
    }
    walk(root);
  }

  function toLiteralAST(value, depth = 0) {
    if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Value nesting exceeds ${L.maxExpressionDepth} levels.`);
    if (value === null || value === undefined) return ast("Null", null);
    if (typeof value === "string") return ast("Str", { v: value });
    if (typeof value === "number") return ast("Num", { v: value });
    if (typeof value === "boolean") return ast("Bool", { v: value });
    if (Array.isArray(value)) {
      const els = value.map((x) => toLiteralAST(x, depth + 1));
      return ast("Arr", { els }, els.reduce((m, e) => Math.max(m, e.h), 0) + 1);
    }
    return typeof value === "object" ? ast("Val", { v: value }) : ast("Null", null);
  }

  function literalValue(node) {
    if (!isAST(node)) return undefined;
    switch (node.k) {
      case "Str": case "Num": case "Bool": case "Val": return { v: node.v };
      case "Null": return { v: null };
      case "Arr": {
        const out = [];
        for (const e of node.els) { const lit = literalValue(e); if (!lit) return undefined; out.push(lit.v); }
        return { v: out };
      }
      case "Obj": {
        const out = dict();
        for (const [k, e] of node.entries) {
          const lit = literalValue(e);
          if (!lit) return undefined;
          if (!isForbiddenKey(k)) out[k] = lit.v;
        }
        return { v: out };
      }
      default: return undefined;
    }
  }

  /* ---- Pratt expression parser (language.md 1.5, 1.6) ---- */
  const PREC_TERNARY = 1, PREC_OR = 2, PREC_AND = 3, PREC_EQ = 4, PREC_CMP = 5, PREC_ADD = 6, PREC_MUL = 7, PREC_UNARY = 8, PREC_MEMBER = 9;

  function parseExpression(tokens, statementId) {
    let pos = 0;
    const cur = () => tokens[pos] ?? { t: T.EOF };
    const adv = () => tokens[pos++] ?? { t: T.EOF };
    const eat = (kind) => { if (cur().t === kind) pos++; };
    const checkDepth = (d) => {
      if (d > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Expression depth exceeds ${L.maxExpressionDepth} levels.`, statementId);
    };

    function infixPrec(tok) {
      switch (tok.t) {
        case T.Question: return PREC_TERNARY;
        case T.Or: return PREC_OR;
        case T.And: return PREC_AND;
        case T.EqEq: case T.NotEq: return PREC_EQ;
        case T.Greater: case T.Less: case T.GreaterEq: case T.LessEq: return PREC_CMP;
        case T.Plus: case T.Minus: return PREC_ADD;
        case T.Star: case T.Slash: case T.Percent: return PREC_MUL;
        case T.Dot: case T.LBrack: return PREC_MEMBER;
        default: return 0;
      }
    }

    function parseExpr(minPrec, depth) {
      checkDepth(depth);
      let left = parsePrefix(depth);
      while (infixPrec(cur()) > minPrec) { left = parseInfix(left, depth); checkDepth(left.h); }
      return left;
    }

    function parsePrefix(depth) {
      const tok = cur();
      if (tok.t === T.Str) { adv(); return ast("Str", { v: tok.v }); }
      if (tok.t === T.Num) { adv(); return ast("Num", { v: tok.v }); }
      if (tok.t === T.True) { adv(); return ast("Bool", { v: true }); }
      if (tok.t === T.False) { adv(); return ast("Bool", { v: false }); }
      if (tok.t === T.Null) { adv(); return ast("Null", null); }
      if (tok.t === T.LBrack) return parseArr(depth + 1);
      if (tok.t === T.LBrace) return parseObj(depth + 1);
      if (tok.t === T.StateVar) {
        const name = tok.v;
        adv();
        if (cur().t === T.Equals) {
          adv();
          const value = parseExpr(0, depth + 1);
          return ast("Assign", { target: name, value }, value.h + 1);
        }
        return ast("StateRef", { n: name });
      }
      if (tok.t === T.Type) {
        const name = tok.v;
        if (tokens[pos + 1]?.t === T.LParen && (!isBuiltin(name) || name === "Action")) return parseComp(depth + 1, false);
        adv();
        return ast("Ref", { n: name });
      }
      if (tok.t === T.BuiltinCall) {
        if (tokens[pos + 1]?.t === T.LParen) return parseComp(depth + 1, true);
        adv();
        return ast("Ref", { n: tok.v });
      }
      if (tok.t === T.Ident) { adv(); return ast("Ref", { n: tok.v }); }
      if (tok.t === T.Not) { adv(); const operand = parseExpr(PREC_UNARY, depth + 1); return ast("UnaryOp", { op: "!", operand }, operand.h + 1); }
      if (tok.t === T.Minus) { adv(); const operand = parseExpr(PREC_UNARY, depth + 1); return ast("UnaryOp", { op: "-", operand }, operand.h + 1); }
      if (tok.t === T.LParen) {
        adv();
        const inner = parseExpr(0, depth + 1);
        eat(T.RParen);
        return ast(inner.k, inner, inner.h + 1);
      }
      adv();
      return ast("Null", null);
    }

    function readKeyToken() {
      const kt = cur();
      if (kt.t === T.Ident || kt.t === T.Str || kt.t === T.Type || kt.t === T.Num) { adv(); return String(kt.v); }
      if (kt.t === T.StateVar) { adv(); return kt.v.slice(1); }
      adv();
      return "?";
    }

    function parseInfix(left, depth) {
      const tok = cur();
      const bin = (op, prec) => { adv(); const right = parseExpr(prec, depth + 1); return ast("BinOp", { op, left, right }, Math.max(left.h, right.h) + 1); };
      switch (tok.t) {
        case T.Plus: return bin("+", PREC_ADD);
        case T.Minus: return bin("-", PREC_ADD);
        case T.Star: return bin("*", PREC_MUL);
        case T.Slash: return bin("/", PREC_MUL);
        case T.Percent: return bin("%", PREC_MUL);
        case T.EqEq: return bin("==", PREC_EQ);
        case T.NotEq: return bin("!=", PREC_EQ);
        case T.Greater: return bin(">", PREC_CMP);
        case T.Less: return bin("<", PREC_CMP);
        case T.GreaterEq: return bin(">=", PREC_CMP);
        case T.LessEq: return bin("<=", PREC_CMP);
        case T.And: return bin("&&", PREC_AND);
        case T.Or: return bin("||", PREC_OR);
        case T.Question: {
          adv();
          const thenBranch = parseExpr(0, depth + 1);
          eat(T.Colon);
          const elseBranch = parseExpr(0, depth + 1);
          return ast("Ternary", { cond: left, then: thenBranch, else: elseBranch }, Math.max(left.h, thenBranch.h, elseBranch.h) + 1);
        }
        case T.Dot: { adv(); return ast("Member", { obj: left, field: readKeyToken() }, left.h + 1); }
        case T.LBrack: { adv(); const index = parseExpr(0, depth + 1); eat(T.RBrack); return ast("Index", { obj: left, index }, Math.max(left.h, index.h) + 1); }
        default: return left;
      }
    }

    function parseComp(depth, atPrefixed) {
      checkDepth(depth);
      const name = cur().v;
      adv(); eat(T.LParen);
      const args = [];
      let maxH = 0;
      while (cur().t !== T.RParen && cur().t !== T.EOF) {
        const a = parseExpr(0, depth);
        if (a.h > maxH) maxH = a.h;
        args.push(a);
        if (cur().t === T.Comma) adv();
      }
      eat(T.RParen);
      const fn = atPrefixed && !isBuiltin(name) ? true : undefined;
      return ast("Comp", fn ? { name, args, fn: true } : { name, args }, maxH + 1);
    }

    function parseArr(depth) {
      checkDepth(depth);
      adv();
      const els = [];
      let maxH = 0;
      while (cur().t !== T.RBrack && cur().t !== T.EOF) {
        const e = parseExpr(0, depth);
        if (e.h > maxH) maxH = e.h;
        els.push(e);
        if (cur().t === T.Comma) adv();
      }
      eat(T.RBrack);
      return ast("Arr", { els }, maxH + 1);
    }

    function parseObj(depth) {
      checkDepth(depth);
      adv();
      const entries = [];
      let maxH = 0;
      while (cur().t !== T.RBrace && cur().t !== T.EOF) {
        const key = readKeyToken();
        eat(T.Colon);
        const val = parseExpr(0, depth);
        if (val.h > maxH) maxH = val.h;
        entries.push([key, val]);
        if (cur().t === T.Comma) adv();
      }
      eat(T.RBrace);
      return ast("Obj", { entries }, maxH + 1);
    }

    return parseExpr(0, 1);
  }

  /* ---- LibrarySpec loading & library validation (prompt.md 2, 3) ---- */
  const BUILTIN_ACTION_DEFS = new Set(["ActionExpression", "OpenUrl", "ToAssistant"]);
  const RX_REF = /^#\/\$defs\/(.+)$/;
  const RX_BINDING_PROP = /(\w+)\??\s*:\s*\$binding</g;

  const schemaDefaultValue = (prop) => (prop && typeof prop === "object" && !Array.isArray(prop) && hasOwn(prop, "default") ? prop.default : undefined);

  function inlineDataRefs(node, defs, inlining = new Set()) {
    if (!node || typeof node !== "object") return node;
    if (Array.isArray(node)) {
      let changed = false;
      const out = node.map((item) => { const next = inlineDataRefs(item, defs, inlining); if (next !== item) changed = true; return next; });
      return changed ? out : node;
    }
    if (typeof node.$ref === "string" && defs.has(node.$ref) && !inlining.has(node.$ref)) {
      const nextSet = new Set(inlining); nextSet.add(node.$ref);
      const body = inlineDataRefs(defs.get(node.$ref), defs, nextSet);
      const merged = { ...(body && typeof body === "object" ? body : {}), ...node };
      delete merged.$ref;
      return merged;
    }
    let changed = false;
    const copy = {};
    for (const [k, v] of Object.entries(node)) {
      if (isForbiddenKey(k)) continue;
      copy[k] = inlineDataRefs(v, defs, inlining);
      if (copy[k] !== v) changed = true;
    }
    return changed ? copy : node;
  }

  function compileParams(def, defs) {
    if (!def || typeof def !== "object") return [];
    const properties = def.properties && typeof def.properties === "object" ? def.properties : {};
    const required = Array.isArray(def.required) ? def.required : [];
    return Object.keys(properties).filter((k) => !isForbiddenKey(k)).map((key) => {
      const schema = defs.size > 0 ? inlineDataRefs(properties[key], defs) : properties[key];
      return { name: key, required: required.includes(key), defaultValue: schemaDefaultValue(schema), schema };
    });
  }

  function parseBindableProps(signature) {
    const set = new Set();
    if (typeof signature === "string") for (const m of signature.matchAll(RX_BINDING_PROP)) set.add(m[1]);
    return set;
  }

  function validateLibrary(spec) {
    const issues = [];
    if (!spec || typeof spec !== "object" || Array.isArray(spec)) return [{ code: "invalid-shape", message: "LibrarySpec must be an object." }];
    const { root, schema, componentGroups } = spec;
    if (root !== undefined && (typeof root !== "string" || root.length === 0)) {
      issues.push({ code: "invalid-shape", message: "LibrarySpec.root must be a non-empty string.", path: "root" });
    }
    if (!schema || typeof schema !== "object" || Array.isArray(schema)) {
      issues.push({ code: "invalid-shape", message: "LibrarySpec.schema must be an object.", path: "schema" });
      return issues;
    }
    const defs = schema.$defs;
    if (!defs || typeof defs !== "object" || Array.isArray(defs) || Object.keys(defs).length === 0) {
      issues.push({ code: "invalid-shape", message: "LibrarySpec.schema.$defs must be a non-empty object.", path: "schema/$defs" });
      return issues;
    }
    const defNames = new Set(Object.keys(defs));
    const compNames = schema.properties && typeof schema.properties === "object" ? new Set(Object.keys(schema.properties)) : defNames;
    if (typeof root === "string" && root.length > 0 && !compNames.has(root)) {
      issues.push({ code: "root-not-found", message: `Root component "${root}" was not found in components.`, path: "root" });
    }

    const checkRefs = (node, path) => {
      if (Array.isArray(node)) { node.forEach((item, idx) => checkRefs(item, `${path}/${idx}`)); return; }
      if (!node || typeof node !== "object") return;
      if (typeof node.$ref === "string") {
        const m = RX_REF.exec(node.$ref);
        if (!m || !defNames.has(m[1])) issues.push({ code: "unresolved-ref", message: `Unresolvable $ref "${node.$ref}" at ${path}.`, path });
      }
      for (const [k, v] of Object.entries(node)) if (k !== "$ref") checkRefs(v, `${path}/${k}`);
    };

    for (const [name, def] of Object.entries(defs)) {
      const defPath = `$defs/${name}`;
      if (compNames.has(name) && (isBuiltin(name) || isReservedCall(name))) {
        issues.push({ code: "reserved-name", message: `Component "${name}" uses a reserved name.`, path: defPath });
      }
      if (!def || typeof def !== "object" || Array.isArray(def)) {
        issues.push({ code: "invalid-shape", message: `${defPath} must be an object.`, path: defPath });
        continue;
      }
      const props = def.properties;
      if (props !== undefined && (!props || typeof props !== "object" || Array.isArray(props))) {
        issues.push({ code: "invalid-shape", message: `${defPath}/properties must be an object.`, path: `${defPath}/properties` });
      }
      if (def.required !== undefined) {
        if (!Array.isArray(def.required) || def.required.some((r) => typeof r !== "string")) {
          issues.push({ code: "invalid-required", message: `${defPath}/required must be string[].`, path: `${defPath}/required` });
        } else {
          const propKeys = new Set(props && typeof props === "object" ? Object.keys(props) : []);
          for (const r of def.required) {
            if (!propKeys.has(r)) issues.push({ code: "invalid-required", message: `${defPath} requires missing property "${r}".`, path: `${defPath}/required` });
          }
        }
      }
      checkRefs(props, `${defPath}/properties`);
    }

    for (const group of componentGroups ?? []) {
      if (!group || typeof group !== "object" || typeof group.name !== "string" || !Array.isArray(group.components)) {
        issues.push({ code: "invalid-shape", message: "Invalid componentGroups entry.", path: "componentGroups" });
        continue;
      }
      for (const comp of group.components) {
        if (typeof comp !== "string" || !compNames.has(comp)) {
          issues.push({ code: "unknown-group-component", message: `Unknown component "${String(comp)}" in group "${group.name}".`, path: "componentGroups" });
        }
      }
    }
    return issues;
  }

  function loadLibrary(specOrLib, hostFunctions) {
    if (isLibrary(specOrLib)) return hostFunctions ? specOrLib.withFunctions(hostFunctions) : specOrLib;
    if (!specOrLib || typeof specOrLib !== "object") throw new Error("OpenUi.loadLibrary requires a LibrarySpec object.");
    const schema = specOrLib.schema && typeof specOrLib.schema === "object" ? specOrLib.schema : specOrLib;
    const rawDefs = schema.$defs && typeof schema.$defs === "object" ? schema.$defs : {};
    const declaredComponents = schema.properties && typeof schema.properties === "object"
      ? new Set(Object.keys(schema.properties).filter((k) => !isForbiddenKey(k)))
      : specOrLib.components && typeof specOrLib.components === "object"
        ? new Set(Object.keys(specOrLib.components).filter((k) => !isForbiddenKey(k)))
        : null;
    const actionNames = new Set([...BUILTIN_ACTION_DEFS, ...Object.keys(schema.actions && typeof schema.actions === "object" ? schema.actions : {})]);

    const dataDefs = new Map();
    for (const [name, body] of Object.entries(rawDefs)) {
      if (/^__schema\d+$/.test(name) || isForbiddenKey(name)) continue;
      const isData = declaredComponents ? !declaredComponents.has(name) : actionNames.has(name);
      if (isData) dataDefs.set(`#/$defs/${name}`, body);
    }

    const components = new Map(), componentNames = [];
    const compOrder = declaredComponents ? [...declaredComponents] : Object.keys(rawDefs);
    for (const name of compOrder) {
      if (isForbiddenKey(name) || /^__schema\d+$/.test(name)) continue;
      if (!declaredComponents && dataDefs.has(`#/$defs/${name}`)) continue;
      const def = rawDefs[name];
      if (!def || typeof def !== "object") continue;
      const meta = specOrLib.components?.[name];
      const signature = typeof meta?.signature === "string" ? meta.signature : "";
      components.set(name, {
        name,
        params: compileParams(def, dataDefs),
        bindable: parseBindableProps(signature),
        signature,
        description: typeof meta?.description === "string" ? meta.description : (def.description ?? ""),
        rawDef: def,
      });
      componentNames.push(name);
    }

    const callDefs = new Map(BUILTIN_CALLS), functionSchemas = new Map();
    for (const [name, fnSpec] of Object.entries(schema.functions ?? {})) {
      if (isForbiddenKey(name) || isBuiltin(name) || isReservedCall(name) || components.has(name)) continue;
      const paramsSchema = fnSpec.params ? inlineDataRefs(fnSpec.params, dataDefs) : { type: "object", properties: {} };
      const returnsSchema = fnSpec.returns ? inlineDataRefs(fnSpec.returns, dataDefs) : undefined;
      const params = compileParams(paramsSchema, dataDefs);
      callDefs.set(name, { kind: "function", params });
      functionSchemas.set(name, { name, params, paramsSchema, returnsSchema });
    }

    const actionSchemas = new Map();
    for (const [name, actSpec] of Object.entries(schema.actions ?? {})) {
      if (isForbiddenKey(name) || isBuiltin(name) || isReservedCall(name) || components.has(name) || functionSchemas.has(name)) continue;
      const paramsSchema = actSpec.params ? inlineDataRefs(actSpec.params, dataDefs) : { type: "object", properties: {} };
      const params = compileParams(paramsSchema, dataDefs);
      callDefs.set(name, { kind: "action", params });
      actionSchemas.set(name, { name, params, paramKeys: params.map((p) => p.name), paramsSchema });
    }

    const formsTrait = dict();
    formsTrait.Form = "name";
    if (specOrLib.traits?.forms && typeof specOrLib.traits.forms === "object") {
      for (const [k, v] of Object.entries(specOrLib.traits.forms)) if (!isForbiddenKey(k) && typeof v === "string") formsTrait[k] = v;
    }

    const fieldsTrait = dict();
    for (const cName of ["Input", "Select", "TextArea", "CheckBoxGroup", "RadioGroup", "Slider", "DatePicker"]) {
      if (components.has(cName)) fieldsTrait[cName] = { name: "name", value: "value", rules: "rules", default: "defaultValue" };
    }
    for (const [cName, comp] of components) {
      if (!fieldsTrait[cName] && comp.bindable.size > 0 && comp.params.some((p) => p.name === "name")) {
        fieldsTrait[cName] = { name: "name", value: [...comp.bindable][0], rules: "rules", default: "defaultValue" };
      }
    }
    if (specOrLib.traits?.fields && typeof specOrLib.traits.fields === "object") {
      for (const [k, v] of Object.entries(specOrLib.traits.fields)) {
        if (!isForbiddenKey(k) && v && typeof v === "object") fieldsTrait[k] = { name: "name", value: "value", rules: "rules", default: "defaultValue", ...v };
      }
    }

    const actionsTrait = dict();
    if (components.has("Button")) actionsTrait.Button = { action: "action", label: "label", defaultToAssistant: true };
    if (specOrLib.traits?.actions && typeof specOrLib.traits.actions === "object") {
      for (const [k, v] of Object.entries(specOrLib.traits.actions)) if (!isForbiddenKey(k) && v && typeof v === "object") actionsTrait[k] = { ...v };
    }

    function makeLib(fnImpls) {
      const implMap = new Map(fnImpls);
      return Object.freeze({
        [SYM_LIB]: true,
        id: typeof specOrLib.id === "string" ? specOrLib.id : null,
        version: typeof specOrLib.version === "string" ? specOrLib.version : null,
        root: typeof specOrLib.root === "string" ? specOrLib.root : undefined,
        components,
        componentNames: Object.freeze([...componentNames]),
        callDefs,
        functionSchemas,
        actionSchemas,
        implementations: implMap,
        traits: Object.freeze({ forms: formsTrait, fields: fieldsTrait, actions: actionsTrait }),
        isBindable: (compName, propName) => components.get(compName)?.bindable.has(propName) ?? false,
        withFunctions(extra) {
          const next = new Map(implMap);
          if (extra && typeof extra === "object") {
            for (const [k, fn] of Object.entries(extra)) if (!isForbiddenKey(k) && typeof fn === "function") next.set(k, fn);
          }
          return makeLib(next);
        },
      });
    }

    const initialImpls = new Map();
    if (hostFunctions && typeof hostFunctions === "object") {
      for (const [k, fn] of Object.entries(hostFunctions)) if (!isForbiddenKey(k) && typeof fn === "function") initialImpls.set(k, fn);
    }
    return makeLib(initialImpls);
  }

  /* ---- schema validation & error hints (language.md 8.2, 8.3, 8.4) ---- */
  const SCALAR_TYPES = new Set(["string", "number", "boolean"]);
  const jsTypeOf = (v) => (Array.isArray(v) ? "array" : typeof v);
  const refTargetName = (s) => (typeof s.$ref === "string" ? s.$ref.split("/").pop() : undefined);
  const isCompositeSchema = (s) => "$ref" in s || "anyOf" in s || "oneOf" in s || "allOf" in s;

  function getScalarTypeInfo(s) {
    if (Array.isArray(s.enum)) return { enumValues: s.enum };
    if (hasOwn(s, "const")) return { enumValues: [s.const] };
    switch (s.type) {
      case "string": return { expectedType: "string" };
      case "number": case "integer": return { expectedType: "number" };
      case "boolean": return { expectedType: "boolean" };
      default: return {};
    }
  }

  function typeLabelFromSchema(prop) {
    if (!prop || typeof prop !== "object" || Array.isArray(prop)) return undefined;
    const r = refTargetName(prop);
    if (r) return r;
    const leaf = getScalarTypeInfo(prop);
    if (leaf.enumValues) return leaf.enumValues.map((v) => JSON.stringify(v)).join("|");
    return leaf.expectedType ?? (typeof prop.type === "string" ? prop.type : undefined);
  }

  function buildParamsSignature(name, params) {
    const inner = params.map((p) => {
      const t = typeLabelFromSchema(p.schema), marked = p.required ? `${p.name}*` : p.name;
      return t ? `${marked}: ${t}` : marked;
    }).join(", ");
    return `${name}(${inner})`;
  }

  function buildShortSignatureHint(name, params) {
    if (!params || params.length === 0) return undefined;
    return `Signature: ${name}(${params.map((p) => (p.required ? `${p.name}*` : p.name)).join(", ")}). * marks required`;
  }

  function checkLeafMismatch(value, info) {
    const actual = typeof value;
    if (info.enumValues) {
      if (!SCALAR_TYPES.has(actual) || info.enumValues.includes(value)) return null;
      return { expected: `one of [${info.enumValues.map((v) => JSON.stringify(v)).join(", ")}]`, actual: JSON.stringify(value) };
    }
    return info.expectedType && info.expectedType !== actual ? { expected: info.expectedType, actual: jsTypeOf(value) } : null;
  }

  function formatValidationMessage(component, path, issue) {
    switch (issue.code) {
      case "type-mismatch": return `field "${path}" expects ${issue.expected} but got ${issue.actual}`;
      case "missing-required": return `missing required field "${path}"${issue.signature ? ` - signature: ${issue.signature}` : ""}`;
      case "null-required": return `required field "${path}" cannot be null${issue.signature ? ` - signature: ${issue.signature}` : ""}`;
      case "unknown-component": return `Unknown component "${component}"${issue.available?.length ? `. Available components: ${issue.available.join(", ")}` : ""}`;
      case "inline-reserved": return `${component}() must be declared as a top-level statement, not used inline as a value`;
      case "excess-args": return `${component} takes ${issue.declared} arg(s), got ${issue.got} (${issue.got - issue.declared} excess dropped)`;
      case "unknown-function": return `Unknown function "@${component}": not a built-in, action, or library function`;
      case "query-cycle": return `Queries ${issue.cycle.join(", ")} read each other's results and cannot run`;
      case "no-root":
        if (issue.reason === "not-component") return "root does not evaluate to a component";
        if (issue.reason === "fallback") return `No root statement. Rendering the first statement calling ${component}`;
        return component ? `No root statement, and no statement calls the root component ${component}` : "No root statement";
      default: return issue.code;
    }
  }

  function pushParserIssue(ctx, component, path, issue) {
    let hint;
    if (issue.code === "unknown-component" && ctx.lib.componentNames.length > 0) hint = `Available components: ${ctx.lib.componentNames.join(", ")}`;
    else if (issue.code === "missing-required" || issue.code === "null-required") {
      const compDef = ctx.lib.components.get(component) ?? ctx.lib.callDefs.get(component);
      hint = buildShortSignatureHint(component, compDef?.params);
    } else if (issue.code === "inline-reserved") hint = `Declare as a top-level statement: myVar = ${component}(...)`;
    else if (issue.code === "unknown-function") hint = `Available functions and actions: ${[...ctx.lib.callDefs.keys()].map((n) => "@" + n).join(", ")}`;
    ctx.errors.push(makeError("parser", issue.code, formatValidationMessage(component, path, issue), {
      statementId: ctx.currentStatementId,
      component,
      path: path || undefined,
      hint,
      severity: issue.code === "no-root" && issue.reason === "fallback" ? "warning" : undefined,
    }));
  }

  const resolveInvalidValue = (required, defaultValue) => (defaultValue !== undefined ? cloneSafe(defaultValue) : required ? INVALID : undefined);
  const slotRefNames = (s) => (Array.isArray(s.anyOf) ? s.anyOf : Array.isArray(s.oneOf) ? s.oneOf : [s]).map((b) => (b && typeof b === "object" ? refTargetName(b) : undefined));
  const isOnlyComponentSlot = (s, lib) => { const names = slotRefNames(s); return names.length > 0 && names.every((n) => n !== undefined && lib.components.has(n)); };

  function chargeMaterialize(ctx) {
    if (typeof ctx.steps === "number" && ++ctx.steps > L.maxEvaluationSteps) {
      failLimit("parser", "size-limit", `Program materialization exceeds ${L.maxEvaluationSteps} steps.`, ctx.currentStatementId);
    }
  }

  function validateSchemaValue(value, schema, component, path, ctx, depth = 0) {
    chargeMaterialize(ctx);
    if (depth > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Validation nesting exceeds ${L.maxExpressionDepth} levels.`, ctx.currentStatementId, component);
    if (!schema || typeof schema !== "object" || Array.isArray(schema) || value === null || value === undefined || isAST(value)) return value;

    if (isNode(value)) {
      if (!isCompositeSchema(schema) && (typeof schema.type === "string" || Array.isArray(schema.enum) || hasOwn(schema, "const"))) {
        pushParserIssue(ctx, component, path, { code: "type-mismatch", expected: typeof schema.type === "string" ? schema.type : "a literal value", actual: `component "${value.type}"` });
        return INVALID;
      }
      return value;
    }

    if (isCompositeSchema(schema)) {
      if (!isOnlyComponentSlot(schema, ctx.lib)) return value;
      pushParserIssue(ctx, component, path, {
        code: "type-mismatch",
        expected: slotRefNames(schema).join(" | "),
        actual: Array.isArray(value) ? "array" : typeof value === "object" ? "plain object" : typeof value,
      });
      return INVALID;
    }

    if (schema.type === "object") {
      if (typeof value !== "object" || Array.isArray(value) || isActionPlan(value) || isBinding(value)) {
        pushParserIssue(ctx, component, path, { code: "type-mismatch", expected: "object", actual: jsTypeOf(value) });
        return INVALID;
      }
      const props = schema.properties && typeof schema.properties === "object" ? schema.properties : {};
      const required = Array.isArray(schema.required) ? schema.required : [];
      let out, invalid = false;
      const copyObj = () => {
        if (!out) { out = dict(); for (const k of Object.keys(value)) if (!isForbiddenKey(k)) out[k] = value[k]; }
        return out;
      };
      if (!ctx.partial) {
        for (const key of required) {
          const present = hasOwn(value, key);
          if (!present || value[key] == null) {
            const fallback = schemaDefaultValue(props[key]);
            if (fallback !== undefined) { copyObj()[key] = cloneSafe(fallback); continue; }
            pushParserIssue(ctx, component, `${path}/${key}`, { code: present ? "null-required" : "missing-required" });
            invalid = true;
          }
        }
      }
      for (const key of Object.keys(props)) {
        if (isForbiddenKey(key)) continue;
        if (!hasOwn(value, key)) {
          const fallback = schemaDefaultValue(props[key]);
          if (fallback !== undefined && !required.includes(key)) copyObj()[key] = cloneSafe(fallback);
          continue;
        }
        const sub = props[key];
        let next = validateSchemaValue(value[key], sub, component, `${path}/${key}`, ctx, depth + 1);
        if (next === INVALID) {
          next = resolveInvalidValue(required.includes(key), schemaDefaultValue(sub));
          if (next === INVALID) { invalid = true; continue; }
        }
        if (next === value[key]) continue;
        const target = copyObj();
        if (next === undefined) delete target[key]; else target[key] = next;
      }
      return invalid ? INVALID : (out ?? value);
    }

    if (schema.type === "array") {
      if (!Array.isArray(value)) {
        pushParserIssue(ctx, component, path, { code: "type-mismatch", expected: "array", actual: jsTypeOf(value) });
        return INVALID;
      }
      const items = schema.items;
      if (!items || typeof items !== "object" || Array.isArray(items)) return value;
      let out;
      for (let i = 0; i < value.length; i++) {
        const next = validateSchemaValue(value[i], items, component, `${path}/${i}`, ctx, depth + 1);
        if (next !== value[i] && !out) out = value.slice(0, i);
        if (out && next !== INVALID) out.push(next);
      }
      return out ?? value;
    }

    const leaf = getScalarTypeInfo(schema);
    if (leaf.expectedType == null && leaf.enumValues == null) return value;
    if (leaf.enumValues && ctx.partial) return value;
    const mismatch = checkLeafMismatch(value, leaf);
    if (mismatch) { pushParserIssue(ctx, component, path, { code: "type-mismatch", ...mismatch }); return INVALID; }
    return value;
  }

  /* ---- materialization (lowering AST against LibrarySpec) ---- */
  const createElement = (typeName, props, partial, hasDynamicProps, componentId, statementId) => ({
    [SYM_NODE]: true, type: typeName, props, partial, hasDynamicProps,
    componentId: componentId ?? null, statementId: statementId ?? undefined, formName: null,
  });

  function withStatementId(el, id) {
    if (el.statementId === undefined || el.statementId === id) { el.statementId = id; return el; }
    return { ...el, statementId: id };
  }

  function containsDynamicValue(root) {
    const seen = new Set();
    function check(v) {
      if (v === null || v === undefined || typeof v !== "object") return false;
      if (isAST(v) || isActionPlan(v) || isBinding(v)) return true;
      if (seen.has(v)) return false;
      seen.add(v);
      if (isNode(v)) return v.hasDynamicProps;
      if (Array.isArray(v)) return v.some(check);
      for (const k of Object.keys(v)) if (check(v[k])) return true;
      return false;
    }
    return check(root);
  }

  function withStatement(ctx, id, fn) {
    const prev = ctx.currentStatementId;
    ctx.currentStatementId = id;
    try { return fn(); } finally { ctx.currentStatementId = prev; }
  }

  function nameArgs(args, params) {
    const named = dict();
    for (let i = 0; i < params.length && i < args.length; i++) named[params[i].name] = args[i];
    return named;
  }

  function mapCallArgs(name, args, def, ctx, depth) {
    const { params } = def;
    if (args.length > params.length) pushParserIssue(ctx, name, "", { code: "excess-args", declared: params.length, got: args.length });
    const mapped = nameArgs(args, params);
    let invalid = false;
    const errorsBefore = ctx.errors.length;
    for (const p of params) {
      const arg = mapped[p.name];
      const lit = arg ? literalValue(arg) : { v: undefined };
      if (!lit) continue;
      if (lit.v == null) {
        if (!p.required || p.defaultValue !== undefined) continue;
        pushParserIssue(ctx, name, `/${p.name}`, { code: arg ? "null-required" : "missing-required", signature: buildParamsSignature(name, params) });
        invalid = true;
        continue;
      }
      let next = validateSchemaValue(lit.v, p.schema, name, `/${p.name}`, ctx, depth + 1);
      if (next === INVALID) next = resolveInvalidValue(p.required, p.defaultValue);
      if (next === INVALID) invalid = true;
      else if (next === undefined) delete mapped[p.name];
      else if (next !== lit.v) mapped[p.name] = toLiteralAST(next, depth + 1);
    }
    // An action step with an invalid literal parameter becomes a no-op rather than running with a substituted default.
    if (def.kind === "action" && ctx.errors.length > errorsBefore) invalid = true;
    return invalid ? null : mapped;
  }

  const isRuntimeCall = (name, lib) => lib.callDefs.has(name) || isReservedCall(name);

  function resolveRef(name, ctx, mode, depth) {
    if (ctx.visited.size >= L.maxExpressionDepth || depth > L.maxExpressionDepth) {
      failLimit("parser", "depth-limit", `Reference chain exceeds ${L.maxExpressionDepth} levels.`, ctx.currentStatementId);
    }
    if (ctx.visited.has(name) || !ctx.syms.has(name)) {
      if (!ctx.unresSet.has(name)) { ctx.unresSet.add(name); ctx.unres.push(name); }
      ctx.unresHits++;
      return mode === "expr" ? ast("Ph", { n: name }) : null;
    }
    const target = ctx.syms.get(name);
    ctx.unreached?.delete(name);
    if (target.k === "Comp" && isReservedCall(target.name)) {
      return ast("RuntimeRef", { n: name, refType: target.name === "Mutation" ? "mutation" : "query" });
    }
    const key = `${mode}:${name}`;
    if (ctx.memo.has(key)) return ctx.memo.get(key);
    const nextDepth = target.k === "Ref" ? depth + 1 : depth;
    ctx.visited.add(name);
    try {
      return withStatement(ctx, name, () => {
        const hitsBefore = ctx.unresHits;
        let value = mode === "value" ? materializeValue(target, ctx, nextDepth) : materializeExprInternal(target, ctx, new Set(), nextDepth);
        if (mode === "value" && isNode(value)) value = withStatementId(value, name);
        else if (mode === "expr" && isAST(value) && value.k === "Comp" && !isRuntimeCall(value.name, ctx.lib)) {
          value = value.statementId ? value : { ...value, statementId: name };
        }
        if (ctx.unresHits === hitsBefore) ctx.memo.set(key, value);
        return value;
      });
    } finally {
      ctx.visited.delete(name);
    }
  }

  function materializeLazyBuiltin(node, ctx, scopedRefs, depth) {
    const def = ctx.lib.callDefs.get(node.name);
    if (def?.kind !== "function" || !def.lazy || node.args.length < 3) return null;
    const varArg = node.args[1];
    const varName = varArg.k === "Ref" ? varArg.n : varArg.k === "Str" ? varArg.v : null;
    if (!varName) return null;
    const nextScoped = new Set(scopedRefs); nextScoped.add(varName);
    const args = node.args.map((a, idx) => (idx === 1 ? a : materializeExprInternal(a, ctx, nextScoped, depth + 1)));
    return ast("Comp", { ...node, args }, node.h);
  }

  function materializeCall(node, ctx, depth, matArg) {
    const args = node.args.map(matArg);
    const def = ctx.lib.callDefs.get(node.name);
    if (!def || def.lazy) return ast("Comp", { ...node, args }, node.h);
    const mappedProps = def.builtin ? nameArgs(args, def.params) : mapCallArgs(node.name, args, def, ctx, depth);
    // writtenIn: the statement the call is written in, which a runtime error from its arguments names.
    if (mappedProps) return ast("Comp", { ...node, args, mappedProps, writtenIn: ctx.currentStatementId }, node.h);
    return def.kind === "action" ? ast("Comp", { name: "Action", args: [ast("Arr", { els: [] })] }) : ast("Null", null);
  }

  function materializeExprInternal(node, ctx, scopedRefs, depth) {
    chargeMaterialize(ctx);
    if (depth > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Expression nesting exceeds ${L.maxExpressionDepth} levels.`, ctx.currentStatementId);
    switch (node.k) {
      case "Ref": return scopedRefs.has(node.n) ? node : resolveRef(node.n, ctx, "expr", depth);
      case "Ph": return node;
      case "Comp": {
        if (node.fn && !isRuntimeCall(node.name, ctx.lib)) { pushParserIssue(ctx, node.name, "", { code: "unknown-function" }); return ast("Null", null); }
        const lazy = materializeLazyBuiltin(node, ctx, scopedRefs, depth);
        if (lazy) return lazy;
        if (isRuntimeCall(node.name, ctx.lib)) return materializeCall(node, ctx, depth, (a) => materializeExprInternal(a, ctx, scopedRefs, depth + 1));
        const recursedArgs = node.args.map((a) => materializeExprInternal(a, ctx, scopedRefs, depth + 1));
        const def = ctx.lib.components.get(node.name);
        if (def) return ast("Comp", { ...node, args: recursedArgs, mappedProps: nameArgs(recursedArgs, def.params) }, node.h);
        pushParserIssue(ctx, node.name, "", { code: "unknown-component", available: ctx.lib.componentNames });
        return ast("Comp", { ...node, args: recursedArgs, unknownComp: true }, node.h);
      }
      case "Arr": {
        const els = [];
        for (const e of node.els) {
          const m = materializeExprInternal(e, ctx, scopedRefs, depth + 1);
          if (m.k === "Ph" || (m.k === "Comp" && m.unknownComp)) continue;
          els.push(m);
        }
        return ast("Arr", { els }, node.h);
      }
      case "Obj": return ast("Obj", { entries: node.entries.map(([k, v]) => [k, materializeExprInternal(v, ctx, scopedRefs, depth + 1)]) }, node.h);
      case "BinOp": return ast("BinOp", { op: node.op, left: materializeExprInternal(node.left, ctx, scopedRefs, depth + 1), right: materializeExprInternal(node.right, ctx, scopedRefs, depth + 1) }, node.h);
      case "UnaryOp": return ast("UnaryOp", { op: node.op, operand: materializeExprInternal(node.operand, ctx, scopedRefs, depth + 1) }, node.h);
      case "Ternary": return ast("Ternary", {
        cond: materializeExprInternal(node.cond, ctx, scopedRefs, depth + 1),
        then: materializeExprInternal(node.then, ctx, scopedRefs, depth + 1),
        else: materializeExprInternal(node.else, ctx, scopedRefs, depth + 1),
      }, node.h);
      case "Member": return ast("Member", { obj: materializeExprInternal(node.obj, ctx, scopedRefs, depth + 1), field: node.field }, node.h);
      case "Index": return ast("Index", { obj: materializeExprInternal(node.obj, ctx, scopedRefs, depth + 1), index: materializeExprInternal(node.index, ctx, scopedRefs, depth + 1) }, node.h);
      case "Assign": return ast("Assign", { target: node.target, value: materializeExprInternal(node.value, ctx, scopedRefs, depth + 1) }, node.h);
      default: return node;
    }
  }

  function materializeValue(node, ctx, depth = 0) {
    chargeMaterialize(ctx);
    if (depth > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Tree nesting exceeds ${L.maxExpressionDepth} levels.`, ctx.currentStatementId);
    switch (node.k) {
      case "Ref": return resolveRef(node.n, ctx, "value", depth);
      case "Str": case "Num": case "Bool": case "Val": return node.v;
      case "Null": case "Ph": return null;
      case "Arr": {
        const items = [];
        for (const e of node.els) {
          if (e.k === "Ph") continue;
          const v = materializeValue(e, ctx, e.k === "Comp" || e.k === "Ref" ? depth : depth + 1);
          if (v === null && (e.k === "Comp" || e.k === "Ref")) continue;
          items.push(v);
        }
        return items;
      }
      case "Obj": {
        const out = dict();
        for (const [k, v] of node.entries) {
          const mv = materializeValue(v, ctx, depth + 1);
          if (!isForbiddenKey(k)) out[k] = mv;
        }
        return out;
      }
      case "Comp": {
        const { name, args } = node;
        if (node.fn && !isRuntimeCall(name, ctx.lib)) { pushParserIssue(ctx, name, "", { code: "unknown-function" }); return null; }
        if (isReservedCall(name)) { pushParserIssue(ctx, name, "", { code: "inline-reserved" }); return null; }
        if (isRuntimeCall(name, ctx.lib)) {
          return materializeLazyBuiltin(node, ctx, new Set(), depth) ?? materializeCall(node, ctx, depth, (a) => materializeExprInternal(a, ctx, new Set(), depth + 1));
        }
        const def = ctx.lib.components.get(name);
        if (!def) { pushParserIssue(ctx, name, "", { code: "unknown-component", available: ctx.lib.componentNames }); return null; }

        const props = dict();
        let dropComponent = false;
        for (let i = 0; i < def.params.length && i < args.length; i++) {
          const param = def.params[i];
          const val = materializeValue(args[i], ctx, depth + 1);
          props[param.name] = val;
          if (param.schema === undefined) continue;
          let next = validateSchemaValue(val, param.schema, name, `/${param.name}`, ctx, depth + 1);
          if (next === INVALID) {
            next = resolveInvalidValue(param.required, param.defaultValue);
            if (next === INVALID) dropComponent = true;
            else if (next === undefined) delete props[param.name];
          }
          if (next !== INVALID && next !== undefined) props[param.name] = next;
        }
        if (args.length > def.params.length) pushParserIssue(ctx, name, "", { code: "excess-args", declared: def.params.length, got: args.length });

        const missingReq = def.params.filter((p) => p.required && (!hasOwn(props, p.name) || props[p.name] === null));
        if (missingReq.length > 0) {
          const stillMissing = missingReq.filter((p) => {
            if (p.defaultValue !== undefined) { props[p.name] = cloneSafe(p.defaultValue); return false; }
            return true;
          });
          if (stillMissing.length > 0) {
            const sig = buildParamsSignature(name, def.params);
            for (const p of stillMissing) pushParserIssue(ctx, name, `/${p.name}`, { code: hasOwn(props, p.name) ? "null-required" : "missing-required", signature: sig });
            return null;
          }
        }
        if (dropComponent) return null;
        if (++ctx.nodes > L.maxNodes) failLimit("parser", "size-limit", `Program exceeds the limit of ${L.maxNodes} component nodes.`, ctx.currentStatementId, name);
        return createElement(name, props, ctx.partial, containsDynamicValue(props), node.componentId);
      }
      default:
        return isRuntimeExpr(node) ? materializeExprInternal(node, ctx, new Set(), depth + 1) : node;
    }
  }

  /* ---- batch and streaming parsers (language.md 2, 4) ---- */
  function classifyStatement(raw, expr) {
    if (expr.k === "Comp" && expr.name === "Query") return { kind: "query", id: raw.id, call: { callee: "Query", args: expr.args }, expr };
    if (expr.k === "Comp" && expr.name === "Mutation") return { kind: "mutation", id: raw.id, call: { callee: "Mutation", args: expr.args }, expr };
    if (raw.idTokenType === T.StateVar) return { kind: "state", id: raw.id, init: expr };
    return { kind: "value", id: raw.id, expr };
  }

  const isComponentCall = (node) => isAST(node) && node.k === "Comp" && !node.fn && !isBuiltin(node.name) && !isReservedCall(node.name);

  function pickEntry(stmtMap, rootName) {
    if (stmtMap.has("root")) return { id: "root", fallback: false };
    if (!rootName) return null;
    for (const stmt of stmtMap.values()) {
      if (stmt.kind === "value" && isComponentCall(stmt.expr) && stmt.expr.name === rootName) return { id: stmt.id, fallback: true };
    }
    return null;
  }

  function resolvesToComponentCall(node, syms) {
    const seen = new Set();
    let cur = node;
    while (isAST(cur) && cur.k === "Ref" && !seen.has(cur.n)) { seen.add(cur.n); cur = syms.get(cur.n); }
    return isComponentCall(cur);
  }

  function containsComponent(node) {
    let found = false;
    walkAST(node, (cur) => { if (isComponentCall(cur)) found = true; });
    return found;
  }

  function collectStateRefs(node) {
    if (!isAST(node)) return [];
    const refs = new Set();
    walkAST(node, (cur) => { if (cur.k === "StateRef") refs.add(cur.n); });
    return [...refs];
  }

  function collectQueryReads(nodes) {
    const reads = new Set();
    for (const node of nodes) if (node) walkAST(node, (cur) => { if (cur.k === "RuntimeRef" && cur.refType === "query") reads.add(cur.n); });
    return [...reads];
  }

  function findQueryCycles(queries) {
    const order = new Map(queries.map((q, i) => [q.statementId, i]));
    const reads = new Map(queries.map((q) => [q.statementId, q.waitFor ?? []]));
    const done = new Set(), path = [], cycles = [];
    const visit = (id) => {
      path.push(id);
      for (const dep of reads.get(id)) {
        const at = path.indexOf(dep);
        if (at >= 0) cycles.push(path.slice(at).sort((a, b) => order.get(a) - order.get(b)));
        else if (reads.has(dep) && !done.has(dep)) visit(dep);
      }
      path.pop();
      done.add(id);
    };
    for (const q of queries) if (!done.has(q.statementId)) visit(q.statementId);
    return cycles;
  }

  function onlyBuiltinFunctions(node) {
    let ok = true;
    walkAST(node, (cur) => { if (cur.k === "Comp" && BUILTIN_CALLS.get(cur.name)?.kind !== "function") ok = false; });
    return ok;
  }

  function evaluateStateDefault(value, declared, budget, depth = 0) {
    if (++budget.steps > L.maxEvaluationSteps) failLimit("parser", "size-limit", `State default evaluation exceeds ${L.maxEvaluationSteps} steps.`, budget.statementId);
    if (depth > L.maxStateDepth) failLimit("parser", "depth-limit", `State default nesting exceeds ${L.maxStateDepth} levels.`, budget.statementId);
    if (isAST(value)) {
      if (!onlyBuiltinFunctions(value)) return null;
      return evaluateAST(value, {
        getState: (name) => (hasOwn(declared, name) ? declared[name] : null),
        resolveRef: () => null,
        lib: budget.lib,
        budget,
        source: "parser",
        statementId: budget.statementId,
      }, false, depth);
    }
    if (Array.isArray(value)) return value.map((item) => evaluateStateDefault(item, declared, budget, depth + 1));
    if (isPlainObj(value)) {
      const out = dict();
      for (const k of Object.keys(value)) if (!isForbiddenKey(k)) out[k] = evaluateStateDefault(value[k], declared, budget, depth + 1);
      return out;
    }
    if (typeof value === "string") checkStringLength(value, "parser", budget.statementId);
    return value;
  }

  const stampedASTs = new WeakSet();

  const emptyParseResult = (incomplete = true, errors = []) => ({
    root: null,
    rootExpression: undefined,
    meta: { incomplete, unresolved: [], orphaned: [], statementCount: 0, errors },
    stateDeclarations: dict(),
    queryStatements: [],
    mutationStatements: [],
    fatalLimit: errors.some((e) => e.code === "size-limit" || e.code === "depth-limit"),
  });

  function buildParseResult(stmtMap, typedStmts, wasIncomplete, stmtCount, lib, partialRef) {
    const entry = pickEntry(stmtMap, lib.root);
    const syms = new Map();
    for (const [id, stmt] of stmtMap) {
      const expr = stmt.kind === "state" ? stmt.init : stmt.expr;
      syms.set(id, expr);
      if (!stampedASTs.has(expr)) {
        stampedASTs.add(expr);
        let n = 0;
        walkAST(expr, (node) => { if (isComponentCall(node)) node.componentId = node === expr ? id : `${id}.${n++}`; });
      }
    }

    const unreached = new Set();
    for (const [id, stmt] of stmtMap) {
      if (id !== entry?.id && stmt.kind !== "state" && stmt.kind !== "query" && stmt.kind !== "mutation") unreached.add(id);
    }

    const ctx = {
      syms, lib, errors: [], unres: [], unresSet: new Set(), unresHits: 0,
      visited: new Set(), memo: new Map(), partial: wasIncomplete,
      currentStatementId: entry?.id, unreached, steps: 0, nodes: 0,
    };

    let root = null, rootExpression;
    if (entry) {
      const mat = materializeValue(syms.get(entry.id), ctx, 0);
      if (isNode(mat)) root = withStatementId(mat, entry.id);
      else if (isAST(mat) && containsComponent(mat)) rootExpression = mat;
    }

    const stateDeclarations = dict(), queryStatements = [], mutationStatements = [];
    const defaultBudget = { steps: 0, nodes: 0, lib, statementId: undefined };

    for (const stmt of typedStmts) {
      if (stmt.kind === "state") {
        defaultBudget.statementId = stmt.id;
        const lowered = withStatement(ctx, stmt.id, () => materializeValue(stmt.init, ctx, 0));
        stateDeclarations[stmt.id] = cloneSafe(evaluateStateDefault(lowered, stateDeclarations, defaultBudget, 0));
      } else if (stmt.kind === "query") {
        const args = withStatement(ctx, stmt.id, () => stmt.call.args.map((a) => materializeExprInternal(a, ctx, new Set(), 0)));
        const deps = collectStateRefs(args[1]), waitFor = collectQueryReads([args[0], args[1]]);
        queryStatements.push({
          statementId: stmt.id, toolAST: args[0] ?? null, argsAST: args[1] ?? null,
          defaultsAST: args[2] ?? null, refreshAST: args[3] ?? null,
          deps: deps.length > 0 ? deps : undefined, waitFor: waitFor.length > 0 ? waitFor : undefined, complete: true,
        });
      } else if (stmt.kind === "mutation") {
        const args = withStatement(ctx, stmt.id, () => stmt.call.args.map((a) => materializeExprInternal(a, ctx, new Set(), 0)));
        mutationStatements.push({ statementId: stmt.id, toolAST: args[0] ?? null, argsAST: args[1] ?? null });
      }
    }

    for (const cycle of findQueryCycles(queryStatements)) {
      withStatement(ctx, cycle[0], () => pushParserIssue(ctx, "Query", "", { code: "query-cycle", cycle }));
    }

    for (const stmt of typedStmts) {
      const nodes = stmt.kind === "state" ? [stmt.init] : stmt.kind === "value" ? [stmt.expr] : stmt.call.args;
      for (const n of nodes) {
        for (const dep of collectStateRefs(n)) {
          if (dep === partialRef?.name && partialRef.stmts.has(stmt)) continue;
          if (!hasOwn(stateDeclarations, dep)) stateDeclarations[dep] = null;
        }
      }
    }

    validateStateObject(stateDeclarations, "parser");

    ctx.currentStatementId = entry?.id;
    const rootComp = lib.root ?? "";
    if (!entry) pushParserIssue(ctx, rootComp, "", { code: "no-root", reason: "missing" });
    else if (!root && !rootExpression && !resolvesToComponentCall(syms.get(entry.id), syms)) pushParserIssue(ctx, rootComp, "", { code: "no-root", reason: "not-component" });
    else if (entry.fallback) pushParserIssue(ctx, rootComp, "", { code: "no-root", reason: root ? "fallback" : "missing" });

    return {
      root,
      rootExpression,
      meta: { incomplete: wasIncomplete, unresolved: ctx.unres, orphaned: entry ? [...unreached] : [], statementCount: stmtCount, errors: ctx.errors },
      stateDeclarations,
      queryStatements,
      mutationStatements,
      fatalLimit: false,
    };
  }

  function parseProgram(library, input) {
    const lib = loadLibrary(library);
    const raw = String(input ?? "");
    try {
      if (utf8Bytes(raw) > L.maxProgramBytes) failLimit("parser", "size-limit", `Program size ${utf8Bytes(raw)} bytes exceeds the limit of ${L.maxProgramBytes}.`);
      const trimmed = preprocess(raw, false);
      if (!trimmed) return emptyParseResult(true);
      const { text, wasIncomplete } = autoClose(trimmed);
      const stmts = splitStatements(tokenize(text), true);
      if (stmts.length === 0) return emptyParseResult(wasIncomplete);
      const stmtMap = new Map();
      for (const s of stmts) stmtMap.set(s.id, classifyStatement(s, parseExpression(s.tokens, s.id)));
      return buildParseResult(stmtMap, [...stmtMap.values()], wasIncomplete, stmtMap.size, lib);
    } catch (e) {
      if (e instanceof LimitFault) return emptyParseResult(false, [e.error]);
      return emptyParseResult(false, [makeError("parser", "parse-exception", `Parser failed: ${e instanceof Error ? e.message : String(e)}`)]);
    }
  }

  function createStreamParser(library) {
    const lib = loadLibrary(library);
    let buf = "", cleaned = "", completedEnd = 0, completedRawCount = 0, ended = false;
    const completedStmtMap = new Map();

    function reset() { buf = ""; cleaned = ""; completedEnd = 0; completedStmtMap.clear(); completedRawCount = 0; ended = false; }

    function addCompletedText(text) {
      const t = text.trim();
      if (!t) return;
      for (const s of splitStatements(tokenize(t), true)) {
        if (++completedRawCount > L.maxStatements) failLimit("parser", "size-limit", `Program exceeds the limit of ${L.maxStatements} statements.`);
        completedStmtMap.set(s.id, classifyStatement(s, parseExpression(s.tokens, s.id)));
      }
    }

    function refreshCleaned(complete) {
      const next = preprocess(buf, !complete);
      if (!next.startsWith(cleaned.slice(0, completedEnd))) { completedEnd = 0; completedStmtMap.clear(); completedRawCount = 0; }
      cleaned = next;
    }

    function scanCompleted() {
      let depth = 0, ternaryDepth = 0, branchEmpty = false, inStr = "", esc = false, stmtStart = completedEnd;
      for (let i = completedEnd; i < cleaned.length; i++) {
        const c = cleaned[i];
        if (esc) { esc = false; continue; }
        if (c === "\\" && inStr) { esc = true; continue; }
        if (inStr) { if (c === inStr) inStr = ""; continue; }
        if (c === '"' || c === "'") { inStr = c; branchEmpty = false; continue; }
        if (c === "(" || c === "[" || c === "{") {
          if (++depth > L.maxExpressionDepth) failLimit("parser", "depth-limit", `Bracket nesting exceeds ${L.maxExpressionDepth} levels.`);
          branchEmpty = false;
        } else if (c === ")" || c === "]" || c === "}") {
          depth = Math.max(0, depth - 1); branchEmpty = false;
        } else if (c === "?" && depth === 0) {
          ternaryDepth++; branchEmpty = true;
        } else if (c === ":" && depth === 0 && ternaryDepth > 0) {
          ternaryDepth--; branchEmpty = true;
        } else if (c === "\n" && depth <= 0 && ternaryDepth <= 0 && !branchEmpty) {
          let peek = i + 1;
          while (peek < cleaned.length && (cleaned[peek] === " " || cleaned[peek] === "\t" || cleaned[peek] === "\r" || cleaned[peek] === "\n")) peek++;
          if (peek < cleaned.length && cleaned[peek] === "?") continue;
          const t = cleaned.slice(stmtStart, i).trim();
          if (t) addCompletedText(t);
          stmtStart = i + 1; completedEnd = i + 1;
        } else if (c !== " " && c !== "\t" && c !== "\r" && c !== "\n") branchEmpty = false;
      }
      return stmtStart;
    }

    function currentResult(complete = false) {
      if (complete) ended = true;
      try {
        if (utf8Bytes(buf) > L.maxProgramBytes) failLimit("parser", "size-limit", `Program size ${utf8Bytes(buf)} bytes exceeds the limit of ${L.maxProgramBytes}.`);
        refreshCleaned(complete);
        const pendingText = cleaned.slice(scanCompleted()).trim();
        if (!pendingText) {
          return completedRawCount === 0
            ? emptyParseResult(!complete)
            : buildParseResult(completedStmtMap, [...completedStmtMap.values()], false, completedStmtMap.size, lib);
        }
        const { text: closed, wasIncomplete } = autoClose(pendingText);
        const stmts = splitStatements(tokenize(closed), true);
        if (completedRawCount + stmts.length > L.maxStatements) failLimit("parser", "size-limit", `Program exceeds the limit of ${L.maxStatements} statements.`);
        if (stmts.length === 0) {
          return completedRawCount === 0
            ? emptyParseResult(wasIncomplete)
            : buildParseResult(completedStmtMap, [...completedStmtMap.values()], wasIncomplete, completedStmtMap.size, lib);
        }
        const allStmtMap = new Map(completedStmtMap), pendingStmts = new Set();
        for (const s of stmts) {
          if (completedStmtMap.has(s.id) && wasIncomplete && !complete) continue;
          const stmt = classifyStatement(s, parseExpression(s.tokens, s.id));
          allStmtMap.set(s.id, stmt);
          pendingStmts.add(stmt);
        }
        const tailMatch = complete ? null : /\$\w+$/.exec(buf);
        const tail = tailMatch ? tailMatch[0] : undefined;
        let tailName;
        if (tail && pendingText.endsWith(tail)) {
          const earlier = pendingText.slice(0, -tail.length);
          if (!new RegExp(`${tail.replace(/\$/g, "\\$")}(?!\\w)`).test(earlier)) tailName = tail;
        }
        return buildParseResult(allStmtMap, [...allStmtMap.values()], wasIncomplete, allStmtMap.size, lib, tailName ? { name: tailName, stmts: pendingStmts } : undefined);
      } catch (e) {
        if (e instanceof LimitFault) return emptyParseResult(false, [e.error]);
        return emptyParseResult(false, [makeError("parser", "parse-exception", `Parser failed: ${e instanceof Error ? e.message : String(e)}`)]);
      }
    }

    return Object.freeze({
      push(chunk, complete = false) { if (ended) reset(); buf += String(chunk ?? ""); return currentResult(complete); },
      set(fullText, complete = false) {
        const text = String(fullText ?? "");
        if (ended || text.length < buf.length || !text.startsWith(buf)) reset();
        const delta = text.slice(buf.length);
        if (delta) buf += delta;
        return currentResult(complete);
      },
      getResult: (complete = false) => currentResult(complete),
      finish: () => currentResult(true),
      open: (persistedState) => openResult(lib, currentResult(true), persistedState),
    });
  }

  /* ---- incremental edit merge (language.md 7) ---- */
  function parseMergeStatements(text) {
    const prepared = preprocess(text, false);
    if (!prepared) return [];
    return splitStatements(tokenize(prepared), true).map((stmt) => ({
      id: stmt.id, ast: parseExpression(stmt.tokens, stmt.id), raw: prepared.slice(stmt.start, stmt.end).trimEnd(),
    }));
  }

  function mergePrograms(oldProgram, patch, rootId = "root") {
    const existingText = String(oldProgram ?? ""), patchText = String(patch ?? "");
    if (utf8Bytes(existingText) > L.maxProgramBytes || utf8Bytes(patchText) > L.maxProgramBytes) {
      failLimit("parser", "size-limit", `Program or patch exceeds the limit of ${L.maxProgramBytes} bytes.`);
    }
    const existingStmts = parseMergeStatements(existingText), patchStmts = parseMergeStatements(patchText);
    if (existingStmts.length === 0) {
      const out = patchStmts.map((s) => s.raw).join("\n");
      if (utf8Bytes(out) > L.maxProgramBytes) failLimit("parser", "size-limit", `Merged program exceeds the limit of ${L.maxProgramBytes} bytes.`);
      return out;
    }
    if (patchStmts.length === 0) return preprocess(existingText, false);

    const merged = new Map(), asts = new Map(), order = [];
    for (const stmt of existingStmts) {
      if (!merged.has(stmt.id)) order.push(stmt.id);
      merged.set(stmt.id, stmt.raw); asts.set(stmt.id, stmt.ast);
    }
    for (const stmt of patchStmts) {
      if (stmt.ast.k === "Null") {
        merged.delete(stmt.id); asts.delete(stmt.id);
        const idx = order.indexOf(stmt.id);
        if (idx !== -1) order.splice(idx, 1);
        continue;
      }
      if (!merged.has(stmt.id)) order.push(stmt.id);
      merged.set(stmt.id, stmt.raw); asts.set(stmt.id, stmt.ast);
    }

    if (asts.has(rootId)) {
      const reachable = new Set([rootId]), queue = [rootId];
      while (queue.length > 0) {
        const node = asts.get(queue.pop());
        if (!node) continue;
        walkAST(node, (cur) => {
          if ((cur.k === "Ref" || cur.k === "RuntimeRef" || cur.k === "StateRef") && !reachable.has(cur.n) && asts.has(cur.n)) {
            reachable.add(cur.n); queue.push(cur.n);
          }
        });
      }
      for (const id of order) if (id.startsWith("$")) reachable.add(id);
      for (let i = order.length - 1; i >= 0; i--) {
        if (!reachable.has(order[i])) { merged.delete(order[i]); order.splice(i, 1); }
      }
    }

    if (order.length > L.maxStatements) failLimit("parser", "size-limit", `Merged program exceeds the limit of ${L.maxStatements} statements.`);
    const out = order.filter((id) => merged.has(id)).map((id) => merged.get(id)).join("\n");
    if (utf8Bytes(out) > L.maxProgramBytes) failLimit("parser", "size-limit", `Merged program exceeds the limit of ${L.maxProgramBytes} bytes.`);
    return out;
  }

  function tryMergePrograms(oldProgram, patch, rootId = "root") {
    try {
      return { ok: true, program: mergePrograms(oldProgram, patch, rootId), error: null };
    } catch (e) {
      if (e instanceof LimitFault) return { ok: false, program: null, error: e.error };
      return { ok: false, program: null, error: makeError("parser", "parse-exception", e instanceof Error ? e.message : String(e)) };
    }
  }

  /* ---- evaluator & tree builder (language.md 3, 5.2, 6.3) ---- */
  const makeActionPlan = (steps) => Object.freeze({ [SYM_PLAN]: true, steps: Object.freeze(steps) });
  const makeBinding = (target, value, expr) => Object.freeze({
    [SYM_BIND]: true, $binding: target, name: target, value, expr: expr ?? ast("StateRef", { n: "$value" }),
  });

  function checkStringsInValue(v, source, statementId, component, depth = 0) {
    if (v === null || v === undefined) return;
    if (typeof v === "string") { checkStringLength(v, source, statementId, component); return; }
    if (typeof v !== "object" || isNode(v) || isActionPlan(v) || isBinding(v) || isAST(v)) return;
    if (depth > L.maxExpressionDepth) failLimit(source, "depth-limit", `Value nesting exceeds ${L.maxExpressionDepth} levels.`, statementId, component);
    if (Array.isArray(v)) { for (let i = 0; i < v.length; i++) checkStringsInValue(v[i], source, statementId, component, depth + 1); return; }
    for (const k of Object.keys(v)) { checkStringLength(k, source, statementId, component); checkStringsInValue(v[k], source, statementId, component, depth + 1); }
  }

  function substituteLoopVar(node, varName, itemValue, charge, depth = 0) {
    charge(1);
    if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Template nesting exceeds ${L.maxExpressionDepth} levels.`);
    if (!isAST(node)) return node;
    switch (node.k) {
      case "Ref": return node.n === varName ? toLiteralAST(itemValue, depth + 1) : node;
      case "Member": {
        const subObj = substituteLoopVar(node.obj, varName, itemValue, charge, depth + 1);
        if (subObj.k === "Val" || subObj.k === "Obj") {
          const lit = literalValue(subObj);
          if (lit && lit.v && typeof lit.v === "object") return toLiteralAST(readOwnProp(lit.v, node.field), depth + 1);
        }
        return subObj === node.obj ? node : ast("Member", { obj: subObj, field: node.field }, node.h);
      }
      case "Index": {
        const subObj = substituteLoopVar(node.obj, varName, itemValue, charge, depth + 1);
        const subIdx = substituteLoopVar(node.index, varName, itemValue, charge, depth + 1);
        return subObj === node.obj && subIdx === node.index ? node : ast("Index", { obj: subObj, index: subIdx }, node.h);
      }
      case "BinOp": {
        const l = substituteLoopVar(node.left, varName, itemValue, charge, depth + 1);
        const r = substituteLoopVar(node.right, varName, itemValue, charge, depth + 1);
        return l === node.left && r === node.right ? node : ast("BinOp", { op: node.op, left: l, right: r }, node.h);
      }
      case "UnaryOp": {
        const o = substituteLoopVar(node.operand, varName, itemValue, charge, depth + 1);
        return o === node.operand ? node : ast("UnaryOp", { op: node.op, operand: o }, node.h);
      }
      case "Ternary": {
        const c = substituteLoopVar(node.cond, varName, itemValue, charge, depth + 1);
        const t = substituteLoopVar(node.then, varName, itemValue, charge, depth + 1);
        const e = substituteLoopVar(node.else, varName, itemValue, charge, depth + 1);
        return c === node.cond && t === node.then && e === node.else ? node : ast("Ternary", { cond: c, then: t, else: e }, node.h);
      }
      case "Arr": return ast("Arr", { els: node.els.map((e) => substituteLoopVar(e, varName, itemValue, charge, depth + 1)) }, node.h);
      case "Obj": return ast("Obj", { entries: node.entries.map(([k, v]) => [k, substituteLoopVar(v, varName, itemValue, charge, depth + 1)]) }, node.h);
      case "Comp": {
        if (node.name === "Each" && node.args.length >= 2) {
          const innerVar = node.args[1].k === "Ref" ? node.args[1].n : node.args[1].k === "Str" ? node.args[1].v : null;
          if (innerVar === varName) {
            const first = substituteLoopVar(node.args[0], varName, itemValue, charge, depth + 1);
            return ast("Comp", { ...node, args: [first, ...node.args.slice(1)] }, node.h);
          }
        }
        const sub = (a) => substituteLoopVar(a, varName, itemValue, charge, depth + 1);
        const args = node.args.map(sub);
        let mappedProps;
        if (node.mappedProps) {
          mappedProps = dict();
          for (const k of Object.keys(node.mappedProps)) mappedProps[k] = sub(node.mappedProps[k]);
        }
        return ast("Comp", { ...node, args, ...(mappedProps ? { mappedProps } : {}) }, node.h);
      }
      case "Assign": return ast("Assign", { target: node.target, value: substituteLoopVar(node.value, varName, itemValue, charge, depth + 1) }, node.h);
      default: return node;
    }
  }

  function evaluateRuntimeSchemaCheck(value, schema, fnName, path, evalCtx, strict, writtenIn) {
    const tmp = { lib: evalCtx.lib, errors: [], partial: false, currentStatementId: evalCtx.statementId };
    const checked = validateSchemaValue(value, schema, fnName, path, tmp, 0);
    for (const e of tmp.errors) evalCtx.reportError?.(`@${fnName}: ${e.message}`, writtenIn);
    return strict && tmp.errors.length > 0 ? INVALID : checked;
  }

  function missesRequiredArg(args, paramsSchema) {
    const req = Array.isArray(paramsSchema?.required) ? paramsSchema.required : [];
    const props = paramsSchema?.properties && typeof paramsSchema.properties === "object" ? paramsSchema.properties : {};
    return req.some((key) => (!hasOwn(args, key) || args[key] == null) && schemaDefaultValue(props[key]) === undefined);
  }

  function evaluateCallNamedArgs(node, params, evalCtx, depth) {
    const named = node.mappedProps ?? nameArgs(node.args, params), out = dict();
    for (const key of Object.keys(named)) out[key] = evaluateAST(named[key], evalCtx, false, depth + 1);
    return out;
  }

  function evaluateLibraryCallArgs(node, params, paramsSchema, evalCtx, depth) {
    const raw = evaluateCallNamedArgs(node, params, evalCtx, depth);
    const req = Array.isArray(paramsSchema?.required) ? paramsSchema.required : [];
    for (const key of Object.keys(raw)) if (raw[key] === null && !req.includes(key)) delete raw[key];
    return raw;
  }

  function evaluateLazyActionStep(name, args) {
    switch (name) {
      case "Run": {
        const refNode = args[0];
        return isAST(refNode) && refNode.k === "RuntimeRef" ? { type: ACTION_STEPS.Run, statementId: refNode.n, refType: refNode.refType } : null;
      }
      case "Set": return args.length >= 2 && isAST(args[0]) && args[0].k === "StateRef" ? { type: ACTION_STEPS.Set, target: args[0].n, valueAST: args[1] } : null;
      case "Reset": {
        const targets = args.filter((a) => isAST(a) && a.k === "StateRef").map((a) => a.n);
        return targets.length > 0 ? { type: ACTION_STEPS.Reset, targets } : null;
      }
      default: return null;
    }
  }

  function evaluateAST(node, evalCtx, withSchema, depth = 0) {
    const budget = evalCtx.budget, source = evalCtx.source ?? "runtime";
    const charge = (n = 1) => {
      budget.steps += n;
      if (budget.steps > L.maxEvaluationSteps) failLimit(source, "size-limit", `Evaluation exceeds the budget of ${L.maxEvaluationSteps} steps.`, evalCtx.statementId, evalCtx.component);
    };
    charge(1);
    if (depth > L.maxExpressionDepth) failLimit(source, "depth-limit", `Evaluation nesting exceeds ${L.maxExpressionDepth} levels.`, evalCtx.statementId, evalCtx.component);

    switch (node.k) {
      case "Str": case "Num": case "Bool": case "Val": return node.v;
      case "Null": case "Ph": return null;
      case "StateRef": {
        if (evalCtx.extraScope && hasOwn(evalCtx.extraScope, node.n)) return evalCtx.extraScope[node.n];
        const v = evalCtx.getState(node.n);
        return v === undefined ? null : v;
      }
      case "Ref":
      case "RuntimeRef": { const v = evalCtx.resolveRef(node.n, depth + 1); return v === undefined ? null : v; }
      case "Arr": return node.els.map((el) => evaluateAST(el, evalCtx, withSchema, depth + 1));
      case "Obj": {
        const out = dict();
        for (const [k, v] of node.entries) {
          const ev = evaluateAST(v, evalCtx, false, depth + 1);
          if (!isForbiddenKey(k)) out[k] = ev;
        }
        return out;
      }
      case "Assign": return makeBinding(node.target, evalCtx.getState(node.target) ?? null, node.value);
      case "UnaryOp":
        if (node.op === "!") return !evaluateAST(node.operand, evalCtx, false, depth + 1);
        if (node.op === "-") { const r = -toNumber(evaluateAST(node.operand, evalCtx, false, depth + 1)); return r === 0 ? 0 : r; }
        return null;
      case "Ternary":
        return evaluateAST(node.cond, evalCtx, false, depth + 1)
          ? evaluateAST(node.then, evalCtx, withSchema, depth + 1)
          : evaluateAST(node.else, evalCtx, withSchema, depth + 1);
      case "BinOp": {
        if (node.op === "&&") { const left = evaluateAST(node.left, evalCtx, false, depth + 1); return left ? evaluateAST(node.right, evalCtx, withSchema, depth + 1) : left; }
        if (node.op === "||") { const left = evaluateAST(node.left, evalCtx, withSchema, depth + 1); return left ? left : evaluateAST(node.right, evalCtx, withSchema, depth + 1); }
        const left = evaluateAST(node.left, evalCtx, false, depth + 1);
        const right = evaluateAST(node.right, evalCtx, false, depth + 1);
        switch (node.op) {
          case "+": {
            if (typeof left === "string" || typeof right === "string") {
              const sa = asStr(left), sb = asStr(right);
              if (sa.length + sb.length > L.maxStringLength) {
                failLimit(source, "size-limit", `Concatenated string length ${sa.length + sb.length} exceeds ${L.maxStringLength}.`, evalCtx.statementId, evalCtx.component);
              }
              return sa + sb;
            }
            const r = toNumber(left) + toNumber(right);
            return r === 0 ? 0 : r;
          }
          case "-": { const r = toNumber(left) - toNumber(right); return r === 0 ? 0 : r; }
          case "*": { const r = toNumber(left) * toNumber(right); return r === 0 ? 0 : r; }
          case "/": { const d = toNumber(right); if (d === 0) return 0; const r = toNumber(left) / d; return r === 0 ? 0 : r; }
          case "%": { const d = toNumber(right); if (d === 0) return 0; const r = toNumber(left) % d; return r === 0 ? 0 : r; }
          case "==": return looseEq(left, right);
          case "!=": return !looseEq(left, right);
          case ">": return toNumber(left) > toNumber(right);
          case "<": return toNumber(left) < toNumber(right);
          case ">=": return toNumber(left) >= toNumber(right);
          case "<=": return toNumber(left) <= toNumber(right);
          default: return null;
        }
      }
      case "Member": {
        const obj = evaluateAST(node.obj, evalCtx, false, depth + 1);
        if (obj == null) return null;
        if (Array.isArray(obj)) {
          if (node.field === "length") return obj.length;
          charge(obj.length);
          return obj.map((item) => readOwnProp(item, node.field));
        }
        return readOwnProp(obj, node.field);
      }
      case "Index": {
        const obj = evaluateAST(node.obj, evalCtx, false, depth + 1);
        const idx = evaluateAST(node.index, evalCtx, false, depth + 1);
        if (obj == null || idx == null) return null;
        if (Array.isArray(obj)) {
          const i = toNumber(idx);
          return Number.isInteger(i) && i >= 0 && i < obj.length ? (obj[i] ?? null) : null;
        }
        return readOwnProp(obj, asStr(idx));
      }
      case "Comp": {
        const builtin = BUILTIN_FUNCTIONS[node.name];
        if (builtin) {
          if (builtin.lazy) {
            if (node.name === "Each") {
              if (node.args.length < 3) return [];
              const arr = evaluateAST(node.args[0], evalCtx, false, depth + 1);
              if (!Array.isArray(arr)) return [];
              if (arr.length > L.maxEachItems) failLimit(source, "size-limit", `@Each array length ${arr.length} exceeds the limit of ${L.maxEachItems}.`, evalCtx.statementId, evalCtx.component);
              const varArg = node.args[1];
              const varName = varArg.k === "Ref" ? varArg.n : varArg.k === "Str" ? varArg.v : null;
              if (!varName) return [];
              const template = node.args[2];
              return arr.map((item) => {
                const sub = substituteLoopVar(template, varName, item, charge, depth + 1);
                const childCtx = { ...evalCtx, resolveRef: (refName, d) => (refName === varName ? item : evalCtx.resolveRef(refName, d)) };
                return evaluateAST(sub, childCtx, withSchema, depth + 1);
              });
            }
            return null;
          }
          return builtin.fn(evaluateCallNamedArgs(node, BUILTIN_CALLS.get(node.name).params, evalCtx, depth), charge);
        }

        if (isBuiltinStep(node.name)) {
          if (node.name === "Action") {
            const list = node.args.length > 0 ? evaluateAST(node.args[0], evalCtx, false, depth + 1) : [];
            const steps = [];
            if (Array.isArray(list)) for (const item of list) if (isActionPlan(item)) steps.push(...item.steps);
            return makeActionPlan(steps);
          }
          const stepDef = BUILTIN_STEP_DEFS[node.name];
          const step = stepDef.step
            ? stepDef.step(evaluateCallNamedArgs(node, BUILTIN_CALLS.get(node.name).params, evalCtx, depth), evalCtx.statementId)
            : evaluateLazyActionStep(node.name, node.args);
          return makeActionPlan(step ? [step] : []);
        }

        const fnSpec = evalCtx.lib.functionSchemas.get(node.name);
        if (fnSpec) {
          const rawArgs = evaluateLibraryCallArgs(node, fnSpec.params, fnSpec.paramsSchema, evalCtx, depth);
          if (missesRequiredArg(rawArgs, fnSpec.paramsSchema)) return null;
          const checkedArgs = evaluateRuntimeSchemaCheck(rawArgs, fnSpec.paramsSchema, node.name, "", evalCtx, false, node.writtenIn);
          if (checkedArgs === INVALID) return null;
          const impl = evalCtx.lib.implementations.get(node.name);
          if (!impl) { evalCtx.reportError?.(`@${node.name}: no implementation registered`, node.writtenIn); return null; }
          let result;
          try { result = impl(toPlainData(checkedArgs)); } catch (e) { evalCtx.reportError?.(`@${node.name} threw: ${e instanceof Error ? e.message : String(e)}`, node.writtenIn); return null; }
          checkStringsInValue(result, source, evalCtx.statementId, node.name);
          if (!fnSpec.returnsSchema) return result ?? null;
          const checkedRet = evaluateRuntimeSchemaCheck(result, fnSpec.returnsSchema, node.name, "/returns", evalCtx, false, node.writtenIn);
          return checkedRet === INVALID ? null : (checkedRet ?? null);
        }

        const actSpec = evalCtx.lib.actionSchemas.get(node.name);
        if (actSpec) {
          const rawArgs = evaluateLibraryCallArgs(node, actSpec.params, actSpec.paramsSchema, evalCtx, depth);
          if (missesRequiredArg(rawArgs, actSpec.paramsSchema)) return makeActionPlan([]);
          const checkedParams = evaluateRuntimeSchemaCheck(rawArgs, actSpec.paramsSchema, node.name, "", evalCtx, true, node.writtenIn);
          return checkedParams === INVALID ? makeActionPlan([]) : makeActionPlan([{ type: "custom_action", name: node.name, params: checkedParams }]);
        }

        if (node.mappedProps) {
          const props = dict();
          for (const key of Object.keys(node.mappedProps)) {
            const val = node.mappedProps[key], bindable = evalCtx.lib.isBindable(node.name, key);
            if (val.k === "StateRef" && withSchema && bindable) props[key] = makeBinding(val.n, evalCtx.getState(val.n) ?? null);
            else if (val.k === "StateRef") props[key] = withSchema ? (evalCtx.getState(val.n) ?? null) : val;
            else props[key] = evaluateAST(val, evalCtx, withSchema, depth + 1);
          }
          const def = evalCtx.lib.components.get(node.name);
          if (def) {
            for (const p of def.params) {
              if (p.required && (!hasOwn(props, p.name) || props[p.name] === null) && p.defaultValue !== undefined) {
                props[p.name] = cloneSafe(p.defaultValue);
              }
            }
          }
          return createElement(node.name, props, false, true, node.componentId, node.statementId);
        }
        return null;
      }
      default: return null;
    }
  }

  /** Evaluates an ElementNode tree into frozen OpenUiNodes while enforcing node, step, and depth limits. */
  function buildSessionTree(parseResult, baseEvalCtx, runtimeErrors) {
    const budget = baseEvalCtx.budget, lib = baseEvalCtx.lib;
    const chargeStep = (n = 1) => {
      budget.steps += n;
      if (budget.steps > L.maxEvaluationSteps) failLimit("runtime", "size-limit", `Evaluation exceeds the budget of ${L.maxEvaluationSteps} steps.`);
    };

    function evalPropValue(value, evalCtx, bindable, formName, depth) {
      chargeStep(1);
      if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Rendered tree nesting exceeds ${L.maxExpressionDepth} levels.`, evalCtx.statementId, evalCtx.component);
      if (value === null || value === undefined || typeof value !== "object") return value;
      if (isBinding(value)) return bindable ? makeBinding(value.name, evalCtx.getState(value.name) ?? null, value.expr) : (evalCtx.getState(value.name) ?? null);
      if (isAST(value)) {
        if (value.k === "StateRef" && bindable) return makeBinding(value.n, evalCtx.getState(value.n) ?? null);
        const res = evaluateAST(value, evalCtx, true, depth);
        if (isNode(res)) return buildNode(res, formName, depth);
        if (Array.isArray(res)) return res.map((item) => (isNode(item) ? buildNode(item, formName, depth) : evalStaticContainer(item, evalCtx, bindable, formName, depth + 1)));
        if (isBinding(res)) return bindable ? makeBinding(res.name, evalCtx.getState(res.name) ?? null, res.expr) : (evalCtx.getState(res.name) ?? null);
        return evalStaticContainer(res, evalCtx, false, formName, depth);
      }
      if (isNode(value)) return buildNode(value, formName, depth);
      if (isActionPlan(value)) return value;
      if (Array.isArray(value)) return value.map((item) => evalPropValue(item, evalCtx, bindable, formName, isNode(item) ? depth : depth + 1));
      const out = dict();
      for (const k of Object.keys(value)) if (!isForbiddenKey(k)) out[k] = evalPropValue(value[k], evalCtx, bindable, formName, depth + 1);
      return out;
    }

    function evalStaticContainer(value, evalCtx, bindable, formName, depth) {
      if (value === null || value === undefined || typeof value !== "object") return value;
      if (isNode(value)) return buildNode(value, formName, depth);
      if (isActionPlan(value) || isBinding(value)) return value;
      if (isAST(value)) return evalPropValue(value, evalCtx, bindable, formName, depth);
      chargeStep(1);
      if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Data nesting exceeds ${L.maxExpressionDepth} levels.`, evalCtx.statementId, evalCtx.component);
      if (Array.isArray(value)) return value.map((item) => evalStaticContainer(item, evalCtx, bindable, formName, depth + 1));
      const out = dict();
      for (const k of Object.keys(value)) if (!isForbiddenKey(k)) out[k] = evalStaticContainer(value[k], evalCtx, bindable, formName, depth + 1);
      return out;
    }

    function buildNode(el, enclosingForm, depth) {
      if (++budget.nodes > L.maxNodes) failLimit("runtime", "size-limit", `Rendered tree exceeds the limit of ${L.maxNodes} component nodes.`, el.statementId, el.type);
      chargeStep(1);
      if (depth > L.maxExpressionDepth) failLimit("runtime", "depth-limit", `Rendered tree nesting exceeds ${L.maxExpressionDepth} levels.`, el.statementId, el.type);

      const formNameProp = hasOwn(lib.traits.forms, el.type) ? lib.traits.forms[el.type] : null;
      const evaluated = dict();
      let currentKey = "";
      const report = (msg, writtenIn) => {
        runtimeErrors.push(makeError("runtime", "runtime-error", `Evaluating prop "${currentKey}" on ${el.type} failed: ${msg}`, {
          statementId: writtenIn ?? el.statementId, component: el.type, hint: `Check the expression used for prop "${currentKey}"`,
        }));
      };
      const nodeCtx = { ...baseEvalCtx, statementId: el.statementId, component: el.type, reportError: report };

      let childForm = enclosingForm;
      if (formNameProp && hasOwn(el.props, formNameProp)) {
        currentKey = formNameProp;
        try {
          const fnVal = evalPropValue(el.props[formNameProp], nodeCtx, lib.isBindable(el.type, formNameProp), enclosingForm, depth + 1);
          evaluated[formNameProp] = fnVal;
          if (typeof fnVal === "string" && fnVal.length > 0 && !isForbiddenKey(fnVal)) childForm = fnVal;
        } catch (e) {
          if (e instanceof LimitFault) throw e;
          evaluated[formNameProp] = null; report(e instanceof Error ? e.message : String(e));
        }
      }

      for (const propKey of Object.keys(el.props)) {
        if (propKey === formNameProp) continue;
        currentKey = propKey;
        try {
          evaluated[propKey] = evalPropValue(el.props[propKey], nodeCtx, lib.isBindable(el.type, propKey), childForm, depth + 1);
        } catch (e) {
          if (e instanceof LimitFault) throw e;
          evaluated[propKey] = null; report(e instanceof Error ? e.message : String(e));
        }
      }

      return Object.freeze({
        [SYM_NODE]: true,
        type: el.type,
        statementId: el.statementId ?? null,
        componentId: el.componentId ?? null,
        formName: enclosingForm ?? null,
        props: Object.freeze(evaluated),
      });
    }

    if (parseResult.root) return buildNode(parseResult.root, null, 0);
    if (!parseResult.rootExpression) return null;
    const rootVal = evaluateAST(parseResult.rootExpression, { ...baseEvalCtx, statementId: "root" }, true, 0);
    if (isNode(rootVal)) return buildNode(withStatementId(rootVal, "root"), null, 1);
    runtimeErrors.push(makeError("runtime", "no-root", "root does not evaluate to a component", { statementId: "root" }));
    return null;
  }

  /* ---- regex safety guard & validation rules (language.md 5.4) ---- */
  const RegexGuard = (() => {
    const MAXCP = 0x10ffff, S0 = 0xd800, S1 = 0xdfff;
    const DIGIT = [[0x30, 0x39]], WORD = [[0x30, 0x39], [0x41, 0x5a], [0x5f, 0x5f], [0x61, 0x7a]];
    const SPACE = [[0x09, 0x0d], [0x20, 0x20], [0xa0, 0xa0], [0x1680, 0x1680], [0x2000, 0x200a], [0x2028, 0x2029], [0x202f, 0x202f], [0x205f, 0x205f], [0x3000, 0x3000], [0xfeff, 0xfeff]];
    const LINE_TERMS = [[0x0a, 0x0a], [0x0d, 0x0d], [0x2028, 0x2029]];
    const SYNTAX = "^$\\.*+?()[]{}|/-";
    class SyntaxErr extends Error {}
    const syntax = (m) => { throw new SyntaxErr(m); };

    function noSurrogates(r) {
      if (r[0] > r[1]) return [];
      if (r[1] < S0 || r[0] > S1) return [r];
      const out = [];
      if (r[0] < S0) out.push([r[0], S0 - 1]);
      if (r[1] > S1) out.push([S1 + 1, r[1]]);
      return out;
    }

    function normalize(spans) {
      const split = spans.flatMap(noSurrogates).sort((a, b) => a[0] - b[0] || a[1] - b[1]), merged = [];
      for (const s of split) {
        const last = merged[merged.length - 1];
        if (last && s[0] <= last[1] + 1) last[1] = Math.max(last[1], s[1]);
        else merged.push([s[0], s[1]]);
      }
      return merged;
    }

    function complement(spans) {
      const out = [];
      let cursor = 0;
      for (const s of normalize(spans)) { if (s[0] > cursor) out.push(...noSurrogates([cursor, s[0] - 1])); cursor = s[1] + 1; }
      if (cursor <= MAXCP) out.push(...noSurrogates([cursor, MAXCP]));
      return normalize(out);
    }

    function overlap(a, b) {
      let i = 0, j = 0;
      while (i < a.length && j < b.length) { if (a[i][1] < b[j][0]) i++; else if (b[j][1] < a[i][0]) j++; else return true; }
      return false;
    }

    function codePoints(text) {
      const out = [];
      for (let i = 0; i < text.length; i++) {
        const c = text.charCodeAt(i);
        if (c >= 0xd800 && c <= 0xdbff) {
          const d = text.charCodeAt(i + 1);
          if (!(d >= 0xdc00 && d <= 0xdfff)) syntax("Lone high surrogate");
          out.push(((c - 0xd800) << 10) + (d - 0xdc00) + 0x10000); i++;
        } else if (c >= 0xdc00 && c <= 0xdfff) syntax("Lone low surrogate");
        else out.push(c);
      }
      return out;
    }

    const valuePoints = (text) => Array.from(text, (ch) => ch.codePointAt(0));

    function parse(points) {
      let pos = 0, groupDepth = 0;
      const eof = () => pos >= points.length, peek = (o = 0) => (pos + o < points.length ? points[pos + o] : -1);
      const next = () => (eof() ? syntax("Unexpected end") : points[pos++]);
      const eat = (ch) => (peek() === ch.codePointAt(0) ? (pos++, true) : false);
      const is = (c, ch) => c === ch.codePointAt(0);
      const isQuant = (c) => c === 42 || c === 43 || c === 63 || c === 123;

      function disjunction() { const b = [alternative()]; while (eat("|")) b.push(alternative()); return b.length === 1 ? b[0] : { t: "alt", b }; }
      function alternative() {
        const items = [];
        while (!eof() && !is(peek(), "|") && !is(peek(), ")")) items.push(term());
        return items.length === 0 ? { t: "empty" } : items.length === 1 ? items[0] : { t: "cat", items };
      }
      function term() {
        const a = atom();
        if (!isQuant(peek())) return a;
        if (a.t === "anchor" || a.t === "look") syntax("Quantifier on assertion");
        const q = next();
        let min, max;
        if (q === 42) { min = 0; max = null; } else if (q === 43) { min = 1; max = null; } else if (q === 63) { min = 0; max = 1; } else [min, max] = braced();
        const lazy = eat("?");
        if (isQuant(peek())) syntax("Chained quantifiers");
        return { t: "rep", c: a, min, max, lazy };
      }
      function decimal() {
        if (peek() < 48 || peek() > 57) return null;
        let v = 0;
        while (peek() >= 48 && peek() <= 57) v = Math.min(v * 10 + (next() - 48), 2147483647);
        return v;
      }
      function braced() {
        const min = decimal();
        if (min === null || min > L.maxRegexRepeat) syntax("Invalid brace quantifier");
        if (eat("}")) return [min, min];
        if (!eat(",")) syntax("Malformed brace quantifier");
        if (eat("}")) return [min, null];
        const max = decimal();
        if (max === null || !eat("}") || max > L.maxRegexRepeat || max < min) syntax("Invalid brace quantifier");
        return [min, max];
      }
      function atom() {
        const c = next();
        switch (c) {
          case 94: return { t: "anchor", a: "^" };
          case 36: return { t: "anchor", a: "$" };
          case 46: return { t: "set", r: complement(LINE_TERMS) };
          case 91: return cls();
          case 40: return group();
          case 92: { const e = escape(false); return e.anchor ? { t: "anchor", a: e.anchor } : { t: "set", r: e.ranges || [[e.single, e.single]] }; }
          case 123: case 125: case 93: return syntax("Unescaped bracket");
          case 42: case 43: case 63: return syntax("Nothing to repeat");
          default: return { t: "set", r: [[c, c]] };
        }
      }
      function group() {
        if (++groupDepth > L.maxExpressionDepth) syntax("Group nesting too deep");
        try {
          if (!eat("?")) { const body = disjunction(); if (!eat(")")) syntax("Unclosed group"); return { t: "group", c: body }; }
          const m = peek();
          if (!is(m, ":") && !is(m, "=") && !is(m, "!")) syntax("Unsupported group extension");
          next();
          const inner = disjunction();
          if (!eat(")")) syntax("Unclosed group");
          return is(m, ":") ? { t: "group", c: inner } : { t: "look", neg: is(m, "!"), c: inner };
        } finally { groupDepth--; }
      }
      function cls() {
        const neg = eat("^"), ranges = [];
        while (!eof() && !is(peek(), "]")) ranges.push(...classItem());
        if (!eat("]") || ranges.length === 0) syntax("Malformed character class");
        const norm = normalize(ranges);
        return { t: "set", r: neg ? complement(norm) : norm };
      }
      function classItem() {
        const [first, firstRanges] = classAtom();
        if (!is(peek(), "-") || is(peek(1), "]")) return firstRanges;
        next();
        if (is(peek(), "-")) syntax("Class subtraction unsupported");
        const [second] = classAtom();
        if (first === null || second === null || first > second) syntax("Invalid class range");
        return [[first, second]];
      }
      function classAtom() {
        const c = peek();
        if (is(c, "\\")) { next(); const e = escape(true); return e.ranges ? [null, e.ranges] : [e.single, [[e.single, e.single]]]; }
        if (is(c, "[") || (is(c, "&") && is(peek(1), "&"))) syntax("Nested class unsupported");
        const lit = next();
        return [lit, [[lit, lit]]];
      }
      const one = (v) => ({ single: v });
      function escape(inClass) {
        if (eof()) syntax("Trailing backslash");
        const c = next(), ch = String.fromCodePoint(c);
        switch (ch) {
          case "b": return inClass ? one(8) : { anchor: "b" };
          case "B": if (inClass) syntax("\\B inside class"); return { anchor: "B" };
          case "d": return { ranges: DIGIT };
          case "D": return { ranges: complement(DIGIT) };
          case "w": return { ranges: WORD };
          case "W": return { ranges: complement(WORD) };
          case "s": return { ranges: normalize(SPACE) };
          case "S": return { ranges: complement(SPACE) };
          case "t": return one(9);
          case "n": return one(10);
          case "v": return one(11);
          case "f": return one(12);
          case "r": return one(13);
          case "0": if (peek() >= 48 && peek() <= 57) syntax("Octal escape"); return one(0);
          case "x": return one(fixedHex(2));
          case "u": return one(eat("{") ? bracedHex() : notSurrogate(fixedHex(4)));
        }
        if (c >= 49 && c <= 57) syntax("Backreference unsupported");
        if (SYNTAX.includes(ch)) return one(c);
        return syntax("Unsupported escape");
      }
      const hexVal = (c) => (c >= 48 && c <= 57 ? c - 48 : c >= 65 && c <= 70 ? c - 55 : c >= 97 && c <= 102 ? c - 87 : -1);
      function fixedHex(digits) {
        let v = 0;
        for (let i = 0; i < digits; i++) { const h = hexVal(peek()); if (h < 0) syntax("Invalid hex escape"); next(); v = (v << 4) | h; }
        return v;
      }
      function bracedHex() {
        let v = 0, count = 0;
        while (!eof() && !is(peek(), "}")) {
          const h = hexVal(peek());
          if (h < 0) syntax("Invalid braced unicode escape");
          next(); v = v * 16 + h; count++;
          if (v > MAXCP) syntax("Code point out of range");
        }
        if (!count || !eat("}")) syntax("Malformed braced unicode escape");
        return notSurrogate(v);
      }
      const notSurrogate = (c) => (c >= S0 && c <= S1 ? syntax("Surrogate escape") : c);

      const tree = disjunction();
      if (!eof()) syntax("Unmatched parenthesis");
      return tree;
    }

    const unwrap = (n) => { while (n.t === "group") n = n.c; return n; };
    const kids = (n) => (n.t === "group" || n.t === "look" || n.t === "rep" ? [n.c] : n.t === "cat" ? n.items : n.t === "alt" ? n.b : []);
    const nullable = (n) => (
      n.t === "empty" || n.t === "anchor" || n.t === "look" ? true
        : n.t === "set" ? false
          : n.t === "rep" && n.min === 0 ? true
            : n.t === "alt" ? n.b.some(nullable)
              : kids(n).every(nullable)
    );
    function first(n) {
      switch (n.t) {
        case "set": return n.r;
        case "group": return first(n.c);
        case "rep": return n.max === 0 ? [] : first(n.c);
        case "alt": return normalize(n.b.flatMap(first));
        case "cat": {
          const acc = [];
          for (const item of n.items) { acc.push(...first(item)); if (!nullable(item)) break; }
          return normalize(acc);
        }
        default: return [];
      }
    }
    function chars(n) {
      if (n.t === "set") return n.r;
      const c = n.t === "group" ? [n.c] : n.t === "rep" ? (n.max === 0 ? [] : [n.c]) : n.t === "cat" ? n.items : n.t === "alt" ? n.b : [];
      return c.length ? normalize(c.flatMap(chars)) : [];
    }
    const unbounded = (n) => (n.t === "rep" && n.max === null) || kids(n).some(unbounded);
    const nested = (n) => (n.t === "rep" && (n.max === null || n.max > 1) && unbounded(n.c)) || kids(n).some(nested);
    function overlappingAlt(n) {
      if (n.t === "rep" && n.max === null && unwrap(n.c).t === "alt") {
        const f = unwrap(n.c).b.map((b) => first(unwrap(b)));
        for (let i = 0; i < f.length; i++) for (let j = i + 1; j < f.length; j++) if (overlap(f[i], f[j])) return true;
      }
      return kids(n).some(overlappingAlt);
    }
    function adjacent(n) {
      if (n.t === "cat") {
        for (let i = 0; i < n.items.length; i++) {
          const x = unwrap(n.items[i]);
          if (x.t !== "rep" || x.max !== null) continue;
          const xc = chars(x.c);
          for (let k = i + 1; k < n.items.length; k++) {
            const y = unwrap(n.items[k]);
            if (y.t === "rep" && y.max === null && overlap(xc, chars(y.c))) return true;
            if (!nullable(n.items[k])) break;
          }
        }
      }
      return kids(n).some(adjacent);
    }

    function analyze(pattern) {
      if (typeof pattern !== "string") return { reason: "INVALID_TYPE" };
      if (pattern.length > L.maxPatternLength) return { reason: "PATTERN_TOO_LONG" };
      let tree;
      try {
        const pts = codePoints(pattern);
        if (pts.length > L.maxPatternLength) return { reason: "PATTERN_TOO_LONG" };
        tree = parse(pts);
      } catch (e) {
        if (e instanceof SyntaxErr) return { reason: "UNSUPPORTED_SYNTAX" };
        throw e;
      }
      if (nested(tree)) return { reason: "NESTED_QUANTIFIER" };
      if (overlappingAlt(tree)) return { reason: "OVERLAPPING_ALTERNATION" };
      if (adjacent(tree)) return { reason: "ADJACENT_OVERLAP" };
      return { tree };
    }

    const inSet = (r, c) => {
      let lo = 0, hi = r.length - 1;
      while (lo <= hi) {
        const mid = (lo + hi) >> 1;
        if (c < r[mid][0]) hi = mid - 1; else if (c > r[mid][1]) lo = mid + 1; else return true;
      }
      return false;
    };
    const isWordCp = (c) => c !== undefined && inSet(WORD, c);
    class TooLong extends Error {}

    function test(pattern, value) {
      const a = analyze(pattern);
      if (!a.tree || typeof value !== "string" || value.length > L.maxRegexValueLength) return false;
      const cp = valuePoints(value), n = cp.length;
      let steps = 0;

      const matchNode = (node, i, k) => {
        if (++steps > L.maxRegexSteps) throw new TooLong();
        switch (node.t) {
          case "empty": return k(i);
          case "set": return i < n && inSet(node.r, cp[i]) && k(i + 1);
          case "group": return matchNode(node.c, i, k);
          case "look": { const ok = matchNode(node.c, i, () => true); return (node.neg ? !ok : ok) && k(i); }
          case "anchor": {
            const ok = node.a === "^" ? i === 0 : node.a === "$" ? i === n : (isWordCp(cp[i - 1]) !== isWordCp(cp[i])) === (node.a === "b");
            return ok && k(i);
          }
          case "cat": {
            const seq = (j, pos) => (j === node.items.length ? k(pos) : matchNode(node.items[j], pos, (q) => seq(j + 1, q)));
            return seq(0, i);
          }
          case "alt": return node.b.some((b) => matchNode(b, i, k));
          default: return matchRep(node, i, k);
        }
      };

      const matchRep = (node, i, k) => {
        const { min, max, lazy, c } = node;
        if (c.t === "set") {
          let run = 0;
          while ((max === null || run < max) && i + run < n && inSet(c.r, cp[i + run])) {
            run++;
            if (++steps > L.maxRegexSteps) throw new TooLong();
          }
          if (run < min) return false;
          if (lazy) { for (let j = min; j <= run; j++) if (k(i + j)) return true; }
          else { for (let j = run; j >= min; j--) if (k(i + j)) return true; }
          return false;
        }
        const more = (count, pos) => {
          const again = () => (max === null || count < max) && matchNode(c, pos, (q) => (q === pos && count >= min ? false : more(count + 1, q)));
          const stop = () => count >= min && k(pos);
          return lazy ? stop() || again() : again() || stop();
        };
        return more(0, i);
      };

      try {
        for (let start = 0; start <= n; start++) if (matchNode(a.tree, start, () => true)) return true;
        return false;
      } catch (e) {
        if (e instanceof TooLong || e instanceof RangeError) return false;
        throw e;
      }
    }

    return { analyze, test };
  })();

  const unwrapStoredFieldValue = (v) => (
    v !== null && typeof v === "object" && !Array.isArray(v) && hasOwn(v, "value") && hasOwn(v, "componentType") ? v.value : v
  );

  function isEmptyValue(value) {
    const v = unwrapStoredFieldValue(value);
    if (v === null || v === undefined || v === "") return true;
    if (Array.isArray(v) && v.length === 0) return true;
    return typeof v === "object" && !Array.isArray(v) && Object.keys(v).length === 0;
  }

  function isAbsoluteUrlWithHost(s) {
    if (typeof s !== "string" || s.length === 0 || /\s/.test(s)) return false;
    const colon = s.indexOf(":");
    if (colon <= 0 || !/^[A-Za-z][A-Za-z0-9+.-]*$/.test(s.slice(0, colon))) return false;
    const rest = s.slice(colon + 1);
    if (!rest.startsWith("//")) return false;
    let auth = rest.slice(2);
    const end = auth.search(/[/?#\\]/);
    if (end >= 0) auth = auth.slice(0, end);
    const host = auth.slice(auth.lastIndexOf("@") + 1);
    if (!host || host[0] === ":") return false;
    if (typeof URL === "function") { try { return new URL(s).host.length > 0; } catch { return false; } }
    return true;
  }

  const RX_EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
  const NUMERIC_RULE_KEYS = new Set(["min", "max", "minLength", "maxLength"]);

  const RULE_VALIDATORS = Object.freeze({
    required(value) {
      const v = unwrapStoredFieldValue(value);
      if (isEmptyValue(v)) return "This field is required";
      if (v !== null && typeof v === "object" && !Array.isArray(v)) {
        const vals = Object.values(v);
        if (vals.length > 0 && vals.every((x) => typeof x === "boolean") && !vals.some(Boolean)) return "This field is required";
      }
      return null;
    },
    email(value) {
      const v = unwrapStoredFieldValue(value);
      return isEmptyValue(v) ? null : typeof v === "string" && RX_EMAIL.test(v) ? null : "Enter a valid email address";
    },
    url(value) {
      const v = unwrapStoredFieldValue(value);
      return isEmptyValue(v) ? null : typeof v === "string" && isAbsoluteUrlWithHost(v) ? null : "Enter a valid URL";
    },
    numeric(value) {
      const v = unwrapStoredFieldValue(value);
      if (isEmptyValue(v)) return null;
      if (typeof v === "number" && !Number.isNaN(v)) return null;
      if (typeof v === "string" && v.trim() !== "" && !Number.isNaN(parseFloat(v))) return null;
      return "Enter a number";
    },
    min(value, arg) {
      const v = unwrapStoredFieldValue(value);
      if (isEmptyValue(v)) return null;
      const n = typeof v === "number" ? v : parseFloat(asStr(v));
      return Number.isNaN(n) || n >= Number(arg) ? null : `Must be ${arg} or more`;
    },
    max(value, arg) {
      const v = unwrapStoredFieldValue(value);
      if (isEmptyValue(v)) return null;
      const n = typeof v === "number" ? v : parseFloat(asStr(v));
      return Number.isNaN(n) || n <= Number(arg) ? null : `Must be ${arg} or less`;
    },
    minLength(value, arg) {
      const v = unwrapStoredFieldValue(value);
      return isEmptyValue(v) || typeof v !== "string" || v.length >= Number(arg) ? null : `Enter at least ${arg} characters`;
    },
    maxLength(value, arg) {
      const v = unwrapStoredFieldValue(value);
      return isEmptyValue(v) || typeof v !== "string" || v.length <= Number(arg) ? null : `Enter up to ${arg} characters`;
    },
    pattern(value, arg) {
      const v = unwrapStoredFieldValue(value);
      if (isEmptyValue(v) || typeof v !== "string" || typeof arg !== "string") return null;
      return RegexGuard.test(arg, v) ? null : "This does not match the expected format";
    },
  });

  function normalizeRules(rules) {
    if (!rules) return [];
    if (Array.isArray(rules)) {
      return rules.filter((r) => typeof r === "string").map((r) => {
        const idx = r.indexOf(":");
        if (idx === -1) return { type: r };
        const type = r.slice(0, idx), raw = r.slice(idx + 1);
        return { type, arg: NUMERIC_RULE_KEYS.has(type) && !Number.isNaN(Number(raw)) ? Number(raw) : raw };
      });
    }
    if (typeof rules === "object") {
      const out = [];
      for (const key of Object.keys(rules)) {
        if (isForbiddenKey(key)) continue;
        const val = rules[key];
        if (val === false || val === undefined || val === null) continue;
        out.push(val === true ? { type: key } : { type: key, arg: val });
      }
      return out;
    }
    return [];
  }

  function validateValue(value, rules) {
    for (const rule of normalizeRules(rules)) {
      if (!hasOwn(RULE_VALIDATORS, rule.type)) continue;
      const err = RULE_VALIDATORS[rule.type](value, rule.arg);
      if (err !== null) return err;
    }
    return null;
  }

  /* ---- state store & reactive Session (language.md 5, 6) ---- */
  function createSessionStore(defaults, persistedState) {
    const entries = new Map(), pristine = new Set();
    for (const key of Object.keys(defaults)) {
      if (isForbiddenKey(key)) continue;
      entries.set(key, cloneSafe(defaults[key]));
      pristine.add(key);
    }
    if (persistedState !== undefined && persistedState !== null) {
      validateStateObject(persistedState, "runtime");
      for (const key of Object.keys(persistedState)) {
        if (isForbiddenKey(key)) continue;
        pristine.delete(key);
        entries.set(key, cloneSafe(persistedState[key]));
      }
    }

    function snapshot() {
      const out = dict();
      for (const [k, v] of entries) out[k] = cloneSafe(v);
      return out;
    }

    function persistable() {
      const out = {};
      for (const [k, v] of entries) {
        if (k.startsWith("$")) {
          const defVal = hasOwn(defaults, k) ? defaults[k] : null;
          if (!deepEquals(v, defVal)) putPlain(out, k, toPlainData(v));
        } else {
          putPlain(out, k, toPlainData(v));
        }
      }
      return out;
    }

    function tryWriteBatch(updates) {
      const candidate = dict();
      for (const [k, v] of entries) candidate[k] = v;
      for (const u of updates) {
        if (isForbiddenKey(u.key)) failLimit("runtime", "size-limit", `The state key "${u.key}" is not allowed.`);
        candidate[u.key] = u.value;
      }
      validateStateObject(candidate, "runtime");
      for (const u of updates) {
        entries.set(u.key, cloneSafe(u.value));
        if (u.pristine) pristine.add(u.key); else pristine.delete(u.key);
      }
    }

    return {
      get: (k) => (isForbiddenKey(k) ? undefined : entries.get(k)),
      has: (k) => !isForbiddenKey(k) && entries.has(k),
      isPristine: (k) => pristine.has(k),
      snapshot,
      persistable,
      tryWriteBatch,
    };
  }

  function openResult(library, parseResult, persistedState, rawProgramText) {
    const lib = loadLibrary(library);
    const parserErrors = [...parseResult.meta.errors];
    if (
      typeof rawProgramText === "string" &&
      parseMessage(rawProgramText, false).content.trim().length > 0 &&
      parseResult.meta.statementCount === 0 &&
      parserErrors.length === 0
    ) {
      parserErrors.push(makeError("parser", "parse-failed", "Response could not be parsed as valid openui-lang", {
        hint: `Start the program with root = ${lib.root ?? "Root"}(...)`,
      }));
    }

    let store, initLimitError = null;
    try {
      store = createSessionStore(parseResult.stateDeclarations, persistedState);
    } catch (e) {
      if (!(e instanceof LimitFault)) throw e;
      initLimitError = e.error;
      store = createSessionStore(parseResult.stateDeclarations, null);
    }

    const queryMap = new Map(parseResult.queryStatements.map((q) => [q.statementId, q]));
    const mutationMap = new Map(parseResult.mutationStatements.map((m) => [m.statementId, m]));
    const mutationStates = new Map();
    for (const m of parseResult.mutationStatements) mutationStates.set(m.statementId, { status: "idle", data: null, error: null });

    const fieldErrors = new Map(), queryStack = new Set();
    let currentRoot = null, runtimeErrors = [], actionErrors = [];

    function makeEvalCtx(budget) {
      const ctx = {
        lib, budget, source: "runtime", statementId: undefined, component: undefined,
        getState: (name) => unwrapStoredFieldValue(store.get(name)),
        resolveRef(name, depth = 0) {
          if (queryMap.has(name)) {
            const q = queryMap.get(name);
            if (!q.defaultsAST) return null;
            if (queryStack.has(name)) throw new Error(`Circular query default reference "${name}"`);
            queryStack.add(name);
            try { return evaluateAST(q.defaultsAST, { ...ctx, extraScope: undefined }, false, depth + 1); } finally { queryStack.delete(name); }
          }
          if (mutationMap.has(name)) {
            const st = mutationStates.get(name) ?? { status: "idle", data: null, error: null };
            const o = dict(); o.status = st.status; o.data = st.data; o.error = st.error;
            return o;
          }
          return null;
        },
      };
      return ctx;
    }

    function refreshTree() {
      runtimeErrors = [];
      if (parseResult.fatalLimit || initLimitError) { currentRoot = null; return; }
      try {
        currentRoot = buildSessionTree(parseResult, makeEvalCtx({ steps: 0, nodes: 0 }), runtimeErrors);
      } catch (e) {
        currentRoot = null;
        runtimeErrors.push(e instanceof LimitFault ? e.error : makeError("runtime", "runtime-error", `Tree evaluation failed: ${e instanceof Error ? e.message : String(e)}`));
      }
    }

    refreshTree();

    const allErrors = () => (initLimitError ? [initLimitError, ...parserErrors, ...runtimeErrors, ...actionErrors] : [...parserErrors, ...runtimeErrors, ...actionErrors]);

    function getField(formName, fieldName) {
      if (isForbiddenKey(fieldName)) return undefined;
      if (!formName) return unwrapStoredFieldValue(store.get(fieldName));
      if (isForbiddenKey(formName)) return undefined;
      const formObj = store.get(formName);
      if (!formObj || typeof formObj !== "object" || Array.isArray(formObj)) return undefined;
      return unwrapStoredFieldValue(hasOwn(formObj, fieldName) ? formObj[fieldName] : undefined);
    }

    function getFormPayload(formName) {
      if (formName && !isForbiddenKey(formName)) {
        const raw = store.get(formName);
        if (raw && typeof raw === "object" && !Array.isArray(raw)) return putPlain({}, formName, toPlainData(raw));
      }
      return toPlainData(store.snapshot());
    }

    function findNodeById(statementId) {
      let found = null;
      function walk(v) {
        if (found || v === null || v === undefined || typeof v !== "object") return;
        if (Array.isArray(v)) { for (const item of v) walk(item); return; }
        if (isNode(v)) {
          if (v.statementId === statementId) { found = v; return; }
          for (const k of Object.keys(v.props)) walk(v.props[k]);
        }
      }
      walk(currentRoot);
      return found;
    }

    function validateFormFields(targetFormName) {
      const errorsForForm = {};
      let allValid = true;
      function walk(v) {
        if (v === null || v === undefined || typeof v !== "object") return;
        if (Array.isArray(v)) { for (const item of v) walk(item); return; }
        if (!isNode(v)) return;
        if (v.formName === targetFormName && hasOwn(lib.traits.fields, v.type)) {
          const trait = lib.traits.fields[v.type];
          const fieldName = v.props[trait.name], rules = v.props[trait.rules];
          if (typeof fieldName === "string" && fieldName.length > 0 && !isForbiddenKey(fieldName) && rules) {
            const valProp = v.props[trait.value];
            const currentVal = isBinding(valProp)
              ? store.get(valProp.name)
              : (getField(targetFormName, fieldName) ?? (trait.default ? v.props[trait.default] : undefined) ?? valProp ?? null);
            const err = validateValue(currentVal, rules), errKey = `${targetFormName}:${fieldName}`;
            if (err !== null) { fieldErrors.set(errKey, err); putPlain(errorsForForm, fieldName, err); allValid = false; }
            else fieldErrors.delete(errKey);
          }
        }
        for (const k of Object.keys(v.props)) walk(v.props[k]);
      }
      walk(currentRoot);
      return { valid: allValid, errors: errorsForForm };
    }

    const session = {
      get root() { return currentRoot; },
      get errors() { return allErrors(); },
      get unresolved() { return [...parseResult.meta.unresolved]; },
      get orphans() { return [...parseResult.meta.orphaned]; },
      get incomplete() { return parseResult.meta.incomplete; },
      defaults: Object.freeze(toPlainData(parseResult.stateDeclarations)),

      state: () => toPlainData(store.snapshot()),
      getState(name) { const v = store.get(name); return v === undefined ? undefined : toPlainData(v); },
      getField(formName, fieldName) { const v = getField(formName, fieldName); return v === undefined ? undefined : toPlainData(v); },
      getFieldError: (formName, fieldName) => fieldErrors.get(formName ? `${formName}:${fieldName}` : `:${fieldName}`) ?? null,
      persistableState: () => store.persistable(),

      setBinding(targetOrBinding, value) {
        let name, nextVal = value;
        try {
          if (isBinding(targetOrBinding)) {
            name = targetOrBinding.name;
            nextVal = evaluateAST(targetOrBinding.expr, { ...makeEvalCtx({ steps: 0, nodes: 0 }), extraScope: { $value: value } }, false, 0);
          } else if (typeof targetOrBinding === "string") {
            name = targetOrBinding.startsWith("$") ? targetOrBinding : `$${targetOrBinding}`;
          } else {
            return { ok: false, state: store.persistable(), error: makeError("runtime", "runtime-error", "Invalid binding target.") };
          }
          store.tryWriteBatch([{ key: name, value: nextVal, pristine: false }]);
          refreshTree();
          return { ok: true, state: store.persistable(), root: currentRoot, errors: allErrors(), error: null };
        } catch (e) {
          const err = e instanceof LimitFault ? e.error : makeError("runtime", "runtime-error", e instanceof Error ? e.message : String(e));
          return { ok: false, state: store.persistable(), root: currentRoot, errors: allErrors(), error: err };
        }
      },

      setField(formNameOrNode, fieldNameOrValue, value, componentType = "input") {
        if (isNode(formNameOrNode)) {
          const node = formNameOrNode;
          const trait = lib.traits.fields[node.type] ?? { name: "name", value: "value" };
          const valProp = node.props[trait.value];
          if (isBinding(valProp)) return session.setBinding(valProp, fieldNameOrValue);
          return session.setField(node.formName, asStr(node.props[trait.name]), fieldNameOrValue, value ?? node.type.toLowerCase());
        }
        const formName = formNameOrNode || undefined, fieldName = asStr(fieldNameOrValue);
        try {
          if (!fieldName || isForbiddenKey(fieldName) || (formName && isForbiddenKey(formName))) failLimit("runtime", "size-limit", "Invalid field or form name.");
          const wrapped = dict();
          wrapped.value = cloneSafe(value);
          wrapped.componentType = componentType;
          if (!formName) {
            store.tryWriteBatch([{ key: fieldName, value: wrapped, pristine: false }]);
          } else {
            const prev = store.get(formName), nextForm = dict();
            if (prev && typeof prev === "object" && !Array.isArray(prev)) {
              for (const k of Object.keys(prev)) if (!isForbiddenKey(k)) nextForm[k] = prev[k];
            }
            nextForm[fieldName] = wrapped;
            store.tryWriteBatch([{ key: formName, value: nextForm, pristine: false }]);
          }
          fieldErrors.delete(`${formName ?? ""}:${fieldName}`);
          refreshTree();
          return { ok: true, state: store.persistable(), root: currentRoot, errors: allErrors(), error: null };
        } catch (e) {
          const err = e instanceof LimitFault ? e.error : makeError("runtime", "runtime-error", e instanceof Error ? e.message : String(e));
          return { ok: false, state: store.persistable(), root: currentRoot, errors: allErrors(), error: err };
        }
      },

      trigger(nodeOrId, propName) {
        const node = typeof nodeOrId === "string" ? findNodeById(nodeOrId) : nodeOrId;
        if (!isNode(node)) {
          return { ok: false, valid: false, stateChanged: false, writes: {}, state: store.persistable(), events: [], errors: allErrors(), root: currentRoot };
        }

        const formName = node.formName || undefined;
        if (formName) {
          const check = validateFormFields(formName);
          if (!check.valid) {
            return {
              ok: false, valid: false, fieldErrors: check.errors, stateChanged: false,
              writes: {}, state: store.persistable(), events: [], errors: allErrors(), root: currentRoot,
            };
          }
        }

        const trait = lib.traits.actions[node.type] ?? { action: "action", label: "label", defaultToAssistant: node.type === "Button" };
        const action = node.props[propName || trait.action || "action"];
        const events = [], writes = {}, runErrors = [];
        let stateChanged = false, treeNeedsRefresh = false;

        if (isActionPlan(action)) {
          const budget = { steps: 0, nodes: 0 };
          for (const step of action.steps) {
            switch (step.type) {
              case ACTION_STEPS.Set: {
                try {
                  const val = evaluateAST(step.valueAST, { ...makeEvalCtx(budget), statementId: node.statementId, component: node.type }, false, 0);
                  store.tryWriteBatch([{ key: step.target, value: val, pristine: false }]);
                  putPlain(writes, step.target, toPlainData(val));
                  stateChanged = true; treeNeedsRefresh = true;
                } catch (e) {
                  runErrors.push(e instanceof LimitFault ? e.error : makeError("runtime", "runtime-error", e instanceof Error ? e.message : String(e), {
                    statementId: node.statementId, component: node.type,
                  }));
                }
                break;
              }
              case ACTION_STEPS.Reset: {
                const updates = step.targets.map((target) => ({
                  key: target,
                  value: hasOwn(parseResult.stateDeclarations, target) ? parseResult.stateDeclarations[target] : null,
                  pristine: true,
                }));
                try {
                  store.tryWriteBatch(updates);
                  for (const u of updates) putPlain(writes, u.key, toPlainData(u.value));
                  stateChanged = true; treeNeedsRefresh = true;
                } catch (e) { if (e instanceof LimitFault) runErrors.push(e.error); }
                break;
              }
              case ACTION_STEPS.Run: {
                const isMut = step.refType === "mutation";
                const info = isMut ? mutationMap.get(step.statementId) : queryMap.get(step.statementId);
                let toolName = "";
                if (info?.toolAST) { try { toolName = asStr(evaluateAST(info.toolAST, makeEvalCtx(budget), false, 0)); } catch { toolName = ""; } }
                const err = makeError(isMut ? "mutation" : "query", "tool-not-found", `${isMut ? "Mutation" : "Query"} tool "${toolName}" not found`, {
                  statementId: step.statementId, component: isMut ? "Mutation" : "Query", toolName, hint: "No tools are registered",
                });
                runErrors.push(err);
                if (isMut) {
                  mutationStates.set(step.statementId, { status: "error", data: null, error: err.message });
                  actionErrors = [...actionErrors, ...runErrors];
                  refreshTree();
                  return { ok: false, valid: true, stateChanged, writes, state: store.persistable(), events, errors: allErrors(), root: currentRoot };
                }
                break;
              }
              case ACTION_STEPS.ToAssistant: {
                const ev = {
                  type: "continue_conversation",
                  params: step.context !== undefined ? { context: toPlainData(step.context) } : {},
                  humanFriendlyMessage: step.message,
                  formState: getFormPayload(formName),
                };
                if (formName) ev.formName = formName;
                events.push(ev);
                break;
              }
              case ACTION_STEPS.OpenUrl: {
                const ev = { type: "open_url", params: { url: step.url }, humanFriendlyMessage: "", formState: getFormPayload(formName) };
                if (formName) ev.formName = formName;
                events.push(ev);
                break;
              }
              case "custom_action": {
                const ev = { type: step.name, params: toPlainData(step.params), humanFriendlyMessage: "", formState: getFormPayload(formName) };
                if (formName) ev.formName = formName;
                events.push(ev);
                break;
              }
            }
          }
        } else if ((action === null || action === undefined) && !propName && trait.defaultToAssistant) {
          const ev = {
            type: "continue_conversation",
            params: {},
            humanFriendlyMessage: asStr(node.props[trait.label || "label"]),
            formState: getFormPayload(formName),
          };
          if (formName) ev.formName = formName;
          events.push(ev);
        }

        if (runErrors.length > 0) actionErrors = [...actionErrors, ...runErrors];
        if (treeNeedsRefresh) refreshTree();

        return { ok: true, valid: true, stateChanged, writes, state: store.persistable(), events, errors: allErrors(), root: currentRoot };
      },

      summarize() {
        const budget = { steps: 0, nodes: 0 };
        const evalAstAtEnd = (astNode) => evaluateAST(astNode, makeEvalCtx(budget), false, 0);
        const errs = allErrors();
        return {
          root: summarizeTree(currentRoot, lib, evalAstAtEnd),
          errors: errs.map((e) => (e.statementId !== undefined ? { code: e.code, statementId: e.statementId } : { code: e.code })),
          errorObjects: errs.map((e) => toPlainData(e)),
          unresolved: [...parseResult.meta.unresolved],
          orphans: [...parseResult.meta.orphaned],
          incomplete: parseResult.meta.incomplete,
          state: toPlainData(parseResult.stateDeclarations),
        };
      },
    };

    return Object.freeze(session);
  }

  function openSession(library, program, persistedState) {
    const lib = loadLibrary(library);
    const raw = String(program ?? "");
    return openResult(lib, parseProgram(lib, raw), persistedState, raw);
  }

  /* ---- canonical tree summary for conformance fixtures (fixtures/1.0/README.md) ---- */
  function summarizeStep(step, lib, evalAst) {
    switch (step.type) {
      case ACTION_STEPS.ToAssistant:
        return { action: "ToAssistant", args: step.context == null ? [step.message] : [step.message, summarizeTree(step.context, lib, evalAst)] };
      case ACTION_STEPS.OpenUrl:
        return { action: "OpenUrl", args: [step.url] };
      case ACTION_STEPS.Set:
        return { action: "Set", args: [step.target, summarizeTree(evalAst(step.valueAST) ?? null, lib, evalAst)] };
      case ACTION_STEPS.Reset:
        return { action: "Reset", args: [...step.targets] };
      case ACTION_STEPS.Run:
        return { action: "Run", args: [step.statementId] };
      default: {
        const params = step.params ?? {};
        const keys = lib?.actionSchemas.get(step.name)?.paramKeys ?? Object.keys(params);
        return { action: step.name, args: keys.map((k) => summarizeTree(params[k] ?? null, lib, evalAst)) };
      }
    }
  }

  function summarizeTree(v, lib, evalAst) {
    if (v === null || v === undefined || typeof v !== "object") return v ?? null;
    if (Array.isArray(v)) return v.map((item) => summarizeTree(item, lib, evalAst));
    if (isNode(v)) {
      const props = {};
      for (const k of Object.keys(v.props)) {
        const s = summarizeTree(v.props[k], lib, evalAst);
        if (s !== null) putPlain(props, k, s);
      }
      return { type: v.type, props };
    }
    if (isActionPlan(v)) return { actions: v.steps.map((s) => summarizeStep(s, lib, evalAst)) };
    if (isBinding(v)) return { $binding: v.name };
    const out = {};
    for (const k of Object.keys(v)) if (!isForbiddenKey(k)) putPlain(out, k, summarizeTree(v[k], lib, evalAst));
    return out;
  }

  function summarizeAny(target, library) {
    if (target && typeof target.summarize === "function") return target.summarize();
    if (target && typeof target === "object" && hasOwn(target, "meta") && hasOwn(target, "stateDeclarations") && library) {
      return openResult(library, target).summarize();
    }
    return summarizeTree(target, library ? loadLibrary(library) : null, () => null);
  }

  return Object.freeze({
    limits: L, loadLibrary, validateLibrary, parse: parseProgram, stream: createStreamParser,
    merge: mergePrograms, tryMerge: tryMergePrograms, open: openSession, openResult,
    validate: validateValue, regexReason: (pattern) => RegexGuard.analyze(pattern).reason || null,
    parseMessage, summarize: summarizeAny, deepEquals, isNode, isBinding, isActionPlan,
  });
})();
