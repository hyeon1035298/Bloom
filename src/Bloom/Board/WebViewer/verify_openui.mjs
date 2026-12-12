// The OpenUI Lang conformance fixtures (third_party/OpenUI/fixtures/1.0) against the live cards' JS core as
// viewer.html carries it, by the rules of the C# fixture runner: all Level 1 cases (program, streaming, editing,
// validation) and the Level 2 cases (interactions.json, with minimal Form, field and Button test renderers), less the
// ones Board/OpenUi/Vectors/skips.json leaves out with a reason. The same runner takes Bloom's own vectors
// (Board/OpenUi/Vectors/bloom-board) with Bloom's library and its function, none skipped. verify_viewer.mjs runs both;
// `node verify_openui.mjs` runs them alone and prints one line per failure and a summary (exit 0 only when every
// case not skipped passes).
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import { isDeepStrictEqual } from "node:util";
import vm from "node:vm";

const HERE = dirname(fileURLToPath(import.meta.url));
const DEFAULT_FIXTURES = join(HERE, "..", "..", "..", "..", "third_party", "OpenUI", "fixtures", "1.0");
const DEFAULT_SKIPS = join(HERE, "..", "OpenUi", "Vectors", "skips.json");
const DEFAULT_VECTORS = join(HERE, "..", "OpenUi", "Vectors", "bloom-board");

/** What the fixtures' test library says about its components, as the C# runner's test traits do. */
const TEST_TRAITS = {
  forms: { Form: "name" },
  fields: { Input: { name: "name", value: "value" }, Select: { name: "name", value: "value" } },
  actions: { Button: { action: "action", label: "label", defaultToAssistant: true } },
};

/** The core as viewer.html carries it (62-openui-core.js up to the next file), run in this process. */
export function loadOpenUi(html) {
  const core = html.indexOf("/* ---- 62-openui-core.js ---- */"), next = html.indexOf("\n/* ---- ", core + 10);
  if (core < 0 || next < 0) throw new Error("viewer.html holds no OpenUI core");
  return new vm.Script(`(() => {\n"use strict";\n${html.slice(core, next)}\nreturn OpenUi;\n})()`, {
    filename: "viewer.html#openui",
  }).runInThisContext();
}

/** The core with Bloom's library and its function, as viewer.html carries them: { OpenUi, LiveCardLibrary }. */
export function loadBloomOpenUi(html) {
  const section = (marker) => {
    const start = html.indexOf(marker), end = html.indexOf("\n/* ---- ", start + 10);
    if (start < 0 || end < 0) throw new Error(`viewer.html holds no ${marker}`);
    return html.slice(start, end);
  };
  return new vm.Script(
    `(() => {\n"use strict";\n${section("/* ---- OPENUI_LIBRARY from Board/OpenUi/Library ---- */")}\n${section("/* ---- 61-livecard-library.js ---- */")}\n${section("/* ---- 62-openui-core.js ---- */")}\nreturn { OpenUi, LiveCardLibrary };\n})()`,
    { filename: "viewer.html#bloom-openui" },
  ).runInThisContext();
}

const json = (v) => (v === undefined ? null : JSON.parse(JSON.stringify(v)));
const same = (a, b) => isDeepStrictEqual(json(a), json(b));
const asSet = (xs) => (Array.isArray(xs) ? [...new Set(xs)].sort() : xs);

/** Greedy multiset matching where entries listing more keys claim matches first. */
function claims(expected, actual) {
  const pool = [...actual];
  return [...expected]
    .sort((a, b) => Object.keys(b).length - Object.keys(a).length)
    .every((exp) => {
      const idx = pool.findIndex((act) =>
        Object.entries(exp).every(([k, v]) => same(v, act[k] ?? null)),
      );
      if (idx === -1) return false;
      pool.splice(idx, 1);
      return true;
    });
}

