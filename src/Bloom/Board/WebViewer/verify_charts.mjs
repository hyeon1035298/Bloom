// The live cards' chart and table layout vectors (Board/Charts/Vectors, which the C# Board.Charts is held to too)
// against 63-livecard-charts.js as viewer.html carries it, with the library data it reads its limits from. Runs it in
// a clean VM context (no DOM, timers or Node globals), checks that outputs hold only plain numbers, booleans,
// strings, arrays and objects, compares angle-derived numbers to 2 decimal places (|a - b| <= 0.01) and all other
// numbers exactly. `node verify_charts.mjs` prints any failures and a summary and exits 0 only when all cases pass.
import { readdirSync, readFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";
import vm from "node:vm";

const HERE = dirname(fileURLToPath(import.meta.url));
const DEFAULT_VECTORS = join(HERE, "..", "Charts", "Vectors");
const ANGLE_TOLERANCE = 0.01;

/** The OPENUI_LIBRARY data and 63-livecard-charts.js out of viewer.html, run in an isolated VM context. */
export function loadLiveCardCharts(html) {
  const section = (head) => {
    const from = html.indexOf(`/* ---- ${head}`), to = html.indexOf("\n/* ---- ", from + 10);
    if (from < 0 || to < 0) throw new Error(`viewer.html holds no ${head}`);
    return html.slice(from, to);
  };
  const context = vm.createContext(Object.create(null));
  const wrapped = `(() => {\n"use strict";\n${section("OPENUI_LIBRARY")}\n${section("63-livecard-charts.js")}\nreturn LiveCardCharts;\n})()`;
  return new vm.Script(wrapped, { filename: "viewer.html#charts" }).runInContext(context);
}

/** Builds a (text) => width callback from a declarative vector textWidth object ({ perChar, widePerChar? }). */
export function makeMeasureText(model) {
  const perChar = model && typeof model.perChar === "number" ? model.perChar : 6;
  const widePerChar = model && typeof model.widePerChar === "number" ? model.widePerChar : perChar;
  return (text) => {
    const str = String(text ?? "");
    let total = 0;
    for (let i = 0; i < str.length; i++) {
      total += str.charCodeAt(i) > 0x7f ? widePerChar : perChar;
    }
    return total;
  };
}

const PIE_ANGLE_KEYS = new Set([
  "startX", "startY", "endX", "endY",
  "innerStartX", "innerStartY", "innerEndX", "innerEndY",
]);
const RADIAL_ANGLE_KEYS = new Set([
  "startX", "startY", "endX", "endY", "trackEndX", "trackEndY",
]);
const RADAR_AXIS_KEYS = new Set(["x", "y", "labelX", "labelY"]);
const XY_KEYS = new Set(["x", "y"]);

/** Returns true iff `path` holds a coordinate computed from trigonometric angle projection. */
export function isAngleDerivedPath(kind, path) {
  if (kind === "pieChart") {
    return path.length === 3 && path[0] === "slices" && typeof path[1] === "number" && PIE_ANGLE_KEYS.has(path[2]);
  }
  if (kind === "radialChart") {
    return path.length === 3 && path[0] === "rings" && typeof path[1] === "number" && RADIAL_ANGLE_KEYS.has(path[2]);
  }
  if (kind === "radarChart") {
    if (path.length === 3 && path[0] === "axes" && typeof path[1] === "number" && RADAR_AXIS_KEYS.has(path[2])) {
      return true;
    }
    if (path.length === 5 && path[0] === "rings" && typeof path[1] === "number" && path[2] === "points" && typeof path[3] === "number" && XY_KEYS.has(path[4])) {
      return true;
    }
    if (path.length === 5 && path[0] === "series" && typeof path[1] === "number" && path[2] === "vertices" && typeof path[3] === "number" && XY_KEYS.has(path[4])) {
      return true;
    }
  }
  return false;
}

function formatPath(path) {
  if (path.length === 0) return "$";
  let out = "$";
  for (const part of path) {
    out += typeof part === "number" ? `[${part}]` : `.${part}`;
  }
  return out;
}

/** Ensures actual output contains strictly finite non-negative-zero numbers, booleans, strings, arrays, and plain objects. */
function checkAllowedTypes(value, path, issues) {
  if (typeof value === "number") {
    if (!Number.isFinite(value)) issues.push(`${formatPath(path)}: non-finite number ${String(value)}`);
    else if (Object.is(value, -0)) issues.push(`${formatPath(path)}: negative zero -0 is not allowed`);
    return;
  }
  if (typeof value === "boolean" || typeof value === "string") return;
  if (value === null || value === undefined) {
    issues.push(`${formatPath(path)}: ${String(value)} is not allowed in output`);
    return;
  }
  if (Array.isArray(value)) {
    for (let i = 0; i < value.length; i++) {
      checkAllowedTypes(value[i], [...path, i], issues);
    }
    return;
  }
  if (typeof value === "object") {
    for (const k of Object.keys(value)) {
      checkAllowedTypes(value[k], [...path, k], issues);
    }
    return;
  }
  issues.push(`${formatPath(path)}: unsupported type ${typeof value}`);
}

function compareValues(kind, expected, actual, path, diffs) {
  if (diffs.length >= 8) return;
  if (typeof expected === "number" && typeof actual === "number") {
    if (isAngleDerivedPath(kind, path)) {
      if (!Number.isFinite(actual) || Math.abs(expected - actual) > ANGLE_TOLERANCE) {
        diffs.push(`${formatPath(path)}: expected ~${expected} (±${ANGLE_TOLERANCE}), got ${actual}`);
      }
    } else if (!Object.is(expected, actual)) {
      diffs.push(`${formatPath(path)}: expected ${expected}, got ${actual}`);
    }
    return;
  }
  if (typeof expected !== typeof actual || Array.isArray(expected) !== Array.isArray(actual)) {
    diffs.push(`${formatPath(path)}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
    return;
  }
  if (expected === null || typeof expected !== "object") {
    if (!Object.is(expected, actual)) {
      diffs.push(`${formatPath(path)}: expected ${JSON.stringify(expected)}, got ${JSON.stringify(actual)}`);
    }
    return;
  }
  if (Array.isArray(expected)) {
    if (expected.length !== actual.length) {
      diffs.push(`${formatPath(path)}.length: expected ${expected.length}, got ${actual.length}`);
      return;
    }
    for (let i = 0; i < expected.length; i++) {
      compareValues(kind, expected[i], actual[i], [...path, i], diffs);
    }
    return;
  }
  const expKeys = Object.keys(expected).sort();
  const actKeys = Object.keys(actual).sort();
  if (expKeys.length !== actKeys.length || expKeys.some((k, i) => k !== actKeys[i])) {
    diffs.push(`${formatPath(path)} keys: expected [${expKeys.join(", ")}], got [${actKeys.join(", ")}]`);
    return;
  }
  for (const k of expKeys) {
    compareValues(kind, expected[k], actual[k], [...path, k], diffs);
  }
}

function executeCase(LiveCardCharts, kind, input) {
  if (kind === "numbers") {
    if (input.mode === "percent") {
      return input.total === undefined
        ? LiveCardCharts.numbers.percent(input.part)
        : LiveCardCharts.numbers.percent(input.part, input.total);
    }
    return LiveCardCharts.numbers.value(input.value);
  }
  if (kind === "scale") {
    if (input.mode === "nice") {
      return input.targetSteps === undefined
        ? LiveCardCharts.scale.nice(input.low, input.high)
        : LiveCardCharts.scale.nice(input.low, input.high, input.targetSteps);
    }
    if (input.mode === "fit") {
      return input.targetSteps === undefined
        ? LiveCardCharts.scale.fit(input.values)
        : LiveCardCharts.scale.fit(input.values, input.targetSteps);
    }
    return input.targetSteps === undefined
      ? LiveCardCharts.scale.fromZero(input.values)
      : LiveCardCharts.scale.fromZero(input.values, input.targetSteps);
  }
  const fn = LiveCardCharts.layout[kind];
  if (typeof fn !== "function") {
    throw new Error(`Unknown layout kind "${kind}"`);
  }
  return fn(input.args, input.width, makeMeasureText(input.textWidth));
}

export function runChartVectors(LiveCardCharts, vectorsDir = DEFAULT_VECTORS) {
  const dir = resolve(vectorsDir);
  const files = readdirSync(dir)
    .filter((f) => f.endsWith(".json"))
    .sort();

  const perFile = [];
  const failures = [];
  let totalPassed = 0;
  let totalCases = 0;

  for (const file of files) {
    const spec = JSON.parse(readFileSync(join(dir, file), "utf8"));
    const kind = spec.kind;
    const cases = Array.isArray(spec.cases) ? spec.cases : [];
    let filePassed = 0;

    for (const c of cases) {
      totalCases += 1;
      try {
        const actual = executeCase(LiveCardCharts, kind, c.input);
        const diffs = [];
        checkAllowedTypes(actual, [], diffs);
        compareValues(kind, c.expected, actual, [], diffs);
        if (diffs.length === 0) {
          filePassed += 1;
          totalPassed += 1;
        } else {
          failures.push(`FAIL ${file} [${c.name}]: ${diffs.join(" | ")}`);
        }
      } catch (err) {
        failures.push(`FAIL ${file} [${c.name}]: threw ${err instanceof Error ? err.message : String(err)}`);
      }
    }
    perFile.push({ file, kind, passed: filePassed, total: cases.length });
  }

  return { files: perFile, totalPassed, totalCases, failures };
}

const isMain = process.argv[1] && resolve(process.argv[1]) === resolve(fileURLToPath(import.meta.url));
if (isMain) {
  const vectorsDir = resolve(process.argv[2] || DEFAULT_VECTORS);
  const charts = loadLiveCardCharts(readFileSync(join(HERE, "viewer.html"), "utf8"));
  const result = runChartVectors(charts, vectorsDir);

  for (const line of result.failures) {
    console.log(line);
  }
  for (const f of result.files) {
    console.log(`${f.file} (${f.kind}): ${f.passed}/${f.total}`);
  }
  console.log(`total: ${result.totalPassed}/${result.totalCases} passed across ${result.files.length} files`);
  process.exitCode = result.failures.length === 0 && result.totalCases > 0 ? 0 : 1;
}
