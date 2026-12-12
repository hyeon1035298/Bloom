// Live cards: the A2UI v1.0 core, the same rules as Bloom.Board.A2ui (C#) and held to the same vectors
// (Board/A2ui/Vectors, run by verify_viewer.mjs in Node): messages applied to surfaces all or nothing, JSON Pointers,
// bindings and functions, the formatString parser, the regex dialect with its safety check, catalog validation, the
// tree to draw with templates expanded, actions resolved, a user's write at a path, and every limit of A2uiLimits.
// The catalogs and the icon table come from Board/A2ui/Catalogs, put in by build_viewer.mjs as A2UI_DATA.
// Nothing here touches the page: 64-a2ui-dom.js draws what buildTree returns.
const A2ui = (() => {
  const L = Object.freeze({
    version: "1.0", maxComponents: 300, maxTreeDepth: 16, maxTemplateItems: 200, maxComponentsBytes: 256 * 1024,
    maxDataBytes: 64 * 1024, maxDataDepth: 32, maxStringLength: 8000, maxExpressionDepth: 16, maxListIndex: 10000,
    maxTemplateLength: 10000, maxTemplateParts: 1000, maxTemplateParseDepth: 100, maxRegexPatternLength: 256,
    maxRegexValueLength: 4096, maxRegexRepeat: 65535, maxTreeNodes: 2000,
    // a regex match that takes more steps than this counts as failed (the C# core's 50 ms match timeout)
    maxRegexSteps: 200000,
  });
  const BASIC_ID = "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json";
  const BOARD_ID = "urn:bloom:board:catalog:v1";

  /* ---- errors (A2uiError, A2uiErrorKind) ---- */
  const CODES = { Integrity: "INTEGRITY_ERROR", Recursion: "RECURSION_LIMIT_EXCEEDED", Catalog: "CATALOG_NOT_FOUND", Expression: "EXPRESSION_ERROR",
    Execution: "EXECUTION_ERROR", InvalidAction: "INVALID_ACTION", InvalidFunctionCall: "INVALID_FUNCTION_CALL" };
  const codeOf = (e) => CODES[e.kind] || "VALIDATION_FAILED";
  const mkErr = (kind, message, path, surfaceId, functionCallId) => ({ kind, message, surfaceId: surfaceId ?? null, path: path ?? null, functionCallId: functionCallId ?? null });
  function errorJson(e) {
    const o = { code: codeOf(e), message: e.message };
    if (e.functionCallId != null) o.functionCallId = e.functionCallId;
    else if (e.surfaceId != null) o.surfaceId = e.surfaceId;
    if (e.path != null) o.path = e.path;
    return o;
  }
  const errorMessage = (e) => ({ version: L.version, error: errorJson(e) });
  const at = (e, surfaceId, path) => ({ ...e, surfaceId: e.surfaceId ?? surfaceId ?? null, path: e.path ?? path ?? null });
  class Fault extends Error { constructor(error) { super(error.message); this.error = error; } }
  const fail = (kind, message, path) => { throw new Fault(mkErr(kind, message, path)); };
  const invalid = (message, path) => fail("Validation", message, path);

  /* ---- JSON (A2uiJson) ---- */
  const FORBIDDEN = new Set(["__proto__", "constructor", "prototype"]);
  const isForbiddenKey = (k) => FORBIDDEN.has(k);
  const has = (o, k) => o !== null && typeof o === "object" && Object.hasOwn(o, k);
  const get = (o, k) => (has(o, k) ? o[k] : undefined);
  const isObject = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
  /** Sets o[k]; a "__proto__" key from the wire becomes an own property, never the prototype. */
  function put(o, k, v) {
    if (k === "__proto__") Object.defineProperty(o, k, { value: v, writable: true, enumerable: true, configurable: true });
    else o[k] = v;
    return o;
  }
  function kindOf(v) {
    if (v === null || v === undefined) return "null";
    if (typeof v === "string") return "string";
    if (typeof v === "number") return "number";
    if (typeof v === "boolean") return v ? "true" : "false";
    return Array.isArray(v) ? "array" : "object";
  }
  const clone = (v) => (v === undefined ? undefined : v === null || typeof v !== "object" ? v : JSON.parse(JSON.stringify(v)));
  const asString = (v) => (typeof v === "string" ? v : null);
  const tryNumber = (v) => (typeof v === "number" ? v : null);
  const jsonText = (v) => (v === undefined || v === null ? "null" : JSON.stringify(v));
  const numberText = (n) => String(n);
  const number = (n) => (n === 0 ? 0 : n);
  function toText(v) {
    switch (kindOf(v)) {
      case "null": return "";
      case "string": return v;
      case "true": return "true";
      case "false": return "false";
      case "number": return numberText(v);
      default: return jsonText(v);
    }
  }
  function deepEquals(a, b) {
    const ka = kindOf(a), kb = kindOf(b);
    if (ka !== kb) return false;
    switch (ka) {
      case "null": case "true": case "false": return true;
      case "number": case "string": return a === b;
      case "array":
        if (a.length !== b.length) return false;
        for (let i = 0; i < a.length; i++) if (!deepEquals(a[i], b[i])) return false;
        return true;
      default: {
        const ka2 = Object.keys(a), kb2 = Object.keys(b);
        if (ka2.length !== kb2.length) return false;
        for (const k of ka2) if (!has(b, k) || !deepEquals(a[k], b[k])) return false;
        return true;
      }
    }
  }
  const encoder = new TextEncoder();
  const utf8Size = (v) => encoder.encode(jsonText(v)).length;
  function checkData(data, path) {
    if (kindOf(data) !== "object") fail("Data", "The data model must be a JSON object.", path);
    const size = utf8Size(data);
    if (size > L.maxDataBytes) fail("Data", `The data model is ${size} bytes; the limit is ${L.maxDataBytes}.`, path);
    checkTree(data, 0, L.maxDataDepth, "Data", path ?? "");
  }
  function checkComponents(list, path) {
    if (list.length > L.maxComponents) invalid(`A surface may hold ${L.maxComponents} components; this one has ${list.length}.`, path);
    const size = utf8Size(list);
    if (size > L.maxComponentsBytes) invalid(`The component list is ${size} bytes; the limit is ${L.maxComponentsBytes}.`, path);
    checkTree(list, 0, L.maxDataDepth + 1, "Recursion", path);
  }
  function checkTree(node, depth, maxDepth, depthKind, path) {
    const k = kindOf(node);
    if (k === "string") { if (node.length > L.maxStringLength) fail("Data", `A string is longer than ${L.maxStringLength} characters.`, path); return; }
    if (k === "array") {
      if (depth >= maxDepth) fail(depthKind, `Global recursion limit exceeded: nesting deeper than ${maxDepth}.`, path);
      node.forEach((v, i) => checkTree(v, depth + 1, maxDepth, depthKind, path + "/" + i));
    } else if (k === "object") {
      if (depth >= maxDepth) fail(depthKind, `Global recursion limit exceeded: nesting deeper than ${maxDepth}.`, path);
      for (const key of Object.keys(node)) {
        const p = path + "/" + Pointer.escape(key);
        if (isForbiddenKey(key)) fail("Data", `The key '${key}' is not allowed.`, p);
        if (key.length > L.maxStringLength) fail("Data", "A key is too long.", p);
        checkTree(node[key], depth + 1, maxDepth, depthKind, p);
      }
    }
  }

  /* ---- identifiers (A2uiNames): UAX #31 default identifiers ---- */
  const ID_START = "\\p{Lu}\\p{Ll}\\p{Lt}\\p{Lm}\\p{Lo}\\p{Nl}_\\u1885\\u1886\\u2118\\u212E\\u309B\\u309C";
  const ID_CONT = ID_START + "\\p{Mn}\\p{Mc}\\p{Nd}\\p{Pc}\\u00B7\\u0387\\u1369-\\u1371\\u19DA\\u200C\\u200D\\u30FB\\uFF65";
  const RX_IDENT = new RegExp(`^[${ID_START}][${ID_CONT}]*$`, "u"), RX_START = new RegExp(`^[${ID_START}]$`, "u"), RX_CONT = new RegExp(`^[${ID_CONT}]$`, "u");
  const isIdentifier = (s) => typeof s === "string" && s.length > 0 && RX_IDENT.test(s);
  const charAt = (text, i) => { const c = text.codePointAt(i); return c === undefined ? "" : String.fromCodePoint(c); };
  const isStartAt = (text, i) => i < text.length && RX_START.test(charAt(text, i));
  const isContinueAt = (text, i) => i < text.length && RX_CONT.test(charAt(text, i));

  /* ---- JSON Pointer (A2uiPointer) ---- */
  const Pointer = {
    escape: (k) => k.replace(/~/g, "~0").replace(/\//g, "~1"),
    unescape: (s) => (s.includes("~") ? s.replace(/~([01])/g, (_, d) => (d === "0" ? "~" : "/")) : s),
    parse(path) {
      const out = [];
      for (const raw of path.split("/")) {
        if (!raw) continue;
        const seg = Pointer.unescape(raw);
        if (isForbiddenKey(seg)) fail("Data", `Forbidden path segment '${seg}' in '${path}'.`);
        out.push(seg);
      }
      return out;
    },
    normalize(path) { const segs = Pointer.parse(path); return segs.length ? segs.map((s) => "/" + Pointer.escape(s)).join("") : "/"; },
    resolve(base, path) {
      if (path.startsWith("/")) return path;
      const root = base ? base.replace(/\/+$/, "") : "";
      if (path === "" || path === ".") return root || "/";
      return root + "/" + path;
    },
    index(seg) {
      if (!seg || seg.length > 18 || (seg.length > 1 && seg[0] === "0") || !/^[0-9]+$/.test(seg)) return -1;
      return Number(seg);
    },
    get(root, path) {
      let node = root;
      for (const seg of typeof path === "string" ? Pointer.parse(path) : path) {
        const k = kindOf(node);
        if (k === "object") node = get(node, seg);
        else if (k === "array") { const i = Pointer.index(seg); node = i >= 0 && i < node.length ? node[i] : undefined; }
        else return undefined;
        if (node === null || node === undefined) return undefined;
      }
      return node;
    },
    /** Writes `value` at the path (null or undefined removes it) and returns the root, a new one when it was replaced. */
    set(root, path, value) {
      const segs = Pointer.parse(path);
      if (value === undefined) value = null;
      if (!segs.length) return value ?? {};
      if (value === null && Pointer.get(root, segs) === undefined && !hasKey(root, segs)) return root;
      if (root === null || root === undefined) root = container(segs[0]);
      const rk = kindOf(root);
      if (rk !== "object" && rk !== "array") fail("Data", `Cannot set path '${path}': the root is a primitive value.`);
      let node = root;
      for (let i = 0; i < segs.length; i++) {
        const seg = segs[i], last = i === segs.length - 1;
        if (Array.isArray(node)) {
          const idx = Pointer.index(seg);
          if (idx < 0) fail("Data", `Cannot use non-numeric segment '${seg}' on an array in '${path}'.`);
          if (idx > L.maxListIndex) fail("Data", `Cannot set path '${path}': list index ${idx} is past the limit of ${L.maxListIndex}.`);
          if (last) {
            if (value === null) { if (idx < node.length) node[idx] = null; return root; }
            while (node.length <= idx) node.push(null);
            node[idx] = value;
            return root;
          }
          while (node.length <= idx) node.push(null);
          const list = node;
          node = step(list[idx], segs[i + 1], path, seg, (n) => { list[idx] = n; });
        } else {
          if (last) {
            if (value === null) delete node[seg]; else put(node, seg, value);
            return root;
          }
          const obj = node;
          node = step(get(obj, seg), segs[i + 1], path, seg, (n) => put(obj, seg, n));
        }
      }
      return root;
    },
  };
  function step(child, next, path, seg, store) {
    const k = kindOf(child);
    if (k === "object" || k === "array") return child;
    if (k === "null") { const made = container(next); store(made); return made; }
    return fail("Data", `Cannot set path '${path}': segment '${seg}' is a primitive value.`);
  }
  const container = (next) => (Pointer.index(next) >= 0 ? [] : {});
  function hasKey(root, segs) {
    const parent = Pointer.get(root, segs.slice(0, -1));
    return isObject(parent) && has(parent, segs[segs.length - 1]);
  }

  /* ---- URLs (A2uiUrls) ---- */
  const Urls = {
    media(url) {
      const c = cleanUrl(url);
      if (c === null) return null;
      const sch = scheme(c);
      if (sch === null) return /^[/\\][/\\]/.test(c) ? null : c;
      if (sch === "http" || sch === "https") return hasHost(c, sch) ? c : null;
      return sch === "data" ? c : null;
    },
    link(url) {
      const c = cleanUrl(url);
      if (c === null) return null;
      const sch = scheme(c);
      if (!((sch === "http" || sch === "https") && hasHost(c, sch))) return null;
      try { new URL(c); return c; } catch { return null; }
    },
  };
  function cleanUrl(url) {
    if (typeof url !== "string") return null;
    const t = url.replace(/[\t\r\n]/g, "").trim();
    return t || null;
  }
  function scheme(url) {
    const colon = url.indexOf(":");
    if (colon <= 0) return null;
    const s = url.slice(0, colon);
    if (!/^[A-Za-z][A-Za-z0-9+.-]*$/.test(s)) return null;
    const stop = url.search(/[/?#\\]/);
    if (stop >= 0 && stop < colon) return null;
    return s.toLowerCase();
  }
  function hasHost(url, sch) {
    const rest = url.slice(sch.length + 1);
    if (!rest.startsWith("//")) return false;
    let auth = rest.slice(2);
    const end = auth.search(/[/?#\\]/);
    if (end >= 0) auth = auth.slice(0, end);
    const host = auth.slice(auth.lastIndexOf("@") + 1);
    return host.length > 0 && host[0] !== ":";
  }

  /* ---- catalogs (A2uiCatalog, A2uiCatalogSet) ---- */
  const TOP_KEYS = new Set(["$schema", "$id", "protocolVersion", "title", "description", "catalogId", "instructions", "metadata", "components", "functions", "$defs"]);
  const COMMON_TYPES = new Set(["ComponentId", "Child", "ChildList", "DynamicString", "DynamicNumber", "DynamicBoolean", "DynamicStringList", "DynamicValue",
    "AccessibilityAttributes", "CheckRule", "Checkable", "Action", "DataBinding", "FunctionCall"]);
  const COMMON = "common_types.json#/$defs/";
  class Catalog {
    static load(json) {
      const err = (m) => fail("Catalog", m);
      for (const k of Object.keys(json)) if (!TOP_KEYS.has(k)) err(`A catalog may not have the top-level key '${k}'.`);
      const id = asString(get(json, "catalogId")) ?? asString(get(json, "$id"));
      if (!id) err("A catalog needs a catalogId.");
      const c = new Catalog();
      c.id = id; c.protocolVersion = asString(get(json, "protocolVersion")) ?? "0.9"; c.json = json;
      c.components = new Map(); c.functions = new Map();
      const comps = get(json, "components");
      if (isObject(comps)) for (const [name, schema] of Object.entries(comps)) {
        if (!isIdentifier(name) || name === "Surface") err(`'${name}' is not a valid component name in catalog '${id}'.`);
        if (!isObject(schema)) err(`Component '${name}' in catalog '${id}' needs a schema object.`);
        c.components.set(name, schema);
      }
      const fns = get(json, "functions");
      if (isObject(fns)) for (const [name, schema] of Object.entries(fns)) {
        if (!isIdentifier(name)) err(`'${name}' is not a valid function name in catalog '${id}'.`);
        if (!isObject(schema)) err(`Function '${name}' in catalog '${id}' needs a schema object.`);
        const args = get(get(schema, "properties"), "args");
        const callers = asString(get(schema, "allowedCallers")) ?? "rendererOnly";
        c.functions.set(name, { name, returnType: asString(get(schema, "returnType")) ?? "any", allowedCallers: callers, rendererMayCall: callers !== "agentOnly",
          requiresUserActivation: get(schema, "requiresUserActivation") === true, args: isObject(args) ? args : null });
      }
      c.checkRefs(json);
      return c;
    }
    checkRefs(node) {
      if (Array.isArray(node)) { for (const x of node) this.checkRefs(x); return; }
      if (!isObject(node)) return;
      for (const [k, v] of Object.entries(node)) {
        if (k !== "$ref") { this.checkRefs(v); continue; }
        if (typeof v !== "string") fail("Catalog", `A $ref in catalog '${this.id}' is not a string.`);
        if (v.startsWith(COMMON)) { if (!COMMON_TYPES.has(v.slice(COMMON.length))) fail("Catalog", `Catalog '${this.id}' points at '${v}', which is not a common type a catalog may use.`); }
        else if (!v.startsWith("#") || this.resolve(v) === null) fail("Catalog", `Catalog '${this.id}' points at '${v}', which is outside the catalog or missing. Remote references are not fetched.`);
      }
    }
    resolve(target) {
      if (!target.startsWith("#")) return null;
      let node = this.json;
      for (const seg of target.slice(1).split("/").filter(Boolean)) {
        node = get(node, seg.replace(/~1/g, "/").replace(/~0/g, "~"));
        if (!isObject(node)) return node === undefined || node === null ? null : isObject(node) ? node : null;
      }
      return isObject(node) ? node : null;
    }
  }
  class CatalogSet {
    constructor() { this.byId = new Map(); }
    /** The basic catalog and the board catalog. */
    static builtIn() { return new CatalogSet().add(Catalog.load(clone(A2UI_DATA.basic))).add(Catalog.load(clone(A2UI_DATA.board))); }
    add(catalog, id) { this.byId.set(id ?? catalog.id, catalog); return this; }
    find(id) { return id == null ? null : this.byId.get(id) || null; }
  }

  /* ---- schema checks (A2uiSchema) ---- */
  const INDEX_FN = "@index";
  const nameOf = (path) => { const last = path.slice(path.lastIndexOf("/") + 1); return last ? "'" + last.replace(/~1/g, "/").replace(/~0/g, "~") + "'" : "The value"; };
  const isReservedKey = (k) => k.startsWith("@") && (k.length === 1 || k[1] !== "@");
  function propertySchema(schema, key, catalog, depth = 0) {
    if (depth > 8) return null;
    const found = get(get(schema, "properties"), key);
    if (isObject(found)) return found;
    const ref = asString(get(schema, "$ref"));
    if (ref !== null) { const r = catalog.resolve(ref); const via = r && propertySchema(r, key, catalog, depth + 1); if (via) return via; }
    const all = get(schema, "allOf");
    if (Array.isArray(all)) for (const b of all) if (isObject(b)) { const x = propertySchema(b, key, catalog, depth + 1); if (x) return x; }
    return null;
  }
  function commonKind(schema, catalog, depth = 0) {
    if (!isObject(schema) || depth > 8) return null;
    const ref = asString(get(schema, "$ref"));
    if (ref !== null) return ref.startsWith(COMMON) ? ref.slice(COMMON.length) : commonKind(catalog.resolve(ref), catalog, depth + 1);
    const all = get(schema, "allOf");
    if (Array.isArray(all)) for (const b of all) if (isObject(b)) { const k = commonKind(b, catalog, depth + 1); if (k) return k; }
    return null;
  }
  function checkReservedKeys(value, path) {
    if (Array.isArray(value)) { value.forEach((v, i) => checkReservedKeys(v, path + "/" + i)); return; }
    if (!isObject(value)) return;
    if (has(value, "@path")) { if (Object.keys(value).length !== 1) invalid("A data binding holds only \"@path\".", path); return; }
    if (has(value, "@call")) {
      for (const k of Object.keys(value)) if (k !== "@call" && k !== "catalogId" && k !== "args") invalid(`A function call may not have the key '${k}'.`, path + "/" + Pointer.escape(k));
      const args = get(value, "args");
      if (isObject(args)) for (const [k, a] of Object.entries(args)) checkReservedKeys(a, path + "/args/" + Pointer.escape(k));
      return;
    }
    for (const [k, child] of Object.entries(value)) {
      const p = path + "/" + Pointer.escape(k);
      if (isReservedKey(k)) invalid(`The key '${k}' is reserved; write '@${k}' for a literal key.`, p);
      checkReservedKeys(child, p);
    }
  }
  class Schema {
    constructor(catalogs, surfaceCatalog, strict) { this.catalogs = catalogs; this.surfaceCatalog = surfaceCatalog; this.strict = strict; this.componentPath = null; }
    checkComponent(props, schema, catalog, path) {
      this.componentPath = path;
      this.check(props, schema, catalog, path);
      for (const [k, v] of Object.entries(props)) this.checkCalls(v, path + "/" + Pointer.escape(k));
    }
    checkCalls(value, path) {
      if (Array.isArray(value)) { value.forEach((v, i) => this.checkCalls(v, path + "/" + i)); return; }
      if (!isObject(value)) return;
      if (has(value, "@call")) this.checkCall(value, path);
      for (const [k, c] of Object.entries(value)) this.checkCalls(c, path + "/" + Pointer.escape(k));
    }
    check(value, schema, catalog, path) {
      if (schema === undefined || schema === null) return;
      if (schema === false) invalid("No value is allowed here.", path);
      if (!isObject(schema)) return;
      const ref = asString(get(schema, "$ref"));
      if (ref !== null) { if (ref.startsWith(COMMON)) this.checkCommon(value, ref.slice(COMMON.length), path); else this.check(value, catalog.resolve(ref), catalog, path); }
      const all = get(schema, "allOf"), any = get(schema, "anyOf"), one = get(schema, "oneOf");
      if (Array.isArray(all)) for (const b of all) this.check(value, b, catalog, path);
      if (Array.isArray(any)) this.checkAny(value, any, catalog, path);
      if (Array.isArray(one)) this.checkAny(value, one, catalog, path);
      if (has(schema, "const") && !deepEquals(value, schema.const)) invalid(`${nameOf(path)} must be ${jsonText(schema.const)}.`, path);
      const en = get(schema, "enum");
      if (Array.isArray(en) && !en.some((o) => deepEquals(o, value))) invalid(`${nameOf(path)} must be one of ${jsonText(en)}.`, path);
      const type = get(schema, "type");
      if (type !== undefined && type !== null) checkType(value, type, path);
      const k = kindOf(value);
      if (k === "number") {
        const min = tryNumber(get(schema, "minimum")), max = tryNumber(get(schema, "maximum"));
        if (min !== null && value < min) invalid(`${nameOf(path)} must be at least ${numberText(min)}.`, path);
        if (max !== null && value > max) invalid(`${nameOf(path)} must be at most ${numberText(max)}.`, path);
      } else if (k === "array") {
        const min = tryNumber(get(schema, "minItems")), max = tryNumber(get(schema, "maxItems"));
        if (min !== null && value.length < min) invalid(`${nameOf(path)} needs at least ${numberText(min)} items.`, path);
        if (max !== null && value.length > max) invalid(`${nameOf(path)} may hold at most ${numberText(max)} items.`, path);
        const items = get(schema, "items");
        if (isObject(items)) value.forEach((v, i) => this.check(v, items, catalog, path + "/" + i));
      } else if (k === "object") this.checkObject(value, schema, catalog, path);
    }
    checkAny(value, branches, catalog, path) {
      let best = null;
      for (const b of branches) {
        try { this.check(value, b, catalog, path); return; } catch (e) {
          if (!(e instanceof Fault) || e.error.kind === "Catalog") throw e;
          // the failure that got deepest into the value names the real problem (a bad argument of a call)
          if (!best || (e.error.path || "").length > (best.error.path || "").length) best = e;
        }
      }
      if (best && (best.error.path || "").length > path.length) throw best;
      invalid(`${nameOf(path)} matches none of the allowed forms.`, path);
    }
    checkObject(value, schema, catalog, path) {
      const props = get(schema, "properties"), req = get(schema, "required");
      if (Array.isArray(req)) for (const n of req) { const key = asString(n) ?? ""; if (!has(value, key)) invalid(`Missing required property '${key}'.`, path); }
      if (isObject(props)) for (const [key, child] of Object.entries(value)) { const ps = get(props, key); if (ps !== undefined && ps !== null) this.check(child, ps, catalog, path + "/" + Pointer.escape(key)); }
      const additional = get(schema, "additionalProperties");
      const closed = get(schema, "unevaluatedProperties") === false || additional === false;
      if (!closed && !isObject(additional)) return;
      const declared = new Set();
      declaredNames(schema, catalog, declared, 0);
      // a component's own envelope keys never count against a closed component schema
      if (path === this.componentPath) declared.add("component");
      for (const [key, child] of Object.entries(value)) {
        if (declared.has(key)) continue;
        const p = path + "/" + Pointer.escape(key);
        if (closed) invalid(`Unknown property '${key}'.`, p);
        this.check(child, additional, catalog, p);
      }
    }
    checkCommon(value, type, path) {
      const k = kindOf(value);
      switch (type) {
        case "ComponentId": case "Child": if (k !== "string") invalid("Expected a component id.", path); return;
        case "ChildList": checkChildList(value, path); return;
        case "DataBinding": if (!isObject(value) || asString(get(value, "@path")) === null) invalid("Expected a data binding {\"@path\": ...}.", path); return;
        case "FunctionCall": this.checkCall(value, path); return;
        case "Checkable": if (isObject(value) && has(value, "@checks")) this.checkRules(value["@checks"], path + "/@checks"); return;
        case "CheckRule": this.checkRule(value, path); return;
        case "Action": this.checkAction(value, path); return;
        case "AccessibilityAttributes": this.checkAccessibility(value, path); return;
      }
      if (isObject(value) && has(value, "@path")) { if (asString(value["@path"]) === null) invalid("A data binding's \"@path\" must be a string.", path); return; }
      if (isObject(value) && has(value, "@call")) { this.checkCall(value, path); return; }
      const ok = type === "DynamicString" ? k === "string" : type === "DynamicNumber" ? k === "number" : type === "DynamicBoolean" ? k === "true" || k === "false"
        : type === "DynamicStringList" ? Array.isArray(value) && value.every((i) => typeof i === "string") : true;
      if (!ok) invalid(`${nameOf(path)} must be a ${type.slice(7).toLowerCase()} value, a data binding or a function call.`, path);
    }
    checkRules(rules, path) {
      if (!Array.isArray(rules)) invalid("\"@checks\" must be a list of check rules.", path);
      rules.forEach((r, i) => this.checkRule(r, path + "/" + i));
    }
    checkRule(value, path) {
      if (!isObject(value) || !has(value, "condition")) invalid("A check rule needs a condition.", path);
      for (const [k, c] of Object.entries(value)) {
        const p = path + "/" + Pointer.escape(k);
        if (k === "condition") this.checkCommon(c, "DynamicValue", p);
        else if (k === "message") this.checkCommon(c, "DynamicString", p);
        else invalid(`A check rule may not have the key '${k}'.`, p);
      }
    }
    checkAccessibility(value, path) {
      if (!isObject(value)) invalid("\"@accessibility\" must be an object.", path);
      for (const [k, c] of Object.entries(value)) {
        const p = path + "/" + Pointer.escape(k);
        if (k === "label" || k === "description") this.checkCommon(c, "DynamicString", p);
        else if (k === "hidden") this.checkCommon(c, "DynamicBoolean", p);
        else if (k === "live") { if (!["off", "polite", "assertive"].includes(c)) invalid("\"live\" must be off, polite or assertive.", p); }
        else invalid(`Unknown accessibility attribute '${k}'.`, p);
      }
    }
    checkAction(value, path) {
      if (!isObject(value) || Object.keys(value).length !== 1 || !(has(value, "event") || has(value, "functionCall"))) invalid("An action holds exactly one of \"event\" or \"functionCall\".", path);
      if (has(value, "functionCall") && value.functionCall !== null) { this.checkCall(value.functionCall, path + "/functionCall"); return; }
      const ev = get(value, "event");
      if (!isObject(ev)) invalid("An event action must be an object.", path + "/event");
      for (const [k, c] of Object.entries(ev)) {
        const p = path + "/event/" + Pointer.escape(k);
        if (k === "name") { if (typeof c !== "string" || !c) invalid("An event needs a name.", p); }
        else if (k === "userMessage") this.checkCommon(c, "DynamicString", p);
        else if (k === "context") {
          if (!isObject(c)) invalid("An event's context must be an object.", p);
          for (const [n, item] of Object.entries(c)) this.checkCommon(item, "DynamicValue", p + "/" + Pointer.escape(n));
        } else invalid(`An event may not have the key '${k}'.`, p);
      }
      if (!has(ev, "name")) invalid("An event needs a name.", path + "/event");
    }
    checkCall(value, path) {
      if (!isObject(value)) invalid("Expected a function call {\"@call\": ...}.", path);
      const name = get(value, "@call");
      if (typeof name !== "string") invalid("\"@call\" must be a string.", path + "/@call");
      const args = get(value, "args");
      if (args !== undefined && args !== null && !isObject(args)) invalid("A function call's args must be an object.", path + "/args");
      if (name.startsWith("@")) {
        if (name !== INDEX_FN) invalid(`Unrecognized system function '${name}'.`, path + "/@call");
        if (isObject(args)) for (const [k, a] of Object.entries(args)) {
          if (k !== "offset") invalid(`Unknown property '${k}' for '${INDEX_FN}'.`, path + "/args/" + Pointer.escape(k));
          this.checkCommon(a, "DynamicNumber", path + "/args/offset");
        }
        return;
      }
      if (!isIdentifier(name)) invalid(`Function name '${name}' is not a valid UAX #31 identifier.`, path + "/@call");
      const catalog = this.catalogFor(value, name, path), info = catalog.functions.get(name);
      if (!info) { if (!this.strict) return; invalid(`Unrecognized function '${name}' in catalog '${catalog.id}'.`, path + "/@call"); }
      if (info.args === null) return;
      if (args === undefined || args === null) {
        const req = get(get(get(catalog.json, "functions"), name), "required");
        if (Array.isArray(req) && req.includes("args")) invalid(`Function '${name}' needs args.`, path);
        return;
      }
      this.check(args, info.args, catalog, path + "/args");
    }
    catalogFor(call, name, path) {
      if (has(call, "catalogId")) {
        const id = asString(call.catalogId);
        if (id === null) invalid("A function call's catalogId must be a string.", path + "/catalogId");
        const named = this.catalogs.find(id);
        if (!named) fail("Catalog", `Catalog not found: ${id}`, path + "/catalogId");
        if (named.protocolVersion !== L.version) fail("Catalog", `Catalog '${id}' is for protocol version ${named.protocolVersion}, not ${L.version}.`, path + "/catalogId");
        return named;
      }
      return this.surfaceCatalog || fail("Catalog", `Function call '${name}' cannot be resolved: the surface has no default catalogId and the call names none.`, path);
    }
  }
  function checkType(value, type, path) {
    const names = Array.isArray(type) ? type.map((t) => asString(t) ?? "") : [asString(type) ?? ""];
    const k = kindOf(value);
    for (const n of names) {
      const ok = n === "string" ? k === "string" : n === "number" ? k === "number" : n === "integer" ? k === "number" && value === Math.floor(value)
        : n === "boolean" ? k === "true" || k === "false" : n === "object" ? k === "object" : n === "array" ? k === "array" : n === "null" ? k === "null" : true;
      if (ok) return;
    }
    invalid(`${nameOf(path)} must be of type ${names.join(" or ")}.`, path);
  }
  function declaredNames(schema, catalog, names, depth) {
    if (depth > 8) return;
    const props = get(schema, "properties");
    if (isObject(props)) for (const k of Object.keys(props)) names.add(k);
    const ref = asString(get(schema, "$ref"));
    if (ref !== null) { if (ref === COMMON + "Checkable") names.add("@checks"); else { const r = catalog.resolve(ref); if (r) declaredNames(r, catalog, names, depth + 1); } }
    const all = get(schema, "allOf");
    if (Array.isArray(all)) for (const b of all) if (isObject(b)) declaredNames(b, catalog, names, depth + 1);
  }
  function checkChildList(value, path) {
    if (Array.isArray(value)) { value.forEach((v, i) => { if (typeof v !== "string") invalid("Expected a component id.", path + "/" + i); }); return; }
    if (isObject(value) && typeof get(value, "componentId") === "string" && typeof get(value, "path") === "string") {
      for (const k of Object.keys(value)) if (k !== "componentId" && k !== "path") invalid(`A child template may not have the key '${k}'.`, path + "/" + Pointer.escape(k));
      return;
    }
    invalid("Expected a list of component ids or a template {\"componentId\", \"path\"}.", path);
  }

  /* ---- component and topology checks (A2uiValidator) ---- */
  const ENVELOPE_KEYS = new Set(["@catalogId", "@accessibility", "@metadata", "@checks"]);
  function checkComponent(node, catalogs, surfaceCatalog, strict, path) {
    if (!isObject(node)) invalid("A component must be an object.", path);
    const id = asString(get(node, "id"));
    if (id === null) invalid("A component needs a string id.", path + "/id");
    if (!isIdentifier(id)) invalid(`Component id '${id}' is not a valid UAX #31 identifier.`, path + "/id");
    const type = asString(get(node, "component"));
    if (type === null) invalid(`Component '${id}' needs a string "component" type.`, path + "/component");
    for (const k of Object.keys(node)) if (isReservedKey(k) && !ENVELOPE_KEYS.has(k)) invalid(`Component '${id}' has the unknown reserved key '${k}'.`, path + "/" + Pointer.escape(k));
    const catalog = catalogOf(node, id, catalogs, surfaceCatalog, path), schema = catalog.components.get(type);
    if (!schema) invalid(`Unknown component '${type}' in catalog '${catalog.id}'.`, path + "/component");
    const checker = new Schema(catalogs, surfaceCatalog, strict);
    if (has(node, "@metadata")) checkMetadata(node["@metadata"], path + "/@metadata");
    if (has(node, "@accessibility")) checker.checkCommon(node["@accessibility"], "AccessibilityAttributes", path + "/@accessibility");
    checker.checkCommon(node, "Checkable", path);
    const props = {};
    for (const [k, v] of Object.entries(node)) {
      if (k === "id" || ENVELOPE_KEYS.has(k)) continue;
      checkReservedKeys(v, path + "/" + Pointer.escape(k));
      put(props, k, clone(v));
    }
    if (has(node, "@checks")) props["@checks"] = clone(node["@checks"]);
    checker.checkComponent(props, schema, catalog, path);
  }
  function catalogOf(component, id, catalogs, surfaceCatalog, path) {
    if (has(component, "@catalogId")) {
      const cid = asString(component["@catalogId"]);
      if (cid === null) invalid(`Component '${id}' has a @catalogId that is not a string.`, path + "/@catalogId");
      const named = catalogs.find(cid);
      if (!named) fail("Catalog", `Catalog not found: ${cid}`, path + "/@catalogId");
      if (named.protocolVersion !== L.version) fail("Catalog", `Catalog '${cid}' is for protocol version ${named.protocolVersion}, not ${L.version}.`, path + "/@catalogId");
      return named;
    }
    return surfaceCatalog || fail("Catalog", `Component '${id}' cannot be resolved: the surface has no default catalogId and the component names none.`, path);
  }
  function checkMetadata(metadata, path) {
    if (!isObject(metadata)) invalid("Metadata must be an object.", path);
    for (const [k, v] of Object.entries(metadata)) {
      if (k !== "extensions") invalid(`Metadata holds only "extensions", not '${k}'.`, path + "/" + Pointer.escape(k));
      if (!isObject(v)) invalid("Metadata extensions must be an object.", path + "/extensions");
      for (const n of Object.keys(v)) if (!isIdentifier(n)) invalid(`Extension key '${n}' is not a valid UAX #31 identifier.`, path + "/extensions/" + Pointer.escape(n));
    }
  }
  function checkTopology(components, catalogs, surfaceCatalog, strict, pathOf) {
    if (!components.length) return;
    const refs = new Map();
    for (const c of components) {
      const id = asString(get(c, "id")) ?? "", list = [], type = asString(get(c, "component")) ?? "";
      const catalog = has(c, "@catalogId") ? catalogs.find(asString(c["@catalogId"])) : surfaceCatalog;
      const schema = catalog && catalog.components.get(type);
      if (schema) for (const [k, v] of Object.entries(c)) collectRefs(v, propertySchema(schema, k, catalog), catalog, list);
      refs.set(id, list);
    }
    for (const id of refs.keys()) {
      const at2 = cycle(id, refs, new Set(), new Set());
      if (at2 !== null) fail("Recursion", `Circular reference: component '${at2}' contains itself.`, pathOf(at2));
    }
    if (!strict) return;
    if (!refs.has("root")) invalid("The surface has no component with id 'root'.", pathOf(asString(get(components[0], "id")) ?? ""));
    for (const [id, children] of refs) for (const child of children) if (!refs.has(child)) invalid(`Component '${id}' refers to '${child}', which does not exist.`, pathOf(id));
    const reached = new Set(), stack = ["root"];
    while (stack.length) {
      const id = stack.pop();
      if (reached.has(id)) continue;
      reached.add(id);
      for (const child of refs.get(id) || []) stack.push(child);
    }
    for (const c of components) { const id = asString(get(c, "id")) ?? ""; if (!reached.has(id)) invalid(`Component '${id}' is not reachable from 'root' (an orphan).`, pathOf(id)); }
  }
  function cycle(id, refs, path, done) {
    if (done.has(id)) return null;
    if (path.has(id)) return id;
    path.add(id);
    for (const child of refs.get(id) || []) { const found = cycle(child, refs, path, done); if (found !== null) return found; }
    path.delete(id);
    done.add(id);
    return null;
  }
  function collectRefs(value, schema, catalog, refs) {
    const kind = commonKind(schema, catalog);
    if (kind === "Child") { if (typeof value === "string") refs.push(value); return; }
    if (kind === "ChildList") {
      if (Array.isArray(value)) { for (const v of value) if (typeof v === "string") refs.push(v); }
      else if (typeof get(value, "componentId") === "string") refs.push(value.componentId);
      return;
    }
    const items = get(schema, "items"), props = get(schema, "properties");
    if (Array.isArray(value) && isObject(items)) for (const v of value) collectRefs(v, items, catalog, refs);
    else if (isObject(value) && isObject(props)) for (const [k, c] of Object.entries(value)) collectRefs(c, get(props, k), catalog, refs);
  }

  /* ---- formatString parser (A2uiFormatString) ---- */
  const RX_NUMBER = /^[+-]?(?:[0-9]+\.?[0-9]*|\.[0-9]+)(?:[eE][+-]?[0-9]+)?$/;
  const SPACE_CLASS = "[\\t\\n\\v\\f\\r \\u00a0\\u1680\\u2000-\\u200a\\u2028\\u2029\\u202f\\u205f\\u3000\\ufeff]";
  const RX_SPACE = new RegExp(SPACE_CLASS), RX_TRIM = new RegExp(`^${SPACE_CLASS}+|${SPACE_CLASS}+$`, "g");
  const isSpaceChar = (c) => RX_SPACE.test(c);
  const trimSpace = (t) => t.replace(RX_TRIM, "");
  const parseError = (m) => fail("Expression", m);
  class Scanner {
    constructor(text) { this.text = text; this.pos = 0; }
    get end() { return this.pos >= this.text.length; }
    matches(s) { return this.text.startsWith(s, this.pos); }
    skipSpace() { while (!this.end && isSpaceChar(this.text[this.pos])) this.pos++; }
    keyword(k) { if (!this.matches(k) || isContinueAt(this.text, this.pos + k.length)) return false; this.pos += k.length; return true; }
  }
  function parseTemplate(input, depth = 0) {
    if (depth > L.maxTemplateParseDepth) parseError("Max recursion depth reached in parse");
    if (typeof input === "string" && input.length > L.maxTemplateLength) parseError(`Expression template length (${input.length}) exceeds maximum limit (${L.maxTemplateLength})`);
    const parts = [];
    if (!input) return parts;
    if (!input.includes("${")) return [input];
    const s = new Scanner(input);
    while (!s.end) {
      if (parts.length >= L.maxTemplateParts) parseError(`Expression parts count exceeds maximum limit (${L.maxTemplateParts})`);
      if (s.matches("${")) {
        s.pos += 2;
        const parsed = parseExpression(interpolation(s), depth + 1);
        if (parsed !== null && parsed !== "") parts.push(parsed);
      } else if (s.matches("\\${")) { parts.push("${"); s.pos += 3; }
      else {
        const start = s.pos;
        while (!s.end && !s.matches("${") && !s.matches("\\${")) s.pos++;
        parts.push(input.slice(start, s.pos));
      }
    }
    const merged = [];
    for (const p of parts) {
      if (typeof p === "string" && merged.length && typeof merged[merged.length - 1] === "string") merged[merged.length - 1] += p;
      else merged.push(p);
    }
    return merged;
  }
  function interpolation(s) {
    const start = s.pos;
    let balance = 1;
    while (!s.end && balance > 0) {
      const c = s.text[s.pos++];
      if (c === "{") balance++;
      else if (c === "}") balance--;
      else if (c === "'" || c === "\"") {
        while (!s.end) { const d = s.text[s.pos++]; if (d === "\\") s.pos++; else if (d === c) break; }
      }
    }
    if (balance > 0) parseError("Unclosed interpolation: missing '}'");
    return s.text.slice(start, s.pos - 1);
  }
  function parseExpression(expr, depth) {
    expr = trimSpace(expr);
    if (!expr) return null;
    const s = new Scanner(expr), result = expression(s, depth);
    if (!s.end) parseError(`Unexpected characters at end of expression: '${expr.slice(s.pos)}'`);
    return result;
  }
  function expression(s, depth) {
    if (depth > L.maxTemplateParseDepth) parseError("Max recursion depth reached in parse");
    s.skipSpace();
    if (s.end) return null;
    if (s.matches("${")) { s.pos += 2; return parseExpression(interpolation(s), depth + 1); }
    const c = s.text[s.pos];
    if (c === "'" || c === "\"") return stringLiteral(s);
    if (isNumberStart(s)) return numberLiteral(s);
    if (s.keyword("true")) return true;
    if (s.keyword("false")) return false;
    if (s.keyword("null")) return null;
    const token = pathOrIdentifier(s);
    s.skipSpace();
    if (!s.end && s.text[s.pos] === "(") return callExpr(token, s, depth);
    if (token.startsWith("@")) parseError(`Expected '(' after function name '${token}'`);
    return token ? { path: token } : null;
  }
  const isAsciiStart = (c) => /[A-Za-z_]/.test(c || "");
  function pathOrIdentifier(s) {
    const start = s.pos;
    if (s.text[s.pos] === "@") {
      if (s.pos + 1 >= s.text.length || !isAsciiStart(s.text[s.pos + 1])) parseError("Invalid identifier starting with '@' in expression");
      s.pos++;
      while (!s.end && /[A-Za-z0-9_]/.test(s.text[s.pos])) s.pos++;
      return s.text.slice(start, s.pos);
    }
    while (!s.end) {
      const c = s.text[s.pos];
      if (c === "/" || c === "." || c === "-") s.pos++;
      else if (isContinueAt(s.text, s.pos)) s.pos += s.text.codePointAt(s.pos) > 0xffff ? 2 : 1;
      else break;
    }
    return s.text.slice(start, s.pos);
  }
  function callExpr(name, s, depth) {
    if (name && !name.startsWith("@") && !isIdentifier(name)) parseError(`Invalid function name '${name}'`);
    s.pos++;
    s.skipSpace();
    const args = {};
    while (!s.end && s.text[s.pos] !== ")") {
      const arg = argumentName(s);
      s.skipSpace();
      if (s.end || s.text[s.pos] !== ":") parseError(`Expected ':' after argument name '${arg}' in function '${name}'`);
      s.pos++;
      if (!arg) parseError(`Expected argument name before ':' in function '${name}'`);
      if (isForbiddenKey(arg)) parseError(`The argument name '${arg}' is not allowed.`);
      s.skipSpace();
      const v = expression(s, depth + 1);
      put(args, arg, v === null ? "" : v);
      s.skipSpace();
      if (!s.end && s.text[s.pos] === ",") { s.pos++; s.skipSpace(); }
    }
    if (s.end || s.text[s.pos] !== ")") parseError(`Expected ')' after function arguments for '${name}'`);
    s.pos++;
    return { call: name, args, returnType: "any" };
  }
  function argumentName(s) {
    if (s.end || !isStartAt(s.text, s.pos)) return "";
    const start = s.pos;
    s.pos += s.text.codePointAt(s.pos) > 0xffff ? 2 : 1;
    while (!s.end && isContinueAt(s.text, s.pos)) s.pos += s.text.codePointAt(s.pos) > 0xffff ? 2 : 1;
    return s.text.slice(start, s.pos);
  }
  function stringLiteral(s) {
    const quote = s.text[s.pos++];
    let out = "";
    while (!s.end) {
      const c = s.text[s.pos++];
      if (c === "\\") { if (s.end) break; const n = s.text[s.pos++]; out += n === "n" ? "\n" : n === "t" ? "\t" : n === "r" ? "\r" : n; }
      else if (c === quote) return out;
      else out += c;
    }
    return parseError(`Unclosed string literal: missing closing ${quote}`);
  }
  function isNumberStart(s) {
    let i = s.pos;
    if (s.text[i] === "-" || s.text[i] === "+") i++;
    if (i < s.text.length && /[0-9]/.test(s.text[i])) return true;
    return i + 1 < s.text.length && s.text[i] === "." && /[0-9]/.test(s.text[i + 1]);
  }
  function numberLiteral(s) {
    const start = s.pos;
    if (s.text[s.pos] === "-" || s.text[s.pos] === "+") s.pos++;
    while (!s.end && /[0-9.]/.test(s.text[s.pos])) s.pos++;
    if (!s.end && /[eE]/.test(s.text[s.pos])) {
      s.pos++;
      if (!s.end && /[+-]/.test(s.text[s.pos])) s.pos++;
      while (!s.end && /[0-9]/.test(s.text[s.pos])) s.pos++;
    }
    const text = s.text.slice(start, s.pos);
    if (!RX_NUMBER.test(text)) parseError(`Invalid number literal: '${text}'`);
    const v = Number(text);
    if (!Number.isFinite(v)) parseError(`Number literal is out of range: '${text}'`);
    return number(v);
  }

  /* ---- the regex dialect (A2uiRegexGuard): parsed, checked, and run by a matcher with a step budget ---- */
  const Rx = (() => {
    const MAXCP = 0x10ffff, S0 = 0xd800, S1 = 0xdfff;
    const DIGIT = [[0x30, 0x39]], WORD = [[0x30, 0x39], [0x41, 0x5a], [0x5f, 0x5f], [0x61, 0x7a]];
    const SPACE = [[0x09, 0x0d], [0x20, 0x20], [0xa0, 0xa0], [0x1680, 0x1680], [0x2000, 0x200a], [0x2028, 0x2029], [0x202f, 0x202f], [0x205f, 0x205f], [0x3000, 0x3000], [0xfeff, 0xfeff]];
    const LINE_TERMS = [[0x0a, 0x0a], [0x0d, 0x0d], [0x2028, 0x2029]];
    const SYNTAX = "^$\\.*+?()[]{}|/";
    class SyntaxErr extends Error {}
    const syntax = (m) => { throw new SyntaxErr(m); };
    const noSurrogates = (r) => {
      if (r[0] > r[1]) return [];
      if (r[1] < S0 || r[0] > S1) return [r];
      const out = [];
      if (r[0] < S0) out.push([r[0], S0 - 1]);
      if (r[1] > S1) out.push([S1 + 1, r[1]]);
      return out;
    };
    function normalize(spans) {
      const split = spans.flatMap(noSurrogates).sort((a, b) => a[0] - b[0] || a[1] - b[1]), merged = [];
      for (const s of split) {
        const last = merged[merged.length - 1];
        if (last && s[0] <= last[1] + 1) last[1] = Math.max(last[1], s[1]); else merged.push([s[0], s[1]]);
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
          if (!(d >= 0xdc00 && d <= 0xdfff)) syntax("Lone high surrogate in pattern");
          out.push(((c - 0xd800) << 10) + (d - 0xdc00) + 0x10000); i++;
        } else if (c >= 0xdc00 && c <= 0xdfff) syntax("Lone low surrogate in pattern");
        else out.push(c);
      }
      return out;
    }
    /** The value as code points; a lone surrogate stays one unit (it matches nothing a class spells). */
    const valuePoints = (text) => Array.from(text, (ch) => ch.codePointAt(0));
    const countCodePoints = (text) => { let n = 0; for (let i = 0; i < text.length; i++) { const c = text.charCodeAt(i); if (c >= 0xd800 && c <= 0xdbff) { const d = text.charCodeAt(i + 1); if (d >= 0xdc00 && d <= 0xdfff) i++; } n++; } return n; };
    // nodes: { t: "empty" | "set" | "group" | "look" | "anchor" | "cat" | "alt" | "rep", ... }
    function parse(points) {
      let pos = 0;
      const eof = () => pos >= points.length, peek = (o = 0) => (pos + o < points.length ? points[pos + o] : -1);
      const next = () => (eof() ? syntax("Unexpected end of pattern") : points[pos++]);
      const eat = (c) => (peek() === c.codePointAt(0) ? (pos++, true) : false);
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
        if (a.t === "anchor" || a.t === "look") syntax("Quantifier on an assertion is not supported");
        const q = next();
        let min, max;
        if (q === 42) { min = 0; max = null; } else if (q === 43) { min = 1; max = null; } else if (q === 63) { min = 0; max = 1; } else [min, max] = braced();
        const lazy = eat("?");
        if (isQuant(peek())) syntax("Possessive or chained quantifiers are not supported");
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
        if (min === null) syntax("Malformed brace quantifier");
        if (min > L.maxRegexRepeat) syntax("Quantifier lower bound is too large");
        if (eat("}")) return [min, min];
        if (!eat(",")) syntax("Malformed brace quantifier");
        if (eat("}")) return [min, null];
        const max = decimal();
        if (max === null || !eat("}")) syntax("Malformed brace quantifier");
        if (max > L.maxRegexRepeat) syntax("Quantifier upper bound is too large");
        if (max < min) syntax("Quantifier minimum exceeds maximum");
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
          case 123: case 125: case 93: return syntax("Unescaped brace or bracket is not supported");
          case 42: case 43: case 63: return syntax("Nothing to repeat");
          default: return { t: "set", r: [[c, c]] };
        }
      }
      function group() {
        if (!eat("?")) { const body = disjunction(); if (!eat(")")) syntax("Unclosed group"); return { t: "group", c: body }; }
        const m = peek();
        if (!is(m, ":") && !is(m, "=") && !is(m, "!")) syntax("Unsupported group extension");
        next();
        const inner = disjunction();
        if (!eat(")")) syntax("Unclosed group");
        return is(m, ":") ? { t: "group", c: inner } : { t: "look", neg: is(m, "!"), c: inner };
      }
      function cls() {
        const neg = eat("^"), ranges = [];
        while (!eof() && !is(peek(), "]")) ranges.push(...classItem());
        if (!eat("]")) syntax("Unclosed character class");
        if (!ranges.length) syntax("Empty character class");
        const n = normalize(ranges);
        return { t: "set", r: neg ? complement(n) : n };
      }
      function classItem() {
        const [first, firstRanges] = classAtom();
        if (!is(peek(), "-") || is(peek(1), "]")) return firstRanges;
        next();
        if (is(peek(), "-")) syntax("Character class subtraction is not supported");
        const [second] = classAtom();
        if (first === null || second === null) syntax("Character class escape cannot form a range");
        if (first > second) syntax("Character class range out of order");
        return [[first, second]];
      }
      function classAtom() {
        const c = peek();
        if (is(c, "\\")) { next(); const e = escape(true); return e.ranges ? [null, e.ranges] : [e.single, [[e.single, e.single]]]; }
        if (is(c, "[")) syntax("Nested character class is not supported");
        if (is(c, "&") && is(peek(1), "&")) syntax("Character class intersection is not supported");
        const lit = next();
        return [lit, [[lit, lit]]];
      }
      const one = (v) => ({ single: v });
      function escape(inClass) {
        if (eof()) syntax("Trailing backslash in pattern");
        const c = next(), ch = String.fromCodePoint(c);
        switch (ch) {
          case "b": return inClass ? one(8) : { anchor: "b" };
          case "B": if (inClass) syntax("\\B is not supported inside a character class"); return { anchor: "B" };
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
          case "0": if (peek() >= 48 && peek() <= 57) syntax("Octal escape is not supported"); return one(0);
          case "x": return one(fixedHex(2));
          case "u": return one(eat("{") ? bracedHex() : notSurrogate(fixedHex(4)));
        }
        if (c >= 49 && c <= 57) syntax("Backreference or octal escape is not supported");
        if (SYNTAX.includes(ch) || (inClass && ch === "-")) return one(c);
        return syntax("Unsupported escape sequence");
      }
      const hexValue = (c) => (c >= 48 && c <= 57 ? c - 48 : c >= 65 && c <= 70 ? c - 55 : c >= 97 && c <= 102 ? c - 87 : -1);
      function fixedHex(digits) {
        let v = 0;
        for (let i = 0; i < digits; i++) { const h = hexValue(peek()); if (h < 0) syntax("Invalid hexadecimal escape"); next(); v = (v << 4) | h; }
        return v;
      }
      function bracedHex() {
        let v = 0, n = 0;
        while (!eof() && !is(peek(), "}")) {
          const h = hexValue(peek());
          if (h < 0) syntax("Invalid braced Unicode escape");
          next(); v = v * 16 + h; n++;
          if (v > MAXCP) syntax("Unicode escape exceeds U+10FFFF");
        }
        if (!n || !eat("}")) syntax("Malformed braced Unicode escape");
        return notSurrogate(v);
      }
      const notSurrogate = (c) => (c >= S0 && c <= S1 ? syntax("Surrogate code point escape is not supported") : c);
      const tree = disjunction();
      if (!eof()) syntax("Unmatched closing parenthesis");
      return tree;
    }
    // safety analysis
    const unwrap = (n) => { while (n.t === "group") n = n.c; return n; };
    const kids = (n) => (n.t === "group" || n.t === "look" || n.t === "rep" ? [n.c] : n.t === "cat" ? n.items : n.t === "alt" ? n.b : []);
    const nullable = (n) => (n.t === "empty" || n.t === "anchor" || n.t === "look" ? true : n.t === "set" ? false : n.t === "rep" && n.min === 0 ? true : n.t === "alt" ? n.b.some(nullable) : kids(n).every(nullable));
    function first(n) {
      switch (n.t) {
        case "set": return n.r;
        case "group": return first(n.c);
        case "rep": return n.max === 0 ? [] : first(n.c);
        case "alt": return normalize(n.b.flatMap(first));
        case "cat": { const acc = []; for (const i of n.items) { acc.push(...first(i)); if (!nullable(i)) break; } return normalize(acc); }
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
      if (n.t === "cat") for (let i = 0; i < n.items.length; i++) {
        const x = unwrap(n.items[i]);
        if (x.t !== "rep" || x.max !== null) continue;
        const xc = chars(x.c);
        for (let k = i + 1; k < n.items.length; k++) {
          const y = unwrap(n.items[k]);
          if (y.t === "rep" && y.max === null && overlap(xc, chars(y.c))) return true;
          if (!nullable(n.items[k])) break;
        }
      }
      return kids(n).some(adjacent);
    }
    function analyze(pattern) {
      if (countCodePoints(pattern) > L.maxRegexPatternLength) return { reason: "PATTERN_TOO_LONG" };
      let tree;
      try { tree = parse(codePoints(pattern)); } catch (e) { if (e instanceof SyntaxErr) return { reason: "UNSUPPORTED_SYNTAX" }; throw e; }
      if (nested(tree)) return { reason: "NESTED_QUANTIFIER" };
      if (overlappingAlt(tree)) return { reason: "OVERLAPPING_ALTERNATION" };
      if (adjacent(tree)) return { reason: "ADJACENT_OVERLAP" };
      return { tree };
    }
    // the matcher: ECMAScript backtracking semantics on code points (an iteration that matches nothing once the
    // minimum is met fails), counting steps; past maxRegexSteps, or a stack too deep, the match counts as failed
    const inSet = (r, c) => { let lo = 0, hi = r.length - 1; while (lo <= hi) { const m = (lo + hi) >> 1; if (c < r[m][0]) hi = m - 1; else if (c > r[m][1]) lo = m + 1; else return true; } return false; };
    const isWord = (c) => c !== undefined && inSet(WORD, c);
    class TooLong extends Error {}
    function test(pattern, value) {
      const a = analyze(pattern);
      if (!a.tree) fail("Expression", `Invalid or unsafe regex pattern (${a.reason}): ${pattern}`);
      if (countCodePoints(value) > L.maxRegexValueLength) return null;
      const cp = valuePoints(value), n = cp.length;
      let steps = 0;
      const m = (node, i, k) => {
        if (++steps > L.maxRegexSteps) throw new TooLong();
        switch (node.t) {
          case "empty": return k(i);
          case "set": return i < n && inSet(node.r, cp[i]) && k(i + 1);
          case "group": return m(node.c, i, k);
          case "look": { const r = m(node.c, i, () => true); return (node.neg ? !r : r) && k(i); }
          case "anchor": {
            const ok = node.a === "^" ? i === 0 : node.a === "$" ? i === n : (isWord(cp[i - 1]) !== isWord(cp[i])) === (node.a === "b");
            return ok && k(i);
          }
          case "cat": { const seq = (j, pos) => (j === node.items.length ? k(pos) : m(node.items[j], pos, (q) => seq(j + 1, q))); return seq(0, i); }
          case "alt": return node.b.some((b) => m(b, i, k));
          default: return rep(node, i, k);
        }
      };
      const rep = (node, i, k) => {
        const { min, max, lazy } = node, c = node.c;
        if (c.t === "set") { // one code point per iteration: no recursion over the count
          let run = 0;
          while ((max === null || run < max) && i + run < n && inSet(c.r, cp[i + run])) { run++; if (++steps > L.maxRegexSteps) throw new TooLong(); }
          if (run < min) return false;
          if (lazy) { for (let j = min; j <= run; j++) if (k(i + j)) return true; }
          else { for (let j = run; j >= min; j--) if (k(i + j)) return true; }
          return false;
        }
        const more = (count, pos) => {
          const again = () => (max === null || count < max) && m(c, pos, (q) => (q === pos && count >= min ? false : more(count + 1, q)));
          const stop = () => count >= min && k(pos);
          return lazy ? stop() || again() : again() || stop();
        };
        return more(0, i);
      };
      try {
        for (let start = 0; start <= n; start++) if (m(a.tree, start, () => true)) return true;
        return false;
      } catch (e) {
        if (e instanceof TooLong || e instanceof RangeError) return null;
        throw e;
      }
    }
    return { analyze, test, countCodePoints };
  })();

  /* ---- bindings (A2uiBinding) ---- */
  const unescapeKey = (k) => (k.startsWith("@@") ? k.slice(1) : k);
  const absolute = (scope, path) => Pointer.resolve(scope.path, path);
  function resolve(raw, scope, depth = 0) {
    if (isObject(raw)) {
      if (has(raw, "@path")) {
        const p = asString(raw["@path"]);
        if (p === null) fail("Expression", "A data binding's \"@path\" must be a string.");
        return clone(Pointer.get(scope.data, absolute(scope, p)));
      }
      if (has(raw, "@call")) return call(raw, scope, depth + 1);
      const out = {};
      for (const [k, v] of Object.entries(raw)) put(out, unescapeKey(k), resolve(v, scope, depth) ?? null);
      return out;
    }
    if (Array.isArray(raw)) return raw.map((v) => resolve(v, scope, depth) ?? null);
    return raw === undefined ? undefined : clone(raw);
  }
  function call(c, scope, depth) {
    if (depth > L.maxExpressionDepth) fail("Expression", `Function calls nest deeper than ${L.maxExpressionDepth}.`);
    const name = asString(get(c, "@call"));
    if (name === null) fail("Expression", "\"@call\" must be a string.");
    const args = isObject(get(c, "args")) ? c.args : {};
    if (name === INDEX_FN) {
      if (scope.index == null) fail("Expression", "@index function can only be evaluated inside a collection template iteration scope.");
      const off = resolve(get(args, "offset"), scope, depth);
      return number(scope.index + (typeof off === "number" ? off : 0));
    }
    const schema = new Schema(scope.catalogs, scope.catalog, true);
    const catalog = schema.catalogFor(c, name, ""), info = catalog.functions.get(name);
    if (!info) fail("Expression", `Unrecognized function '${name}' in catalog '${catalog.id}'.`);
    if (!info.rendererMayCall) fail("Expression", `Function '${name}' cannot be called by renderer.`);
    if (info.requiresUserActivation && !scope.userActivation) fail("Expression", `Function '${name}' runs only from a user action, such as pressing a button.`);
    if (scope.checkArgs) {
      try { schema.checkCall(c, ""); } catch (e) {
        if (e instanceof Fault && e.error.kind === "Validation") fail("Expression", `Function '${name}': ${e.error.message}`);
        throw e;
      }
    }
    const inner = { ...scope, catalog };
    if (name === "formatString") return formatTemplate(toText(resolve(get(args, "value"), scope, depth)), inner, depth);
    const resolved = {};
    for (const [k, v] of Object.entries(args)) put(resolved, k, resolve(v, scope, depth) ?? null);
    return Fn.invoke(name, resolved, inner);
  }
  function formatTemplate(template, scope, depth) {
    const checked = { ...scope, checkArgs: true };
    return parseTemplate(template).map((part) => toText(evaluatePart(part, checked, depth))).join("");
  }
  function evaluatePart(part, scope, depth) {
    if (isObject(part) && has(part, "call")) return call(toWire(part), scope, depth + 1);
    if (isObject(part) && typeof get(part, "path") === "string") return clone(Pointer.get(scope.data, absolute(scope, part.path)));
    return clone(part);
  }
  function toWire(part) {
    if (!isObject(part)) return clone(part);
    if (typeof get(part, "path") === "string") return { "@path": part.path };
    const args = {};
    if (isObject(get(part, "args"))) for (const [k, v] of Object.entries(part.args)) put(args, k, toWire(v));
    return { "@call": asString(get(part, "call")), args };
  }
  function toBool(v) {
    switch (kindOf(v)) {
      case "true": return true;
      case "string": return v.toLowerCase() === "true";
      case "number": return v !== 0 && !Number.isNaN(v);
      case "object": return get(v, "valid") === true;
      default: return false;
    }
  }
  function toValidationResult(v) {
    if (isObject(v) && has(v, "valid")) return typeof v.valid === "boolean" ? clone(v) : { valid: false };
    return { valid: toBool(v) };
  }

  /* ---- value functions (A2uiFunctions) ---- */
  const Fn = (() => {
    const EMAIL_MESSAGE = "Please enter a valid email address (e.g. user@example.com).";
    const RX_EMAIL = /^[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}$/;
    const RX_ISO = /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,9}))?)?)?(Z|[+-]\d{2}:?\d{2})?$/;
    const RX_TOKEN = /yyyy|yy|MMMM|MMM|MM|M|EEEE|E|dd|d|HH|H|hh|h|mm|ss|a/g;
    const result = (valid) => ({ valid });
    const present = (v) => { const k = kindOf(v); return k === "null" ? false : k === "string" ? v.length > 0 : k === "array" ? v.length > 0 : true; };
    /** A number from a JSON number, a boolean (1 or 0) or a decimal string (no hex, underscores, Infinity or NaN). */
    function toNumber(v) {
      switch (kindOf(v)) {
        case "number": return v;
        case "true": return 1;
        case "false": return 0;
        case "string": { const t = trimSpace(v); return RX_NUMBER.test(t) ? Number(t) : null; }
        default: return null;
      }
    }
    function values(args, label) {
      const list = get(args, "values");
      if (!Array.isArray(list) || list.length < 2) fail("Expression", `${label}Function requires at least 2 values`);
      return list;
    }
    function decimals(args, name) {
      const d = get(args, "decimals");
      if (d === undefined || d === null) return null;
      if (typeof d !== "number") fail("Expression", `${name} needs a number of decimals.`);
      return Math.trunc(clampN(d, 0, 20));
    }
    const clampN = (v, lo, hi) => Math.min(hi, Math.max(lo, v));
    const formatted = (value, d, grouping, culture) =>
      new Intl.NumberFormat(culture, { useGrouping: grouping, minimumFractionDigits: d ?? 0, maximumFractionDigits: d ?? 3 }).format(value);
    function formatNumber(args, culture) {
      const d = decimals(args, "formatNumber"), v = toNumber(get(args, "value"));
      if (v === null || !Number.isFinite(v)) return "";
      const g = get(args, "grouping");
      return formatted(v, d, g === undefined || g === null || toBool(g), culture);
    }
    const CURRENCY = { USD: "$", EUR: "€", GBP: "£", JPY: "¥", KRW: "₩", CNY: "CN¥", INR: "₹", CAD: "CA$", AUD: "A$" };
    function formatCurrency(args, culture) {
      const d = decimals(args, "formatCurrency") ?? 2, v = toNumber(get(args, "value"));
      if (v === null || !Number.isFinite(v)) return "";
      const code = (asString(get(args, "currency")) ?? "USD").toUpperCase();
      return (v < 0 ? "-" : "") + (Object.hasOwn(CURRENCY, code) ? CURRENCY[code] : code + " ") + formatted(Math.abs(v), d, true, culture);
    }
    const pad = (v, n) => String(v).padStart(n, "0");
    function formatDate(args, culture) {
      const text = toText(get(args, "value")), format = asString(get(args, "format")) ?? "yyyy-MM-dd";
      if (!text) return "";
      const m = RX_ISO.exec(text);
      if (!m) return "";
      const part = (i) => (m[i] ? Number(m[i]) : 0);
      const y = part(1), mo = part(2), d = part(3), H = part(4), Mi = part(5), Se = part(6);
      const days = new Date(Date.UTC(2000, mo, 0)).getUTCDate(); // days in that month (a leap year when it matters is checked below)
      if (y < 1 || mo < 1 || mo > 12 || d < 1 || d > (mo === 2 ? (y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0) ? 29 : 28) : days) || H > 23 || Mi > 59 || Se > 59) return "";
      const ms = m[7] ? Number(m[7].padEnd(3, "0").slice(0, 3)) : 0;
      let offset = 0;
      if (m[8] === "Z") offset = 0;
      else if (m[8]) { const z = m[8].replace(":", ""); offset = (Number(z.slice(1, 3)) * 60 + Number(z.slice(3, 5))) * (z[0] === "-" ? -1 : 1); }
      const local = new Date(0);
      local.setUTCFullYear(y, mo - 1, d);
      local.setUTCHours(H, Mi, Se, ms);
      if (format === "ISO") {
        const u = new Date(local.getTime() - offset * 60000);
        return `${pad(u.getUTCFullYear(), 4)}-${pad(u.getUTCMonth() + 1, 2)}-${pad(u.getUTCDate(), 2)}T${pad(u.getUTCHours(), 2)}:${pad(u.getUTCMinutes(), 2)}:${pad(u.getUTCSeconds(), 2)}.${pad(u.getUTCMilliseconds(), 3)}Z`;
      }
      const name = (opts) => new Intl.DateTimeFormat(culture, { timeZone: "UTC", ...opts }).format(local);
      const h12 = H % 12 === 0 ? 12 : H % 12;
      return format.replace(RX_TOKEN, (t) => {
        switch (t) {
          case "yyyy": return String(y);
          case "yy": return pad(y % 100, 2);
          case "MMMM": return name({ month: "long" });
          case "MMM": return name({ month: "short" });
          case "MM": return pad(mo, 2);
          case "M": return String(mo);
          case "EEEE": return name({ weekday: "long" });
          case "E": return name({ weekday: "short" });
          case "dd": return pad(d, 2);
          case "d": return String(d);
          case "HH": return pad(H, 2);
          case "H": return String(H);
          case "hh": return pad(h12, 2);
          case "h": return String(h12);
          case "mm": return pad(Mi, 2);
          case "ss": return pad(Se, 2);
          default: return H < 12 ? "AM" : "PM";
        }
      });
    }
    function pluralize(args, culture) {
      const n = toNumber(get(args, "value")), v = n === null ? NaN : n;
      let cat;
      if (v === 0 && has(args, "zero")) cat = "zero";
      else if (v === 1 && has(args, "one")) cat = "one";
      else if (v === 2 && has(args, "two")) cat = "two";
      else if (!Number.isFinite(v)) cat = "other";
      // languages without plural forms (Korean, Japanese, Chinese) always use other; the rest use the English rule
      else cat = ["ko", "ja", "zh"].includes(String(culture).split("-")[0].toLowerCase()) ? "other" : v === 1 ? "one" : "other";
      const chosen = get(args, cat) ?? get(args, "other");
      return chosen === undefined || chosen === null ? "" : toText(chosen);
    }
    function aggNumber(v) { const k = kindOf(v); if (k === "true") return 1; if (k === "false") return 0; const n = toNumber(v); return n !== null && Number.isFinite(n) ? n : null; }
    function aggregate(args) {
      const op = asString(get(args, "op")) ?? "count", field = asString(get(args, "field")), wf = asString(get(args, "weightField"));
      const raw = get(args, "items"), items = Array.isArray(raw) ? raw : isObject(raw) ? Object.values(raw) : [];
      const read = (item, key) => (key === null ? item : get(item, key));
      if (op === "count") return items.filter((i) => (field === null || toBool(read(i, field))) && (wf === null || toBool(read(i, wf)))).length;
      const nums = [];
      for (const item of items) {
        const v = aggNumber(read(item, field));
        if (v === null) continue;
        let w = 1;
        if (wf !== null) { w = aggNumber(read(item, wf)); if (w === null) continue; }
        nums.push([v, w]);
      }
      const sum = (f) => nums.reduce((s, x) => s + f(x), 0);
      switch (op) {
        case "sum": return number(sum((x) => x[0] * x[1]));
        case "avg": { const t = sum((x) => x[1]); return t === 0 ? null : number(sum((x) => x[0] * x[1]) / t); }
        case "min": return nums.length ? number(Math.min(...nums.map((x) => x[0] * x[1]))) : null;
        case "max": return nums.length ? number(Math.max(...nums.map((x) => x[0] * x[1]))) : null;
        default: return fail("Expression", `aggregate does not know the operation '${op}'.`);
      }
    }
    function invoke(name, args, scope) {
      const culture = scope.culture || "en-US";
      switch (name) {
        case "required": return result(present(get(args, "value")));
        case "regex": {
          const pattern = asString(get(args, "pattern"));
          if (pattern === null) fail("Expression", "regex needs a string pattern.");
          return result(Rx.test(pattern, toText(get(args, "value"))) === true);
        }
        case "length": {
          const v = get(args, "value"), len = Array.isArray(v) ? v.length : v === undefined || v === null ? 0 : Rx.countCodePoints(toText(v));
          const min = tryNumber(get(args, "min")), max = tryNumber(get(args, "max"));
          return result((min === null || len >= min) && (max === null || len <= max));
        }
        case "numeric": {
          const v = toNumber(get(args, "value"));
          if (v === null || !Number.isFinite(v)) return result(false);
          const min = tryNumber(get(args, "min")), max = tryNumber(get(args, "max"));
          return result((min === null || v >= min) && (max === null || v <= max));
        }
        case "email": return RX_EMAIL.test(toText(get(args, "value"))) ? result(true) : { valid: false, code: "INVALID_EMAIL", message: EMAIL_MESSAGE, severity: "error" };
        case "formatNumber": return formatNumber(args, culture);
        case "formatCurrency": return formatCurrency(args, culture);
        case "formatDate": return formatDate(args, culture);
        case "pluralize": return pluralize(args, culture);
        case "and": return values(args, "And").every(toBool);
        case "or": return values(args, "Or").some(toBool);
        case "not": return !toBool(get(args, "value"));
        case "aggregate": return aggregate(args);
        default: return fail("Expression", `Function '${name}' has no implementation in this renderer.`);
      }
    }
    return { invoke, toNumber };
  })();
  /** #RGB or #RRGGBB as upper-case #RRGGBB, else null. */
  function normalizeHex(text) {
    if (typeof text !== "string") return null;
    let hex = text.trim().replace(/^#+/, "");
    if ((hex.length !== 3 && hex.length !== 6) || !/^[0-9a-fA-F]+$/.test(hex)) return null;
    if (hex.length === 3) hex = hex.replace(/./g, (c) => c + c);
    return "#" + hex.toUpperCase();
  }

  /* ---- actions (A2uiAction, A2uiNodeAction) ---- */
  const nodeAction = (kind, more) => ({ kind, event: null, url: null, text: null, data: null, error: null, ...more });
  /** The renderer-to-agent message for a SendToAgent action pressed at `when` (ms). */
  function actionMessage(action, when) {
    const body = clone(action.event);
    body.timestamp = new Date(when).toISOString();
    return { version: L.version, action: body };
  }
  function resolveAction(action, scope, surfaceId, sourceComponentId) {
    try {
      if (isObject(action) && isObject(get(action, "event"))) return actionEvent(action.event, scope, surfaceId, sourceComponentId);
      if (isObject(action) && isObject(get(action, "functionCall"))) return actionFunction(action.functionCall, scope);
      return fail("InvalidAction", "An action holds exactly one of \"event\" or \"functionCall\".");
    } catch (e) {
      if (!(e instanceof Fault)) throw e;
      const kind = e.error.kind === "InvalidAction" || e.error.kind === "Execution" ? e.error.kind : "Execution";
      return nodeAction("None", { error: { ...e.error, kind, surfaceId } });
    }
  }
  function actionEvent(ev, scope, surfaceId, sourceComponentId) {
    const name = get(ev, "name");
    if (typeof name !== "string" || !name) fail("InvalidAction", "An event action needs a name.");
    const body = { name, surfaceId, sourceComponentId };
    if (has(ev, "userMessage")) {
      const msg = resolve(ev.userMessage, scope);
      if (typeof msg !== "string") fail("InvalidAction", "An event's userMessage must be a string.");
      body.userMessage = msg;
    }
    const context = {}, raw = get(ev, "context");
    if (isObject(raw)) { for (const [k, v] of Object.entries(raw)) put(context, k, resolve(v, scope) ?? null); }
    else if (raw !== undefined && raw !== null) fail("InvalidAction", "An event's context must be an object.");
    body.context = context;
    return nodeAction("SendToAgent", { event: body });
  }
  function actionFunction(c, scope) {
    const name = asString(get(c, "@call"));
    if (name === null) fail("InvalidAction", "A function call action needs \"@call\".");
    const args = isObject(get(c, "args")) ? c.args : {};
    if (["openUrl", "copyText", "setValue", "toggleValue"].includes(name)) {
      const catalog = new Schema(scope.catalogs, scope.catalog, true).catalogFor(c, name, "");
      if (!catalog.functions.has(name)) fail("Execution", `Unrecognized function '${name}' in catalog '${catalog.id}'.`);
      if (!scope.userActivation) fail("Execution", `${name} runs only from a user action, such as pressing a button.`);
    }
    const pathArg = () => asString(get(args, "path")) ?? fail("Execution", "setValue and toggleValue need a string path.");
    const write = (value) => {
      const data = Pointer.set(clone(scope.data) ?? {}, absolute(scope, pathArg()), value);
      checkData(data);
      return nodeAction("DataChange", { data });
    };
    switch (name) {
      case "openUrl": {
        const url = toText(resolve(get(args, "url"), scope));
        if (!url.trim()) return nodeAction("None");
        const link = Urls.link(url);
        if (link === null) fail("Execution", "openUrl opens only http and https links.");
        return nodeAction("OpenUrl", { url: link });
      }
      case "copyText": return nodeAction("CopyText", { text: toText(resolve(get(args, "text"), scope)) });
      case "setValue": return write(resolve(get(args, "value"), scope));
      case "toggleValue": return write(!toBool(Pointer.get(scope.data, absolute(scope, pathArg()))));
      default: call(c, scope, 1); return nodeAction("None");
    }
  }

  /* ---- the tree to draw (A2uiTree, A2uiNode) ---- */
  const TREE_ENVELOPE = new Set(["id", "component", "@catalogId", "@accessibility", "@metadata", "@checks"]);
  const SKIP = Symbol("skip");
  class TreeLimit extends Error { constructor(error) { super(error.message); this.error = error; } }
  const VALID = Object.freeze({ isValid: true, errors: [], results: [] });
  function buildTree(surfaceId, components, data, surfaceCatalog, catalogs, culture) {
    const byId = new Map();
    for (const c of components) { const id = asString(get(c, "id")); if (id !== null) byId.set(id, c); }
    const onPath = new Set(), nodes = [];
    const limit = (kind, message) => new TreeLimit(mkErr(kind, message));
    function node(id, scope, suffix, depth) {
      const component = byId.get(id);
      if (!component) return null;
      if (depth > L.maxTreeDepth) throw limit("Recursion", `Global recursion limit exceeded: the tree nests deeper than ${L.maxTreeDepth} at '${id}'.`);
      if (onPath.has(id)) throw limit("Recursion", `Component '${id}' contains itself.`);
      if (nodes.length >= L.maxTreeNodes) throw limit("Validation", `The surface resolves to more than ${L.maxTreeNodes} nodes.`);
      const type = asString(get(component, "component")) ?? "", catalogId = asString(get(component, "@catalogId"));
      const catalog = catalogId === null ? surfaceCatalog : catalogs.find(catalogId);
      const n = { id: id + suffix, componentId: id, type, catalogId: catalog ? catalog.id : "", props: {}, children: [], slots: {}, bindings: {}, action: null,
        validation: VALID, accessibility: null, dataScope: scope.index == null ? null : scope.path, error: null };
      nodes.push(n);
      onPath.add(id);
      const schema = catalog && catalog.components.get(type);
      if (!schema) n.error = mkErr("Catalog", `Component '${id}' of type '${type}' has no catalog that defines it.`, null, surfaceId);
      else {
        for (const [key, raw] of Object.entries(component)) {
          if (TREE_ENVELOPE.has(key)) continue;
          const name = unescapeKey(key);
          try {
            const v = value(raw, propertySchema(schema, key, catalog), catalog, name, scope, suffix, depth, n);
            if (v !== SKIP) put(n.props, name, v ?? null);
          } catch (e) {
            if (!(e instanceof Fault)) throw e;
            n.error ??= { ...e.error, surfaceId, path: "/" + Pointer.escape(name) };
          }
        }
        finish(type, catalog, n);
      }
      n.validation = checks(get(component, "@checks"), scope, n);
      if (has(component, "@accessibility")) {
        try { const a = resolve(component["@accessibility"], scope); n.accessibility = isObject(a) ? a : null; } catch (e) {
          if (!(e instanceof Fault)) throw e;
          n.error ??= { ...e.error, surfaceId, path: "/@accessibility" };
        }
      }
      onPath.delete(id);
      return n;
    }
    function value(raw, schema, catalog, path, scope, suffix, depth, n) {
      switch (commonKind(schema, catalog)) {
        case "Child": { const cid = asString(raw), child = cid !== null ? node(cid, scope, suffix, depth + 1) : null; if (child) n.slots[path] = child; return SKIP; }
        case "ChildList": expand(raw, scope, suffix, depth, n.children); return SKIP;
        case "Action": n.action = resolveAction(raw, { ...scope, userActivation: true }, surfaceId, n.id); return SKIP;
        case "DynamicString": bind(raw, path, scope, n); return toText(resolve(raw, scope));
        case "DynamicNumber": { bind(raw, path, scope, n); const v = Fn.toNumber(resolve(raw, scope)); return v !== null && Number.isFinite(v) ? number(v) : null; }
        case "DynamicBoolean": bind(raw, path, scope, n); return toBool(resolve(raw, scope));
        case "DynamicStringList": {
          bind(raw, path, scope, n);
          const r = resolve(raw, scope);
          return Array.isArray(r) ? r.map(toText) : r === undefined || r === null ? [] : [toText(r)];
        }
      }
      const dynamic = isObject(raw) && (has(raw, "@path") || has(raw, "@call"));
      const items = get(schema, "items"), props = get(schema, "properties");
      if (!dynamic && Array.isArray(raw) && isObject(items)) return raw.map((x, i) => { const v = value(x, items, catalog, path + "/" + i, scope, suffix, depth, n); return v === SKIP ? null : v ?? null; });
      if (!dynamic && isObject(raw) && isObject(props)) {
        const out = {};
        for (const [k, x] of Object.entries(raw)) {
          const name = unescapeKey(k), v = value(x, get(props, k), catalog, path + "/" + Pointer.escape(name), scope, suffix, depth, n);
          if (v !== SKIP) put(out, name, v ?? null);
        }
        return out;
      }
      bind(raw, path, scope, n);
      return resolve(raw, scope);
    }
    function bind(raw, path, scope, n) {
      if (isObject(raw) && typeof get(raw, "@path") === "string") n.bindings[path] = Pointer.normalize(absolute(scope, raw["@path"]));
    }
    function expand(raw, scope, suffix, depth, children) {
      if (Array.isArray(raw)) { for (const idv of raw) { const child = typeof idv === "string" ? node(idv, scope, suffix, depth + 1) : null; if (child) children.push(child); } return; }
      const componentId = asString(get(raw, "componentId")), path = asString(get(raw, "path"));
      if (!isObject(raw) || componentId === null || path === null) return;
      const listPath = Pointer.normalize(absolute(scope, path)), list = Pointer.get(data, listPath);
      const keys = Array.isArray(list) ? list.map((_, i) => String(i)) : isObject(list) ? Object.keys(list).map(Pointer.escape) : [];
      if (keys.length > L.maxTemplateItems) throw limit("Validation", `The list at '${listPath}' has ${keys.length} items; a template shows at most ${L.maxTemplateItems}.`);
      const prefix = listPath === "/" ? "" : listPath;
      keys.forEach((k, i) => { const child = node(componentId, { ...scope, path: prefix + "/" + k, index: i }, suffix + "_" + i, depth + 1); if (child) children.push(child); });
    }
    /** Media URLs pass the URL rules, a Progress value becomes a percent within 0 to 100, a ColorSwatch's hex is normal and pressing it copies the hex. */
    function finish(type, catalog, n) {
      if (type === "Image" || type === "Video" || type === "AudioPlayer") {
        for (const key of ["url", "posterUrl"]) {
          const url = get(n.props, key);
          if (typeof url !== "string" || !url) continue;
          const safe = Urls.media(url);
          n.props[key] = safe;
          if (safe === null) n.error ??= mkErr("Validation", `The ${key} of ${type} '${n.id}' is not allowed: media loads only from http, https, data or relative URLs.`, "/" + key, surfaceId);
        }
      }
      if (catalog.id !== BOARD_ID) return;
      if (type === "Progress") {
        let v = typeof n.props.value === "number" && Number.isFinite(n.props.value) ? n.props.value : 0;
        if (has(n.props, "max")) {
          const max = n.props.max;
          delete n.props.max;
          if (typeof max === "number" && Number.isFinite(max)) v = max > 0 ? v / max * 100 : 0;
        }
        n.props.value = number(Math.min(100, Math.max(0, v)));
      } else if (type === "ColorSwatch") {
        const hex = normalizeHex(get(n.props, "hex"));
        n.props.hex = hex;
        if (hex === null) n.error ??= mkErr("Validation", `ColorSwatch '${n.id}' needs a hex colour such as #3366FF.`, "/hex", surfaceId);
        else n.action ??= nodeAction("CopyText", { text: hex });
      }
    }
    function checks(rules, scope, n) {
      if (!Array.isArray(rules) || !rules.length) return VALID;
      let valid = true;
      const errors = [], results = [];
      rules.forEach((rule, i) => {
        if (!isObject(rule)) return;
        try {
          const condition = get(rule, "condition"), r = toValidationResult(resolve(condition, scope));
          if (r.valid === true) return;
          const severity = asString(get(r, "severity")) ?? "error", own2 = asString(get(r, "message"));
          const ruleMessage = has(rule, "message") ? toText(resolve(rule.message, scope)) : null;
          // a check bound to a stored ValidationResult keeps that result's message; an evaluated one takes the rule's
          const bound = isObject(condition) && has(condition, "@path");
          const message = bound && own2 !== null ? own2 : ruleMessage ?? own2;
          const failed = { valid: false };
          if (has(r, "code") && r.code !== null) failed.code = clone(r.code);
          if (message !== null) failed.message = message;
          failed.severity = severity;
          results.push(failed);
          if (severity === "error") { valid = false; if (message !== null) errors.push(message); }
        } catch (e) {
          if (!(e instanceof Fault)) throw e;
          n.error ??= { ...e.error, surfaceId, path: "/@checks/" + i };
        }
      });
      return { isValid: valid, errors, results };
    }
    const scope = { data, catalogs, catalog: surfaceCatalog, path: "", index: null, userActivation: false, checkArgs: false, culture: culture || null };
    try {
      const root = node("root", scope, "", 1);
      return { root, error: null, nodes };
    } catch (e) {
      if (e instanceof TreeLimit) return { root: null, error: { ...e.error, surfaceId }, nodes: [] };
      throw e;
    }
  }
  const failedTree = (error) => ({ root: null, error, nodes: [] });

  /* ---- a surface (A2uiSurfaceState) ---- */
  class Surface {
    constructor(surfaceId, catalogId, sendDataModel, metadata, components, data, loadError) {
      Object.assign(this, { surfaceId, catalogId, sendDataModel, metadata, components, data, loadError: loadError || null });
    }
    /** A surface from its stored values (a card's ui.components and ui.data). Never throws: values that fail the
        catalog or the limits are kept, with loadError set. */
    static load(surfaceId, catalogId, sendDataModel, components, data, catalogs) {
      const list = Array.isArray(components) ? components.filter(isObject).map(clone) : [];
      const model = isObject(data) ? clone(data) : {};
      try {
        if (components !== undefined && components !== null && !Array.isArray(components)) invalid("The stored components are not a list.");
        if (data !== undefined && data !== null && !isObject(data)) fail("Data", "The stored data model is not an object.");
        checkData(model);
        checkComponents(list, "");
        const surfaceCatalog = catalogs.find(catalogId);
        if (catalogId != null && !surfaceCatalog) fail("Catalog", `Catalog not found: ${catalogId}`);
        const ids = new Set();
        list.forEach((c, i) => {
          checkComponent(c, catalogs, surfaceCatalog, true, "/" + i);
          if (ids.has(c.id)) fail("Integrity", `Duplicate component id '${c.id}'.`, "/" + i);
          ids.add(c.id);
        });
        checkTopology(list, catalogs, surfaceCatalog, true, (id) => "/" + list.findIndex((c) => c.id === id));
        return new Surface(surfaceId, catalogId ?? null, !!sendDataModel, null, list, model);
      } catch (e) {
        if (!(e instanceof Fault)) throw e;
        return new Surface(surfaceId, catalogId ?? null, !!sendDataModel, null, list, model, { ...e.error, surfaceId });
      }
    }
    componentsJson() { return clone(this.components); }
    dataJson() { return clone(this.data); }
    /** The tree to draw; `culture` sets the format functions' locale (en-US when none). */
    resolve(catalogs, culture) {
      return this.loadError ? failedTree(this.loadError) : buildTree(this.surfaceId, this.components, this.data, catalogs.find(this.catalogId), catalogs, culture);
    }
    /** A user's value written at an absolute data path: { data } (the whole new model) or { error }. */
    write(path, value) {
      try {
        if (!path.startsWith("/")) fail("Data", `'${path}' is not an absolute data path.`);
        const data = Pointer.set(clone(this.data), path, clone(value));
        checkData(data);
        return { data, error: null };
      } catch (e) {
        if (!(e instanceof Fault)) throw e;
        return { data: null, error: { ...e.error, surfaceId: this.surfaceId, path: e.error.path ?? path } };
      }
    }
    withData(data) { return new Surface(this.surfaceId, this.catalogId, this.sendDataModel, this.metadata, this.components, clone(data), this.loadError); }
    with(components, data) { return new Surface(this.surfaceId, this.catalogId, this.sendDataModel, this.metadata, components, data); }
    dataModelMessage() { return { version: L.version, surfaces: put({}, this.surfaceId, this.dataJson()) }; }
  }

  /* ---- messages (A2uiEnvelope) and batches (A2uiBatch) ---- */
  const KINDS = ["createSurface", "updateComponents", "updateDataModel", "deleteSurface", "callRendererFunction", "agentFunctionResponse"];
  const LEGACY = new Set(["beginRendering", "surfaceUpdate", "dataModelUpdate", "updateSurface"]);
  const SURFACE_KINDS = new Set(["createSurface", "updateComponents", "updateDataModel", "deleteSurface"]);
  const CREATE_KEYS = new Set(["surfaceId", "catalogId", "sendDataModel", "components", "dataModel", "metadata"]);
  function readEnvelope(message, path) {
    if (!isObject(message)) invalid("A message must be a JSON object.", path);
    if (!has(message, "version")) invalid("Missing required version field.", path);
    const version = asString(message.version) ?? jsonText(message.version);
    if (version !== L.version) invalid(`Unsupported protocol version '${version}'; this renderer speaks ${L.version}.`, path + "/version");
    const keys = Object.keys(message).filter((k) => k !== "version");
    for (const k of keys) {
      if (LEGACY.has(k)) invalid(`action '${k}' is not supported in protocol version ${L.version}.`, path + "/" + k);
      if (!KINDS.includes(k)) invalid(`Unknown message key '${k}'.`, path + "/" + Pointer.escape(k));
    }
    if (keys.length > 1) invalid("Message contains multiple conflicting update actions.", path);
    if (!keys.length) invalid("A message needs one of " + KINDS.join(", ") + ".", path);
    const kind = keys[0], body = message[kind];
    if (!isObject(body)) invalid(`"${kind}" must be an object.`, path + "/" + kind);
    if (SURFACE_KINDS.has(kind)) {
      if (typeof get(body, "surfaceId") !== "string") invalid("surfaceId must be a string.", path + "/" + kind + "/surfaceId");
      if (!body.surfaceId) invalid("surfaceId must not be empty.", path + "/" + kind + "/surfaceId");
    }
    return { kind, body, surfaceId: asString(get(body, "surfaceId")) ?? "" };
  }
  const messageList = (batch) => (Array.isArray(batch) ? batch : isObject(batch) && Array.isArray(get(batch, "messages")) && !has(batch, "version") ? batch.messages : batch === undefined || batch === null ? [] : [clone(batch)]);
  /** Applies agent messages all or nothing. `lookup(id)` gives a surface or null. Returns { changes, errors, replies };
      changes are { surfaceId, kind: "Created" | "Updated" | "Deleted", state }. */
  function applyBatch(messages, lookup, catalogs, options) {
    const strict = !options || options.strict !== false, culture = options && options.culture;
    const working = new Map(), order = [], definedAt = new Map(), replies = [];
    const getS = (id) => (working.has(id) ? working.get(id) : lookup(id) || null);
    const putS = (id, s) => { if (!working.has(id)) order.push(id); working.set(id, s); };
    const pathOf = (surface, component) => definedAt.get(surface + "\u0000" + component) ?? null;
    function components(state, list, path) {
      if (!Array.isArray(list)) invalid("components must be a list.", path);
      const surfaceCatalog = catalogs.find(state.catalogId), merged = state.components.slice(), seen = new Set();
      list.forEach((raw, j) => {
        const p = path + "/" + j;
        checkComponent(raw, catalogs, surfaceCatalog, strict, p);
        const c = clone(raw), id = c.id;
        if (seen.has(id)) fail("Integrity", `Duplicate component id '${id}' in one message.`, p + "/id");
        seen.add(id);
        const i = merged.findIndex((x) => x.id === id);
        if (i >= 0) merged[i] = c; else merged.push(c);
        definedAt.set(state.surfaceId + "\u0000" + id, p);
      });
      checkComponents(merged, path);
      checkTopology(merged, catalogs, surfaceCatalog, strict, (id) => pathOf(state.surfaceId, id) ?? path);
      return state.with(merged, state.data);
    }
    function create(id, body, path) {
      if (getS(id)) fail("Integrity", `Surface '${id}' already exists.`, path + "/surfaceId");
      for (const k of Object.keys(body)) {
        const p = path + "/" + Pointer.escape(k);
        if (k === "inlineCatalogs" || k === "catalog") invalid("Catalogs sent by an agent are not accepted; use a catalog this renderer lists.", p);
        if (k === "theme") invalid("createSurface has no theme in protocol 1.0.", p);
        if (!CREATE_KEYS.has(k)) invalid(`createSurface may not have the key '${k}'.`, p);
      }
      let catalogId = null;
      if (has(body, "catalogId")) {
        catalogId = asString(body.catalogId);
        if (catalogId === null) invalid("catalogId must be a string.", path + "/catalogId");
        const catalog = catalogs.find(catalogId);
        if (!catalog) fail("Catalog", `Catalog not found: ${catalogId}`, path + "/catalogId");
        if (catalog.protocolVersion !== L.version) fail("Catalog", `Catalog '${catalogId}' is for protocol version ${catalog.protocolVersion}, not ${L.version}.`, path + "/catalogId");
      }
      let send = false;
      if (has(body, "sendDataModel")) { if (typeof body.sendDataModel !== "boolean") invalid("sendDataModel must be true or false.", path + "/sendDataModel"); send = body.sendDataModel; }
      let metadata = null;
      if (has(body, "metadata")) { checkMetadata(body.metadata, path + "/metadata"); metadata = clone(body.metadata); }
      let data = {};
      if (has(body, "dataModel") && body.dataModel !== null) {
        if (!isObject(body.dataModel)) fail("Data", "dataModel must be an object.", path + "/dataModel");
        data = clone(body.dataModel);
        checkData(data, path + "/dataModel");
      }
      let state = new Surface(id, catalogId, send, metadata, [], data);
      if (has(body, "components") && body.components !== null) state = components(state, body.components, path + "/components");
      putS(id, state);
    }
    function dataUpdate(state, body, path) {
      for (const k of Object.keys(body)) if (k !== "surfaceId" && k !== "path" && k !== "value") invalid(`updateDataModel may not have the key '${k}'.`, path + "/" + Pointer.escape(k));
      let dataPath = "/";
      if (has(body, "path")) { dataPath = asString(body.path); if (dataPath === null) invalid("path must be a string.", path + "/path"); }
      try {
        const data = Pointer.set(clone(state.data), dataPath, clone(get(body, "value")));
        if (!isObject(data)) fail("Data", "The data model root must be an object.");
        checkData(data);
        return data;
      } catch (e) {
        if (!(e instanceof Fault)) throw e;
        throw new Fault(at(e.error, null, path + "/value"));
      }
    }
    function run(env, path) {
      const { body, surfaceId: id } = env;
      switch (env.kind) {
        case "createSurface": create(id, body, path); break;
        case "updateComponents": {
          const current = getS(id) || fail("Integrity", `Surface '${id}' does not exist; send createSurface first.`, path + "/surfaceId");
          for (const k of Object.keys(body)) if (k !== "surfaceId" && k !== "components") invalid(`updateComponents may not have the key '${k}'.`, path + "/" + Pointer.escape(k));
          if (!has(body, "components")) invalid("updateComponents needs components.", path);
          putS(id, components(current, body.components, path + "/components"));
          break;
        }
        case "updateDataModel": {
          const target = getS(id) || fail("Integrity", `Surface '${id}' does not exist; send createSurface first.`, path + "/surfaceId");
          putS(id, target.withData(dataUpdate(target, body, path)));
          break;
        }
        case "deleteSurface": if (getS(id)) putS(id, null); break;
        case "callRendererFunction":
          replies.push({ version: L.version, rendererFunctionResponse: { functionCallId: asString(get(body, "functionCallId")) ?? "", error: { code: "INVALID_FUNCTION_CALL", message: "This renderer does not run functions an agent calls." } } });
          break;
        default:
          replies.push(errorMessage(mkErr("InvalidFunctionCall", "This renderer makes no agent function calls, so no response belongs to it.", null, null, asString(get(body, "functionCallId")) ?? "")));
      }
    }
    function checkResolved(state) {
      const tree = state.resolve(catalogs, culture);
      if (tree.error) throw new Fault({ ...tree.error, kind: tree.error.kind === "Recursion" ? "Recursion" : "Validation" });
      for (const n of tree.nodes) {
        if (!n.error) continue;
        const p = pathOf(state.surfaceId, n.componentId);
        throw new Fault({ ...n.error, kind: n.error.kind === "Catalog" ? "Catalog" : "Validation", path: p === null ? n.error.path : p + (n.error.path ?? "") });
      }
    }
    let surface = null;
    try {
      const list = messageList(messages);
      list.forEach((m, i) => {
        const env = readEnvelope(m, "/" + i);
        surface = env.kind === "callRendererFunction" || env.kind === "agentFunctionResponse" ? null : env.surfaceId;
        run(env, "/" + i + "/" + env.kind);
      });
      for (const id of order) { surface = id; const s = working.get(id); if (s) checkResolved(s); }
    } catch (e) {
      if (!(e instanceof Fault)) throw e;
      return { changes: [], errors: [at(e.error, surface, null)], replies };
    }
    const changes = [];
    for (const id of order) {
      const after = working.get(id), existed = !!lookup(id);
      if (!after && existed) changes.push({ surfaceId: id, kind: "Deleted", state: null });
      else if (after) changes.push({ surfaceId: id, kind: existed ? "Updated" : "Created", state: after });
    }
    return { changes, errors: [], replies };
  }

  return {
    limits: L, BASIC_ID, BOARD_ID, Fault, codeOf, errorJson, errorMessage, kindOf, clone, deepEquals, toText, Pointer, Urls, Catalog, CatalogSet,
    parseTemplate, formatTemplate, call, resolve, toBool, toValidationResult, invoke: (name, args, scope) => Fn.invoke(name, args, scope),
    resolveAction, actionMessage, buildTree, Surface, applyBatch, normalizeHex, regexReason: (p) => Rx.analyze(p).reason || null,
    /** A scope for evaluating outside a tree (the vectors' function and action cases). */
    scope: (data, catalogs, catalog, more) => ({ data, catalogs, catalog, path: "", index: null, userActivation: false, checkArgs: false, culture: null, ...more }),
  };
})();