const COMPARE = {
  root: same,
  errors: (w, g) => Array.isArray(w) && Array.isArray(g) && w.length === g.length && claims(w, g),
  unresolved: (w, g) => same(asSet(w), asSet(g)),
  orphans: (w, g) => same(asSet(w), asSet(g)),
  incomplete: same,
  state: same,
  statements: same,
  errorObjects: (w, g) => Array.isArray(w) && Array.isArray(g) && claims(w, g),
};
const OPTIONAL_KEYS = new Set(["state", "statements", "errorObjects"]);

function compareExpected(expected, actual) {
  const diffs = [];
  for (const [key, ok] of Object.entries(COMPARE)) {
    if (!(key in expected) && OPTIONAL_KEYS.has(key)) continue;
    if (!ok(expected[key], actual[key])) {
      diffs.push(`${key}: expected ${JSON.stringify(expected[key])}, got ${JSON.stringify(actual[key])}`);
    }
  }
  return diffs;
}

function listSubdirs(dir) {
  return readdirSync(dir, { withFileTypes: true })
    .filter((d) => d.isDirectory())
    .map((d) => d.name)
    .sort();
}

/** Minimal test renderer for the forms, fields and buttons the traits name, keyed by statementId. */
function mountTestHandlers(OpenUi, session, traits) {
  const clicks = new Map();
  const inputs = new Map();
  const has = (table, type) => Object.prototype.hasOwnProperty.call(table ?? {}, type);

  function visit(node, formName) {
    if (Array.isArray(node)) {
      for (const item of node) visit(item, formName);
      return;
    }
    if (!OpenUi.isNode(node)) return;
    const p = node.props;
    const id = node.statementId;

    if (has(traits.forms, node.type)) {
      const nextForm = p[traits.forms[node.type]] ?? formName;
      for (const v of Object.values(p)) visit(v, nextForm);
      return;
    }
    if (has(traits.fields, node.type)) {
      const trait = traits.fields[node.type];
      if (id) {
        inputs.set(id, (value) => {
          if (OpenUi.isBinding(p[trait.value])) session.setBinding(p[trait.value], value);
          else session.setField(formName, p[trait.name], value, node.type.toLowerCase());
        });
      }
      return;
    }
    if (has(traits.actions, node.type)) {
      if (id) clicks.set(id, () => session.trigger(node));
      return;
    }
    for (const v of Object.values(p)) visit(v, formName);
  }

  visit(session.root, undefined);
  return { clicks, inputs };
}

function runLevel1Case(OpenUi, library, id, files, skipMap) {
  if (files["validation.json"]) {
    const { cases } = JSON.parse(files["validation.json"]);
    return cases.flatMap(({ rules, value, valid }, i) => {
      const err = OpenUi.validate(value, rules);
      const actualValid = err === null;
      return actualValid === valid
        ? []
        : [`case ${i} ${JSON.stringify(rules)} ${JSON.stringify(value)}: expected valid=${valid}, got error=${JSON.stringify(err)}`];
    });
  }

  const expected = JSON.parse(files["expected.json"]);

  if (files["chunks.json"]) {
    const chunks = JSON.parse(files["chunks.json"]);
    const stream = OpenUi.stream(library);
    for (let i = 0; i < chunks.length; i++) {
      stream.push(chunks[i], i === chunks.length - 1);
    }
    const streamedActual = stream.open().summarize();
    const batchActual = OpenUi.open(library, chunks.join("")).summarize();
    return [
      ...compareExpected(expected, streamedActual).map((d) => `streamed ${d}`),
      ...compareExpected(expected, batchActual).map((d) => `batch ${d}`),
    ];
  }

  if (files["patch.oui"] !== undefined) {
    const merged = OpenUi.merge(files["input.oui"], files["patch.oui"]);
    const statements = merged
      .split("\n")
      .flatMap((line) => {
        const m = /^(\$?\w+)\s*=(?!=)/.exec(line);
        return m ? [m[1]] : [];
      });
    const actual = { ...OpenUi.open(library, merged).summarize(), statements };
    return compareExpected(expected, actual);
  }

  const session = OpenUi.open(library, files["input.oui"]);
  const diffs = compareExpected(expected, session.summarize());

  if (id.includes("-roundtrip-") && !skipMap.has(`${id}#roundtrip`)) {
    if (typeof OpenUi.serialize !== "function") {
      diffs.push("roundtrip: OpenUi.serialize is not implemented");
    } else if (session.root) {
      const serialized = OpenUi.serialize(session.root, library);
      const reparsed = OpenUi.open(library, serialized).summarize().root;
      if (!same(reparsed, expected.root)) {
        diffs.push(`roundtrip: expected ${JSON.stringify(expected.root)}, got ${JSON.stringify(reparsed)}`);
      }
    }
  }

  return diffs;
}

function runLevel2Case(OpenUi, library, traits, programText, interactionSpec) {
  const { interactions: steps, expected } = interactionSpec;
  const session = OpenUi.open(library, programText);
  const events = [];
  const toolCalls = [];
  const diffs = [];

  for (let i = 0; i < steps.length; i++) {
    const step = steps[i];
    if ("tool" in step) continue;

    const { clicks, inputs } = mountTestHandlers(OpenUi, session, traits);
    if ("type" in step) {
      const [id, text] = step.type;
      const handler = inputs.get(id);
      if (!handler) {
        diffs.push(`step ${i}: no field rendered for "${id}"`);
        break;
      }
      handler(text);
    } else if ("click" in step) {
      const id = step.click;
      const handler = clicks.get(id);
      if (!handler) {
        diffs.push(`step ${i}: no Button rendered for "${id}"`);
        break;
      }
      const res = handler();
      events.push(...res.events);
    }
  }

  const wantEvents = expected.events ?? [];
  const eventsOk =
    wantEvents.length === events.length &&
    wantEvents.every((want, k) =>
      Object.entries(want).every(([key, val]) => same(val, events[k][key])),
    );
  if (!eventsOk) {
    diffs.push(`events: expected ${JSON.stringify(wantEvents)}, got ${JSON.stringify(json(events))}`);
  }

  for (const [key, val] of Object.entries(expected.state ?? {})) {
    const got = session.getState(key);
    if (!same(val, got)) {
      diffs.push(`state ${key}: expected ${JSON.stringify(val)}, got ${JSON.stringify(got)}`);
    }
  }

  // Bloom's extension: the tree as it renders after the last step.
  if (expected.root !== undefined && !same(expected.root, session.summarize().root)) {
    diffs.push(`root: expected ${JSON.stringify(expected.root)}, got ${JSON.stringify(session.summarize().root)}`);
  }

  if (expected.toolCalls !== undefined && !same(expected.toolCalls, toolCalls)) {
    diffs.push(`toolCalls: expected ${JSON.stringify(expected.toolCalls)}, got ${JSON.stringify(toolCalls)}`);
  }

  return diffs;
}

/** Runs every case with the core `OpenUi`: { level1Passed, level1Total, level2Passed, level2Total, failures, skipped }. */
export function runFixtures(OpenUi, fixturesPath = DEFAULT_FIXTURES, skipsPath = DEFAULT_SKIPS) {
  const fixturesDir = resolve(fixturesPath);
  const skipsData = skipsPath && existsSync(resolve(skipsPath))
    ? JSON.parse(readFileSync(resolve(skipsPath), "utf8"))
    : { skips: [] };

  const skipMap = new Map();
  for (const s of skipsData.skips ?? []) {
    skipMap.set(`${s.case}#${s.level}`, s.reason);
  }

  const libraryJson = JSON.parse(readFileSync(join(fixturesDir, "library.json"), "utf8"));
  const library = OpenUi.loadLibrary(libraryJson, {
    Upper: ({ text }) => String(text ?? "").toUpperCase(),
  });
  return runCases(OpenUi, library, TEST_TRAITS, fixturesDir, skipMap);
}

/** Runs Bloom's vectors with Bloom's library and function (`loadBloomOpenUi`), none skipped; the core must also leave Object.prototype as it was. */
export function runBloomVectors({ OpenUi, LiveCardLibrary }, vectorsPath = DEFAULT_VECTORS) {
  const prototypeBefore = Object.getOwnPropertyNames(Object.prototype).sort();
  const library = OpenUi.loadLibrary(LiveCardLibrary.spec, LiveCardLibrary.functions);
  const result = runCases(OpenUi, library, LiveCardLibrary.spec.traits, resolve(vectorsPath), new Map());
  if (!same(prototypeBefore, Object.getOwnPropertyNames(Object.prototype).sort())) {
    result.failures.push("FAIL [prototype]: Object.prototype gained or lost keys while the vectors ran");
  }
  return result;
}

function runCases(OpenUi, library, traits, fixturesDir, skipMap) {
  let level1Total = 0;
  let level1Passed = 0;
  let level2Total = 0;
  let level2Passed = 0;
  const failures = [];
  const skipped = [];

  for (const area of listSubdirs(fixturesDir)) {
    for (const name of listSubdirs(join(fixturesDir, area))) {
      const id = `${area}/${name}`;
      const caseDir = join(fixturesDir, area, name);
      const files = Object.fromEntries(
        readdirSync(caseDir)
          .filter((f) => !f.endsWith(".md"))
          .map((f) => [f, readFileSync(join(caseDir, f), "utf8")]),
      );

      level1Total++;
      if (skipMap.has(`${id}#program`)) {
        skipped.push({ case: id, level: "program", reason: skipMap.get(`${id}#program`) });
      } else {
        if (id.includes("-roundtrip-") && skipMap.has(`${id}#roundtrip`)) {
          skipped.push({ case: id, level: "roundtrip", reason: skipMap.get(`${id}#roundtrip`) });
        }
        try {
          const diffs = runLevel1Case(OpenUi, library, id, files, skipMap);
          if (diffs.length === 0) level1Passed++;
          else failures.push(`FAIL [level 1] ${id}: ${diffs.join(" | ")}`);
        } catch (e) {
          failures.push(`FAIL [level 1] ${id}: threw ${e instanceof Error ? e.message : String(e)}`);
        }
      }

      if (files["interactions.json"]) {
        level2Total++;
        if (skipMap.has(`${id}#interaction`)) {
          skipped.push({ case: id, level: "interaction", reason: skipMap.get(`${id}#interaction`) });
        } else {
          try {
            const diffs = runLevel2Case(
              OpenUi,
              library,
              traits,
              files["input.oui"],
              JSON.parse(files["interactions.json"]),
            );
            if (diffs.length === 0) level2Passed++;
            else failures.push(`FAIL [level 2] ${id}: ${diffs.join(" | ")}`);
          } catch (e) {
            failures.push(`FAIL [level 2] ${id}: threw ${e instanceof Error ? e.message : String(e)}`);
          }
        }
      }
    }
  }

  return { level1Passed, level1Total, level2Passed, level2Total, failures, skipped };
}

const isMain = process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url));
if (isMain) {
  const html = readFileSync(join(HERE, "viewer.html"), "utf8");
  const suites = [
    ["OpenUI fixtures", runFixtures(loadOpenUi(html), process.argv[2] || DEFAULT_FIXTURES, process.argv[3] || DEFAULT_SKIPS)],
    ["Bloom vectors", runBloomVectors(loadBloomOpenUi(html), process.argv[4] || DEFAULT_VECTORS)],
  ];
  for (const [name, result] of suites) {
    for (const line of result.failures) console.log(line);
    console.log(`${name}: level 1 ${result.level1Passed}/${result.level1Total}, level 2 ${result.level2Passed}/${result.level2Total}`);
    for (const s of result.skipped) {
      console.log(`skipped [${s.level}] ${s.case}: ${s.reason}`);
    }
  }
  process.exitCode = suites.every(([, result]) => result.failures.length === 0) ? 0 : 1;
}
