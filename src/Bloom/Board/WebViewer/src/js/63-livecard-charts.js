// Live cards: pure chart-and-table scale, layout, and number formatting math, matching Bloom.Board.Charts (C#).
// Zero dependencies, no dynamic code generation, no network, no timers, and no DOM access, so it runs
// identically under a browser nonce CSP and inside Node vm.Script.
//
// Public API (LiveCardCharts):
//   LiveCardCharts.limits                                      traits.limits of bloom-board.library.json (OPENUI_LIBRARY)
//   LiveCardCharts.numbers.value(n)                            formats finite numbers (integers with commas, others <= 2 decimals)
//   LiveCardCharts.numbers.percent(part, total?)               formats part / total * 100 rounded to a whole-number percentage
//   LiveCardCharts.scale.nice(low, high, targetSteps?)         nice axis ticks with steps of 1, 2, or 5 * 10^k
//   LiveCardCharts.scale.fromZero(values, targetSteps?)        zero-anchored nice axis scale for bars, stacked areas, and radar
//   LiveCardCharts.scale.fit(values, targetSteps?)             range-fitted nice axis scale for lines and scatter plots
//   LiveCardCharts.layout.barChart(args, width, measureText)
//   LiveCardCharts.layout.horizontalBarChart(args, width, measureText)
//   LiveCardCharts.layout.lineChart(args, width, measureText)
//   LiveCardCharts.layout.areaChart(args, width, measureText)
//   LiveCardCharts.layout.pieChart(args, width, measureText)
//   LiveCardCharts.layout.singleStackedBarChart(args, width, measureText)
//   LiveCardCharts.layout.radialChart(args, width, measureText)
//   LiveCardCharts.layout.radarChart(args, width, measureText)
//   LiveCardCharts.layout.scatterChart(args, width, measureText)
//   LiveCardCharts.layout.table(args, width, measureText)
const LiveCardCharts = (() => {
  "use strict";

  // the table and chart limits of Bloom's library (traits.limits), the one place they are kept
  const LIMITS = Object.freeze({ ...OPENUI_LIBRARY.traits.limits });

  const COLOR_RING = 6, BAR_RADIUS = 4, MARK_GAP = 2;
  const STEP_MANTISSAS = [1, 2, 5], DEG_TO_RAD = Math.PI / 180;

  const isNum = (v) => typeof v === "number" && Number.isFinite(v);
  const cleanZero = (n) => (n === 0 ? 0 : n);
  const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
  const safeWidth = (w) => (isNum(w) && w > 0 ? cleanZero(w) : 1);

  /** Unwraps OpenUiNode objects ({ type, props }) or returns plain DTO objects as-is. */
  function unwrap(v) {
    if (v !== null && typeof v === "object" && !Array.isArray(v) && typeof v.type === "string" && v.props && typeof v.props === "object") {
      return v.props;
    }
    return v && typeof v === "object" && !Array.isArray(v) ? v : {};
  }

  /** Resolves either a (text) => width callback or a declarative { perChar, widePerChar? } model. */
  function resolveMeasureText(measureText) {
    if (typeof measureText === "function") {
      return (text) => {
        const str = String(text ?? "");
        if (!str) return 0;
        const w = measureText(str);
        return isNum(w) && w >= 0 ? cleanZero(w) : 0;
      };
    }
    const m = measureText && typeof measureText === "object" ? measureText : null;
    const perChar = m && isNum(m.perChar) && m.perChar >= 0 ? m.perChar : 6;
    const widePerChar = m && isNum(m.widePerChar) && m.widePerChar >= 0 ? m.widePerChar : perChar;
    return (text) => {
      const str = String(text ?? "");
      let sum = 0;
      for (let i = 0; i < str.length; i++) sum += str.charCodeAt(i) > 0x7f ? widePerChar : perChar;
      return cleanZero(sum);
    };
  }

  /* ---- numbers (ChartNumbers) ---- */
  function addThousands(digits) {
    if (!/^\d+$/.test(digits)) return digits;
    let out = "";
    for (let i = 0; i < digits.length; i++) {
      if (i > 0 && (digits.length - i) % 3 === 0) out += ",";
      out += digits[i];
    }
    return out;
  }

  function formatValue(v) {
    if (!isNum(v)) return "";
    if (Number.isInteger(v) && Math.abs(v) <= Number.MAX_SAFE_INTEGER) {
      return v === 0 ? "0" : (v < 0 ? "-" : "") + addThousands(String(Math.abs(v)));
    }
    const abs = Math.abs(v);
    if (abs < 1e13) {
      const cents = Math.floor(abs * 100 + 0.5 + 1e-9);
      if (cents === 0) return "0";
      const sign = v < 0 ? "-" : "";
      const head = addThousands(String(Math.floor(cents / 100)));
      const frac = cents % 100;
      if (frac === 0) return sign + head;
      if (frac % 10 === 0) return sign + head + "." + String(frac / 10);
      return sign + head + "." + (frac < 10 ? "0" + String(frac) : String(frac));
    }
    const rounded = Math.round(abs);
    return rounded === 0 ? "0" : (v < 0 ? "-" : "") + addThousands(rounded.toFixed(0));
  }

  function formatPercent(part, total = 1) {
    if (!isNum(part) || !isNum(total)) return "";
    if (total <= 0) return "0%";
    const pct = Math.floor((Math.abs(part) / total) * 100 + 0.5 + 1e-9);
    return pct === 0 ? "0%" : (part < 0 ? "-" : "") + String(pct) + "%";
  }

  const numbers = Object.freeze({ value: formatValue, percent: formatPercent });

  /* ---- scale (ChartScale) ---- */
  function computeStepBounds(low, high, mantissa, exp) {
    if (exp < 0 && exp >= -15) {
      const denom = Math.pow(10, -exp);
      return {
        step: mantissa / denom,
        startIdx: Math.floor((low * denom) / mantissa + 1e-12),
        endIdx: Math.ceil((high * denom) / mantissa - 1e-12),
        denom,
      };
    }
    const step = mantissa * Math.pow(10, exp);
    return { step, startIdx: Math.floor(low / step + 1e-12), endIdx: Math.ceil(high / step - 1e-12), denom: 0 };
  }

  function tickValueAt(idx, mantissa, exp, step, denom) {
    if (idx === 0) return 0;
    if (denom > 0) return cleanZero((idx * mantissa) / denom);
    if (exp >= 0 && exp <= 15) return cleanZero(idx * mantissa * Math.pow(10, exp));
    return cleanZero(idx * step);
  }

  function niceScale(low, high, targetSteps = 4) {
    const stepsWanted = isNum(targetSteps) && targetSteps >= 1 ? Math.max(1, Math.floor(targetSteps)) : 4;
    let lo = isNum(low) ? low : 0, hi = isNum(high) ? high : stepsWanted;
    if (lo > hi) { const tmp = lo; lo = hi; hi = tmp; }
    if (lo === hi) {
      if (lo === 0) hi = stepsWanted;
      else { const pad = Math.abs(lo) * 0.2; lo -= pad; hi += pad; }
    }
    const raw = (hi - lo) / stepsWanted;
    let exp = Math.floor(Math.log10(raw));
    const unit = raw / Math.pow(10, exp);
    let mIdx = unit <= 1 ? 0 : unit <= 2 ? 1 : unit <= 5 ? 2 : (exp += 1, 0);

    let bounds = computeStepBounds(lo, hi, STEP_MANTISSAS[mIdx], exp);
    while (bounds.endIdx - bounds.startIdx > stepsWanted) {
      if (++mIdx >= 3) { mIdx = 0; exp += 1; }
      bounds = computeStepBounds(lo, hi, STEP_MANTISSAS[mIdx], exp);
    }
    const endIdx = bounds.endIdx <= bounds.startIdx ? bounds.startIdx + 1 : bounds.endIdx;
    const mantissa = STEP_MANTISSAS[mIdx], ticks = [];
    for (let i = bounds.startIdx; i <= endIdx; i++) {
      ticks.push(tickValueAt(i, mantissa, exp, bounds.step, bounds.denom));
    }
    return { min: ticks[0], max: ticks[ticks.length - 1], step: cleanZero(bounds.step), ticks };
  }

  function collectFinite(values) {
    const out = [];
    if (Array.isArray(values)) {
      for (let i = 0; i < values.length; i++) if (isNum(values[i])) out.push(cleanZero(values[i]));
    }
    return out;
  }

  function scaleFromZero(values, targetSteps = 4) {
    const stepsWanted = isNum(targetSteps) && targetSteps >= 1 ? Math.max(1, Math.floor(targetSteps)) : 4;
    const finite = collectFinite(values);
    let lo = 0, hi = 0;
    for (let i = 0; i < finite.length; i++) {
      if (finite[i] < lo) lo = finite[i];
      if (finite[i] > hi) hi = finite[i];
    }
    return lo === 0 && hi === 0 ? niceScale(0, stepsWanted, stepsWanted) : niceScale(lo, hi, stepsWanted);
  }

  function scaleFit(values, targetSteps = 4) {
    const stepsWanted = isNum(targetSteps) && targetSteps >= 1 ? Math.max(1, Math.floor(targetSteps)) : 4;
    const finite = collectFinite(values);
    if (finite.length === 0) return niceScale(0, stepsWanted, stepsWanted);
    let lo = finite[0], hi = finite[0];
    for (let i = 1; i < finite.length; i++) {
      if (finite[i] < lo) lo = finite[i];
      if (finite[i] > hi) hi = finite[i];
    }
    if (lo === hi) {
      if (lo === 0) return niceScale(-2, 2, stepsWanted);
      const pad = Math.abs(lo) * 0.2;
      return niceScale(lo - pad, hi + pad, stepsWanted);
    }
    return niceScale(lo, hi, stepsWanted);
  }

  const scale = Object.freeze({ nice: niceScale, fromZero: scaleFromZero, fit: scaleFit });

  /* ---- shared layout helpers (ChartLayout) ---- */
  const cartesianBodyHeight = (w) => clamp(Math.round(w * 0.56), 140, 240);
  const readAxisTitle = (raw) => (typeof raw === "string" && raw.trim().length > 0 ? raw : "");

  function readLabels(rawLabels, limit) {
    if (!Array.isArray(rawLabels)) return [];
    const n = Math.min(limit, rawLabels.length), out = [];
    for (let i = 0; i < n; i++) out.push(String(rawLabels[i] ?? ""));
    return out;
  }

  function readSeriesList(rawSeries, seriesLimit, labelCount) {
    if (!Array.isArray(rawSeries)) return [];
    const count = Math.min(seriesLimit, rawSeries.length), out = [];
    for (let k = 0; k < count; k++) {
      const s = unwrap(rawSeries[k]), rawValues = Array.isArray(s.values) ? s.values : [], vals = [];
      for (let i = 0; i < labelCount; i++) {
        const v = i < rawValues.length ? rawValues[i] : null;
        vals.push(isNum(v) ? cleanZero(v) : null);
      }
      out.push({ category: String(s.category ?? ""), values: vals });
    }
    return out;
  }

  function collectBarScaleInputs(series, labelCount, variant) {
    const out = [];
    if (variant === "stacked") {
      for (let i = 0; i < labelCount; i++) {
        let pos = 0, neg = 0;
        for (let k = 0; k < series.length; k++) {
          const v = series[k].values[i];
          if (v !== null) { if (v >= 0) pos += v; else neg += v; }
        }
        out.push(pos, neg);
      }
    } else {
      for (let k = 0; k < series.length; k++) {
        for (let i = 0; i < labelCount; i++) if (series[k].values[i] !== null) out.push(series[k].values[i]);
      }
    }
    return out;
  }

  function layoutLegend(names, w, measure) {
    if (names.length < 2) return { show: false, height: 0, items: [] };
    let curX = 0, curY = 0;
    const items = [];
    for (let i = 0; i < names.length; i++) {
      const label = names[i], itemWidth = 13 + Math.ceil(measure(label));
      if (curX > 0 && curX + itemWidth > w) { curX = 0; curY += 17; }
      items.push({
        index: i, label, colorIndex: i % COLOR_RING,
        x: cleanZero(curX), y: cleanZero(curY),
        swatchX: cleanZero(curX), swatchY: cleanZero(curY + 3),
        textX: cleanZero(curX + 13), textY: cleanZero(curY + 11),
        width: cleanZero(itemWidth),
      });
      curX += itemWidth + 12;
    }
    return { show: true, height: cleanZero(curY + 20), items };
  }

  function buildAxisLabels(yTitle, xTitle, bodyTop, totalHeight, plotRight) {
    const out = [];
    if (yTitle) out.push({ axis: "y", text: yTitle, x: 0, y: cleanZero(bodyTop + 10), anchor: "start" });
    if (xTitle) out.push({ axis: "x", text: xTitle, x: cleanZero(plotRight), y: cleanZero(totalHeight - 2), anchor: "end" });
    return out;
  }

  function measureLeftTickGutter(ticks, measure) {
    let maxW = 0;
    for (let i = 0; i < ticks.length; i++) {
      const w = Math.ceil(measure(formatValue(ticks[i])));
      if (w > maxW) maxW = w;
    }
    return Math.max(26, maxW + 8);
  }

  function buildYTicks(yScale, plot) {
    const span = yScale.max - yScale.min;
    return yScale.ticks.map((t) => {
      const y = cleanZero(plot.y + plot.height - ((t - yScale.min) / span) * plot.height);
      return { value: t, text: formatValue(t), y, textX: cleanZero(plot.x - 6), textY: cleanZero(y + 3.5), isZero: t === 0 };
    });
  }

  function buildXTicks(xScale, plot) {
    const span = xScale.max - xScale.min, textY = cleanZero(plot.y + plot.height + 13);
    return xScale.ticks.map((t) => {
      const x = cleanZero(plot.x + ((t - xScale.min) / span) * plot.width);
      return { value: t, text: formatValue(t), x, textX: x, textY, isZero: t === 0 };
    });
  }

  function unitTrig(angleDeg) {
    const norm = ((angleDeg % 360) + 360) % 360;
    if (norm === 0) return { cos: 0, sin: -1 };
    if (norm === 90) return { cos: 1, sin: 0 };
    if (norm === 180) return { cos: 0, sin: 1 };
    if (norm === 270) return { cos: -1, sin: 0 };
    const rad = (angleDeg - 90) * DEG_TO_RAD;
    return { cos: Math.cos(rad), sin: Math.sin(rad) };
  }

  function polarPoint(cx, cy, radius, angleDeg) {
    const { cos, sin } = unitTrig(angleDeg);
    return { x: cleanZero(cx + radius * cos), y: cleanZero(cy + radius * sin) };
  }

  function makeRadii(roundedEnd, bw, bh) {
    if (roundedEnd === "top") {
      const r = cleanZero(Math.min(BAR_RADIUS, bw / 2, bh));
      return { topLeft: r, topRight: r, bottomRight: 0, bottomLeft: 0 };
    }
    if (roundedEnd === "bottom") {
      const r = cleanZero(Math.min(BAR_RADIUS, bw / 2, bh));
      return { topLeft: 0, topRight: 0, bottomRight: r, bottomLeft: r };
    }
    if (roundedEnd === "right") {
      const r = cleanZero(Math.min(BAR_RADIUS, bw, bh / 2));
      return { topLeft: 0, topRight: r, bottomRight: r, bottomLeft: 0 };
    }
    if (roundedEnd === "left") {
      const r = cleanZero(Math.min(BAR_RADIUS, bw, bh / 2));
      return { topLeft: r, topRight: 0, bottomRight: 0, bottomLeft: r };
    }
    return { topLeft: 0, topRight: 0, bottomRight: 0, bottomLeft: 0 };
  }

  function pushBarItem(bars, valueLabels, showValueLabels, horizontal, k, i, seriesName, label, v, bx, by, bw, bh, roundedEnd) {
    const barIndex = bars.length, text = formatValue(v);
    bars.push({
      seriesIndex: k, categoryIndex: i, series: seriesName, label,
      value: v, valueText: text, colorIndex: k % COLOR_RING,
      x: bx, y: by, width: bw, height: bh, roundedEnd, radii: makeRadii(roundedEnd, bw, bh),
    });
    if (!showValueLabels) return;
    if (horizontal) {
      valueLabels.push({
        barIndex, text,
        x: cleanZero(v >= 0 ? bx + bw + 5 : bx - 5),
        y: cleanZero(by + bh / 2 + 3.5),
        anchor: v >= 0 ? "start" : "end",
      });
    } else {
      valueLabels.push({
        barIndex, text,
        x: cleanZero(bx + bw / 2),
        y: cleanZero(v >= 0 ? by - 4 : by + bh + 10),
        anchor: "middle",
      });
    }
  }

  function appendStackedCategoryBars(series, labels, i, horizontal, fixedPos, thickness, coordOf, zeroCoord, showValueLabels, bars, valueLabels) {
    const posEntries = [], negEntries = [], zeroEntries = [];
    for (let k = 0; k < series.length; k++) {
      const v = series[k].values[i];
      if (v === null) continue;
      if (v > 0) posEntries.push({ k, v });
      else if (v < 0) negEntries.push({ k, v });
      else zeroEntries.push({ k, v });
    }
    if (posEntries.length === 0 && negEntries.length === 0 && zeroEntries.length > 0) {
      const fk = zeroEntries[0].k;
      if (horizontal) pushBarItem(bars, valueLabels, showValueLabels, true, fk, i, series[fk].category, labels[i], 0, zeroCoord, fixedPos, 0, thickness, "right");
      else pushBarItem(bars, valueLabels, showValueLabels, false, fk, i, series[fk].category, labels[i], 0, fixedPos, zeroCoord, thickness, 0, "top");
    }
    const emitStack = (entries, positive) => {
      let acc = 0;
      for (let m = 0; m < entries.length; m++) {
        const { k, v } = entries[m];
        const v0 = acc, v1 = acc + v;
        acc = v1;
        const c0 = coordOf(v0), c1 = coordOf(v1);
        const rawLo = Math.min(c0, c1), rawHi = Math.max(c0, c1), rawSpan = rawHi - rawLo;
        const growsTowardHi = horizontal ? positive : !positive;
        const trimLo = (growsTowardHi ? m > 0 : m < entries.length - 1) && rawSpan > MARK_GAP ? MARK_GAP / 2 : 0;
        const trimHi = (growsTowardHi ? m < entries.length - 1 : m > 0) && rawSpan > MARK_GAP ? MARK_GAP / 2 : 0;
        const start = cleanZero(rawLo + trimLo);
        const span = cleanZero(Math.max(0, rawHi - trimHi - start));
        const isOuter = m === entries.length - 1;
        const roundedEnd = !isOuter ? "none" : horizontal ? (positive ? "right" : "left") : (positive ? "top" : "bottom");
        if (horizontal) pushBarItem(bars, valueLabels, showValueLabels, true, k, i, series[k].category, labels[i], v, start, fixedPos, span, thickness, roundedEnd);
        else pushBarItem(bars, valueLabels, showValueLabels, false, k, i, series[k].category, labels[i], v, fixedPos, start, thickness, span, roundedEnd);
      }
    };
    emitStack(posEntries, true);
    emitStack(negEntries, false);
  }

  /* ---- 1. BarChart ---- */
  function layoutBarChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const labels = readLabels(args.labels, LIMITS.chartLabels);
    const series = readSeriesList(args.series, LIMITS.chartSeries, labels.length);
    const variant = args.variant === "stacked" ? "stacked" : "grouped";
    const yTitle = readAxisTitle(args.yLabel), xTitle = readAxisTitle(args.xLabel);

    const legend = layoutLegend(series.map((s) => s.category), width, measure);
    const bodyHeight = cartesianBodyHeight(width), height = cleanZero(legend.height + bodyHeight);
    const showValueLabels = series.length === 1 && labels.length > 0 && labels.length <= 8;
    const yScale = scaleFromZero(collectBarScaleInputs(series, labels.length, variant), width < 240 ? 3 : 4);

    const topPad = yTitle ? 24 : 14, bottomPad = xTitle ? 31 : 18, leftPad = measureLeftTickGutter(yScale.ticks, measure);
    const plot = {
      x: cleanZero(leftPad), y: cleanZero(legend.height + topPad),
      width: cleanZero(Math.max(1, width - leftPad)),
      height: cleanZero(Math.max(1, bodyHeight - topPad - bottomPad)),
    };
    const ySpan = yScale.max - yScale.min;
    const yOf = (v) => cleanZero(plot.y + plot.height - ((v - yScale.min) / ySpan) * plot.height);
    const zeroY = yOf(0), yTicks = buildYTicks(yScale, plot);
    const axisLabels = buildAxisLabels(yTitle, xTitle, legend.height, height, plot.x + plot.width);

    const xLabels = [], bars = [], valueLabels = [];
    const count = labels.length, sCount = series.length;
    if (count > 0) {
      const band = plot.width / count, labelY = cleanZero(plot.y + plot.height + 13);
      for (let i = 0; i < count; i++) {
        xLabels.push({ index: i, text: labels[i], x: cleanZero(plot.x + band * i + band / 2), y: labelY, anchor: "middle" });
      }
      if (sCount > 0 && variant === "grouped") {
        const usableBand = band * 0.72;
        const effGap = sCount > 1 && usableBand - (sCount - 1) * MARK_GAP >= sCount ? MARK_GAP : 0;
        const bw = cleanZero(Math.min(18, Math.max(1, (usableBand - (sCount - 1) * effGap) / sCount)));
        const groupW = sCount * bw + (sCount - 1) * effGap;
        for (let i = 0; i < count; i++) {
          const x0 = plot.x + band * i + (band - groupW) / 2;
          for (let k = 0; k < sCount; k++) {
            const v = series[k].values[i];
            if (v === null) continue;
            const vy = yOf(v), bx = cleanZero(x0 + k * (bw + effGap));
            pushBarItem(bars, valueLabels, showValueLabels, false, k, i, series[k].category, labels[i], v, bx, cleanZero(Math.min(zeroY, vy)), bw, cleanZero(Math.abs(zeroY - vy)), v >= 0 ? "top" : "bottom");
          }
        }
      } else if (sCount > 0) {
        const bw = cleanZero(Math.min(18, Math.max(1, band * 0.72)));
        for (let i = 0; i < count; i++) {
          appendStackedCategoryBars(series, labels, i, false, cleanZero(plot.x + band * i + (band - bw) / 2), bw, yOf, zeroY, showValueLabels, bars, valueLabels);
        }
      }
    }
    return { width, height, variant, gap: MARK_GAP, zeroY, showValueLabels, legend, plot, yScale, yTicks, xLabels, axisLabels, bars, valueLabels };
  }

  /* ---- 2. HorizontalBarChart ---- */
  function layoutHorizontalBarChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const labels = readLabels(args.labels, LIMITS.chartLabels);
    const series = readSeriesList(args.series, LIMITS.chartSeries, labels.length);
    const variant = args.variant === "stacked" ? "stacked" : "grouped";
    const yTitle = readAxisTitle(args.yLabel), xTitle = readAxisTitle(args.xLabel);

    const legend = layoutLegend(series.map((s) => s.category), width, measure);
    const count = labels.length, sCount = series.length;
    const showValueLabels = sCount === 1 && count > 0 && count <= 8;
    const barH = variant === "grouped" && sCount > 1 ? 10 : 14;
    const rowHeight = variant === "grouped" && sCount > 1 ? sCount * barH + (sCount - 1) * MARK_GAP + 10 : 24;
    const topPad = yTitle ? 18 : 0, bottomPad = xTitle ? 31 : 18;
    const rowsBlockHeight = Math.max(24, count * rowHeight);
    const height = cleanZero(legend.height + topPad + rowsBlockHeight + bottomPad);

    const xScale = scaleFromZero(collectBarScaleInputs(series, count, variant), width < 240 ? 3 : 4);
    let maxLabelW = 0;
    for (let i = 0; i < count; i++) {
      const lw = Math.ceil(measure(labels[i]));
      if (lw > maxLabelW) maxLabelW = lw;
    }
    const leftPad = Math.max(26, Math.min(Math.floor(width * 0.5), maxLabelW + 8));
    let rightPad = 10;
    if (showValueLabels) {
      let maxValW = 0;
      for (let i = 0; i < count; i++) {
        const v = series[0].values[i];
        if (v !== null) maxValW = Math.max(maxValW, Math.ceil(measure(formatValue(v))));
      }
      rightPad = Math.max(30, maxValW + 10);
    }

    const plot = {
      x: cleanZero(leftPad), y: cleanZero(legend.height + topPad),
      width: cleanZero(Math.max(1, width - leftPad - rightPad)),
      height: cleanZero(rowsBlockHeight),
    };
    const xSpan = xScale.max - xScale.min;
    const xOf = (v) => cleanZero(plot.x + ((v - xScale.min) / xSpan) * plot.width);
    const zeroX = xOf(0), xTicks = buildXTicks(xScale, plot);
    const axisLabels = buildAxisLabels(yTitle, xTitle, legend.height, height, plot.x + plot.width);

    const yLabels = [], bars = [], valueLabels = [];
    for (let i = 0; i < count; i++) {
      const rowTop = plot.y + i * rowHeight;
      yLabels.push({ index: i, text: labels[i], x: cleanZero(plot.x - 6), y: cleanZero(rowTop + rowHeight / 2 + 3.5), anchor: "end" });
      if (sCount > 0 && variant === "grouped") {
        const groupH = sCount * barH + (sCount - 1) * MARK_GAP, y0 = rowTop + (rowHeight - groupH) / 2;
        for (let k = 0; k < sCount; k++) {
          const v = series[k].values[i];
          if (v === null) continue;
          const vx = xOf(v), by = cleanZero(y0 + k * (barH + MARK_GAP));
          pushBarItem(bars, valueLabels, showValueLabels, true, k, i, series[k].category, labels[i], v, cleanZero(Math.min(zeroX, vx)), by, cleanZero(Math.abs(vx - zeroX)), barH, v >= 0 ? "right" : "left");
        }
      } else if (sCount > 0) {
        appendStackedCategoryBars(series, labels, i, true, cleanZero(rowTop + (rowHeight - barH) / 2), barH, xOf, zeroX, showValueLabels, bars, valueLabels);
      }
    }
    return { width, height, variant, gap: MARK_GAP, zeroX, showValueLabels, legend, plot, xScale, xTicks, yLabels, axisLabels, bars, valueLabels };
  }

  /* ---- 3. LineChart ---- */
  function expandPolylineVertices(pts, variant) {
    if (pts.length === 0) return [];
    if (variant !== "step" || pts.length === 1) return pts.map((p) => ({ x: p.x, y: p.y }));
    const out = [{ x: pts[0].x, y: pts[0].y }];
    for (let i = 1; i < pts.length; i++) {
      out.push({ x: pts[i].x, y: pts[i - 1].y }, { x: pts[i].x, y: pts[i].y });
    }
    return out;
  }

  function layoutLineChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const labels = readLabels(args.labels, LIMITS.chartLabels);
    const series = readSeriesList(args.series, LIMITS.chartSeries, labels.length);
    const variant = args.variant === "step" ? "step" : "linear";
    const yTitle = readAxisTitle(args.yLabel), xTitle = readAxisTitle(args.xLabel);

    const legend = layoutLegend(series.map((s) => s.category), width, measure);
    const bodyHeight = cartesianBodyHeight(width), height = cleanZero(legend.height + bodyHeight);
    const allVals = [];
    for (let k = 0; k < series.length; k++) {
      for (let i = 0; i < labels.length; i++) if (series[k].values[i] !== null) allVals.push(series[k].values[i]);
    }
    const yScale = scaleFit(allVals, width < 240 ? 3 : 4);
    const topPad = yTitle ? 20 : 8, bottomPad = xTitle ? 31 : 18, rightPad = 8;
    const leftPad = measureLeftTickGutter(yScale.ticks, measure);
    const plot = {
      x: cleanZero(leftPad), y: cleanZero(legend.height + topPad),
      width: cleanZero(Math.max(1, width - leftPad - rightPad)),
      height: cleanZero(Math.max(1, bodyHeight - topPad - bottomPad)),
    };
    const ySpan = yScale.max - yScale.min, count = labels.length;
    const yOf = (v) => cleanZero(plot.y + plot.height - ((v - yScale.min) / ySpan) * plot.height);
    const xOf = (i) => cleanZero(count <= 1 ? plot.x + plot.width / 2 : plot.x + (plot.width * i) / (count - 1));
    const yTicks = buildYTicks(yScale, plot);
    const axisLabels = buildAxisLabels(yTitle, xTitle, legend.height, height, plot.x + plot.width);
    const labelY = cleanZero(plot.y + plot.height + 13);
    const xLabels = labels.map((text, i) => ({ index: i, text, x: xOf(i), y: labelY, anchor: "middle" }));

    const outSeries = series.map((s, k) => {
      const points = [], segments = [];
      let run = [];
      for (let i = 0; i < count; i++) {
        const v = s.values[i];
        if (v === null) {
          if (run.length > 0) { segments.push(expandPolylineVertices(run, variant)); run = []; }
          continue;
        }
        const pt = { index: i, label: labels[i], value: v, valueText: formatValue(v), x: xOf(i), y: yOf(v) };
        points.push(pt);
        run.push(pt);
      }
      if (run.length > 0) segments.push(expandPolylineVertices(run, variant));
      return { index: k, category: s.category, colorIndex: k % COLOR_RING, points, segments };
    });

    return { width, height, variant, dotRadius: 4, dotRingWidth: 2, strokeWidth: 2, legend, plot, yScale, yTicks, xLabels, axisLabels, series: outSeries };
  }

  /* ---- 4. AreaChart ---- */
  function buildAreaBand(run, variant) {
    const topPoints = expandPolylineVertices(run.map((p) => ({ x: p.x, y: p.upperY })), variant);
    const basePoints = expandPolylineVertices(run.map((p) => ({ x: p.x, y: p.lowerY })), variant);
    const polygon = [...topPoints];
    for (let i = basePoints.length - 1; i >= 0; i--) polygon.push(basePoints[i]);
    return { topPoints, basePoints, polygon };
  }

  function layoutAreaChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const labels = readLabels(args.labels, LIMITS.chartLabels);
    const series = readSeriesList(args.series, LIMITS.chartSeries, labels.length);
    const variant = args.variant === "step" ? "step" : "linear";
    const yTitle = readAxisTitle(args.yLabel), xTitle = readAxisTitle(args.xLabel);

    const count = labels.length, sCount = series.length, stacked = sCount >= 2;
    const legend = layoutLegend(series.map((s) => s.category), width, measure);
    const bodyHeight = cartesianBodyHeight(width), height = cleanZero(legend.height + bodyHeight);

    const scaleInputs = [];
    if (stacked) {
      for (let i = 0; i < count; i++) {
        let sum = 0;
        for (let k = 0; k < sCount; k++) { const v = series[k].values[i]; if (v !== null && v > 0) sum += v; }
        scaleInputs.push(sum);
      }
    } else if (sCount === 1) {
      for (let i = 0; i < count; i++) { const v = series[0].values[i]; if (v !== null) scaleInputs.push(v > 0 ? v : 0); }
    }

    const yScale = scaleFromZero(scaleInputs, width < 240 ? 3 : 4);
    const topPad = yTitle ? 20 : 8, bottomPad = xTitle ? 31 : 18, rightPad = 8;
    const leftPad = measureLeftTickGutter(yScale.ticks, measure);
    const plot = {
      x: cleanZero(leftPad), y: cleanZero(legend.height + topPad),
      width: cleanZero(Math.max(1, width - leftPad - rightPad)),
      height: cleanZero(Math.max(1, bodyHeight - topPad - bottomPad)),
    };
    const ySpan = yScale.max - yScale.min;
    const yOf = (v) => cleanZero(plot.y + plot.height - ((v - yScale.min) / ySpan) * plot.height);
    const xOf = (i) => cleanZero(count <= 1 ? plot.x + plot.width / 2 : plot.x + (plot.width * i) / (count - 1));
    const yTicks = buildYTicks(yScale, plot);
    const axisLabels = buildAxisLabels(yTitle, xTitle, legend.height, height, plot.x + plot.width);

    const thinnedXLabels = width < 240 && count > 3, labelY = cleanZero(plot.y + plot.height + 13);
    const xIndices = thinnedXLabels ? [0, Math.floor((count - 1) / 2), count - 1] : labels.map((_, i) => i);
    const xLabels = xIndices.map((idx) => ({ index: idx, text: labels[idx], x: xOf(idx), y: labelY, anchor: "middle" }));

    const outSeries = [];
    if (stacked) {
      const base = new Array(count).fill(0);
      for (let k = 0; k < sCount; k++) {
        const points = [], run = [];
        for (let i = 0; i < count; i++) {
          const rawV = series[k].values[i], clamped = rawV !== null && rawV > 0 ? cleanZero(rawV) : 0;
          const lower = base[i], upper = cleanZero(lower + clamped);
          base[i] = upper;
          const x = xOf(i), lowerY = yOf(lower), upperY = yOf(upper);
          points.push({ index: i, label: labels[i], value: clamped, valueText: formatValue(clamped), lower, upper, x, y: upperY });
          run.push({ x, lowerY, upperY });
        }
        outSeries.push({ index: k, category: series[k].category, colorIndex: k % COLOR_RING, points, bands: run.length > 0 ? [buildAreaBand(run, variant)] : [] });
      }
    } else if (sCount === 1) {
      const s = series[0], points = [], bands = [], zeroY = yOf(0);
      let run = [];
      for (let i = 0; i < count; i++) {
        const rawV = s.values[i];
        if (rawV === null) {
          if (run.length > 0) { bands.push(buildAreaBand(run, variant)); run = []; }
          continue;
        }
        const clamped = rawV > 0 ? cleanZero(rawV) : 0, x = xOf(i), upperY = yOf(clamped);
        points.push({ index: i, label: labels[i], value: clamped, valueText: formatValue(clamped), lower: 0, upper: clamped, x, y: upperY });
        run.push({ x, lowerY: zeroY, upperY });
      }
      if (run.length > 0) bands.push(buildAreaBand(run, variant));
      outSeries.push({ index: 0, category: s.category, colorIndex: 0, points, bands });
    }

    return { width, height, variant, stacked, thinnedXLabels, fillOpacity: 0.3, strokeWidth: 2, legend, plot, yScale, yTicks, xLabels, axisLabels, series: outSeries };
  }

  /* ---- circle + item rows frame shared by PieChart & RadialChart ---- */
  function circleAndRowsFrame(width, itemCount) {
    const diameter = Math.min(160, Math.max(40, Math.round(width * 0.5)));
    const outerRadius = cleanZero(diameter / 2), legendPosition = width >= 300 ? "right" : "bottom";
    const rowHeight = 16, rowPitch = 19, rowsHeight = itemCount > 0 ? itemCount * rowHeight + (itemCount - 1) * 3 : 0;
    if (legendPosition === "right") {
      const height = Math.ceil(Math.max(diameter, rowsHeight)), rowsX = cleanZero(diameter + 16);
      return {
        diameter, outerRadius, legendPosition, cx: outerRadius, cy: cleanZero(height / 2),
        height, rowsX, rowsWidth: cleanZero(Math.max(0, width - rowsX)), rowsTop: cleanZero((height - rowsHeight) / 2), rowHeight, rowPitch,
      };
    }
    return {
      diameter, outerRadius, legendPosition, cx: cleanZero(width / 2), cy: outerRadius,
      height: itemCount > 0 ? diameter + 8 + rowsHeight : diameter, rowsX: 0, rowsWidth: width,
      rowsTop: itemCount > 0 ? diameter + 8 : diameter, rowHeight, rowPitch,
    };
  }

  /* ---- 5. PieChart ---- */
  function layoutPieChart(rawArgs, rawWidth) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), variant = args.variant === "donut" ? "donut" : "pie";
    const rawLabels = Array.isArray(args.labels) ? args.labels : [], rawValues = Array.isArray(args.values) ? args.values : [];
    const pairCount = Math.min(rawLabels.length, rawValues.length), positive = [];
    for (let i = 0; i < pairCount; i++) {
      if (isNum(rawValues[i]) && rawValues[i] > 0) positive.push({ label: String(rawLabels[i] ?? ""), value: cleanZero(rawValues[i]) });
    }

    const keep = LIMITS.pieSlices - 1, folded = [];
    if (positive.length <= keep) {
      for (let i = 0; i < positive.length; i++) folded.push({ label: positive[i].label, value: positive[i].value, isOther: false, foldedCount: 1 });
    } else {
      for (let i = 0; i < keep; i++) folded.push({ label: positive[i].label, value: positive[i].value, isOther: false, foldedCount: 1 });
      let otherSum = 0;
      for (let i = keep; i < positive.length; i++) otherSum += positive[i].value;
      folded.push({ label: "other", value: cleanZero(otherSum), isOther: true, foldedCount: positive.length - keep });
    }

    let total = 0;
    for (let i = 0; i < folded.length; i++) total += folded[i].value;
    total = cleanZero(total);

    const frame = circleAndRowsFrame(width, folded.length);
    const innerRadius = variant === "donut" ? cleanZero((frame.outerRadius * 6) / 10) : 0;
    const sliceGap = folded.length > 1 ? MARK_GAP : 0;
    let angle = 0;
    const slices = [], rows = [];
    for (let i = 0; i < folded.length; i++) {
      const item = folded[i], share = item.value / total;
      const startAngle = cleanZero(angle);
      const sweepAngle = cleanZero(i === folded.length - 1 ? 360 - startAngle : share * 360);
      const endAngle = cleanZero(startAngle + sweepAngle);
      angle = endAngle;

      const o0 = polarPoint(frame.cx, frame.cy, frame.outerRadius, startAngle);
      const o1 = polarPoint(frame.cx, frame.cy, frame.outerRadius, endAngle);
      const i0 = innerRadius > 0 ? polarPoint(frame.cx, frame.cy, innerRadius, startAngle) : { x: frame.cx, y: frame.cy };
      const i1 = innerRadius > 0 ? polarPoint(frame.cx, frame.cy, innerRadius, endAngle) : { x: frame.cx, y: frame.cy };
      const valueText = formatValue(item.value), percent = Math.floor(share * 100 + 0.5 + 1e-9);
      const percentText = formatPercent(item.value, total), colorIndex = i % COLOR_RING;

      slices.push({
        index: i, label: item.label, isOther: item.isOther, foldedCount: item.foldedCount,
        value: item.value, valueText, percent, percentText, colorIndex,
        startAngle, sweepAngle, endAngle, largeArc: sweepAngle > 180,
        startX: o0.x, startY: o0.y, endX: o1.x, endY: o1.y,
        innerStartX: i0.x, innerStartY: i0.y, innerEndX: i1.x, innerEndY: i1.y,
      });
      rows.push({
        index: i, label: item.label, isOther: item.isOther, valueText, percentText, colorIndex,
        x: frame.rowsX, y: cleanZero(frame.rowsTop + i * frame.rowPitch), width: frame.rowsWidth, height: frame.rowHeight,
      });
    }
    return {
      width, height: frame.height, variant, diameter: frame.diameter, cx: frame.cx, cy: frame.cy,
      outerRadius: frame.outerRadius, innerRadius, sliceGap, total, legendPosition: frame.legendPosition, slices, rows,
    };
  }

  /* ---- 6. SingleStackedBarChart ---- */
  function layoutSingleStackedBarChart(rawArgs, rawWidth) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth);
    const rawLabels = Array.isArray(args.labels) ? args.labels : [], rawValues = Array.isArray(args.values) ? args.values : [];
    const pairCount = Math.min(LIMITS.chartLabels, rawLabels.length, rawValues.length), positive = [];
    let total = 0;
    for (let i = 0; i < pairCount; i++) {
      if (isNum(rawValues[i]) && rawValues[i] > 0) {
        const cv = cleanZero(rawValues[i]);
        positive.push({ label: String(rawLabels[i] ?? ""), value: cv });
        total += cv;
      }
    }
    total = cleanZero(total);

    const barHeight = 12, count = positive.length, rowsHeight = count > 0 ? count * 16 + (count - 1) * 3 : 0;
    const rowsTop = count > 0 ? 20 : 12, height = count > 0 ? 20 + rowsHeight : 12;
    const totalGap = count > 1 ? (count - 1) * MARK_GAP : 0, effGap = count > 1 && width > totalGap ? MARK_GAP : 0;
    const usableWidth = Math.max(0, width - (count > 1 ? (count - 1) * effGap : 0));

    let curX = 0;
    const slices = [], rows = [];
    for (let i = 0; i < count; i++) {
      const item = positive[i], share = item.value / total, segW = cleanZero(share * usableWidth);
      const rL = i === 0 ? cleanZero(Math.min(BAR_RADIUS, segW / 2, barHeight / 2)) : 0;
      const rR = i === count - 1 ? cleanZero(Math.min(BAR_RADIUS, segW / 2, barHeight / 2)) : 0;
      const valueText = formatValue(item.value), percent = Math.floor(share * 100 + 0.5 + 1e-9);
      const percentText = formatPercent(item.value, total), colorIndex = i % COLOR_RING;

      slices.push({
        index: i, label: item.label, value: item.value, valueText, percent, percentText, colorIndex,
        x: cleanZero(curX), y: 0, width: segW, height: barHeight,
        radii: { topLeft: rL, topRight: rR, bottomRight: rR, bottomLeft: rL },
      });
      rows.push({ index: i, label: item.label, valueText, percentText, colorIndex, x: 0, y: cleanZero(rowsTop + i * 19), width, height: 16 });
      curX += segW + effGap;
    }
    return { width, height, barHeight, gap: MARK_GAP, total, slices, rows };
  }

  /* ---- 7. RadialChart ---- */
  function layoutRadialChart(rawArgs, rawWidth) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth);
    const rawLabels = Array.isArray(args.labels) ? args.labels : [], rawValues = Array.isArray(args.values) ? args.values : [];
    const count = Math.min(LIMITS.radialBars, rawLabels.length, rawValues.length);

    let maxValue = 0;
    const items = [];
    for (let i = 0; i < count; i++) {
      const hasValue = isNum(rawValues[i]), v = hasValue ? cleanZero(rawValues[i]) : 0;
      if (hasValue && v > maxValue) maxValue = v;
      items.push({ label: String(rawLabels[i] ?? ""), hasValue, value: v });
    }

    const frame = circleAndRowsFrame(width, count), outerRadius = frame.outerRadius;
    const innerRadius = cleanZero((outerRadius * 3) / 10), maxSweepAngle = 270;
    const rings = [], rows = [];
    if (count > 0) {
      const radialSpan = outerRadius - innerRadius, effGap = radialSpan - (count - 1) * MARK_GAP >= count ? MARK_GAP : 0;
      const thickness = cleanZero(Math.max(1, (radialSpan - (count - 1) * effGap) / count)), pitch = thickness + effGap;
      for (let i = 0; i < count; i++) {
        const item = items[i], ringOuter = cleanZero(outerRadius - i * pitch);
        const ringInner = cleanZero(ringOuter - thickness), centerRadius = cleanZero(ringOuter - thickness / 2);
        const hasArc = item.hasValue && item.value > 0 && maxValue > 0;
        const sweepAngle = hasArc ? cleanZero((item.value / maxValue) * maxSweepAngle) : 0;
        const p0 = polarPoint(frame.cx, frame.cy, centerRadius, 0);
        const p1 = polarPoint(frame.cx, frame.cy, centerRadius, sweepAngle);
        const pT = polarPoint(frame.cx, frame.cy, centerRadius, maxSweepAngle);
        const valueText = item.hasValue ? formatValue(item.value) : "", colorIndex = i % COLOR_RING;

        rings.push({
          index: i, label: item.label, hasValue: item.hasValue, value: item.value, valueText, colorIndex,
          outerRadius: ringOuter, innerRadius: ringInner, radius: centerRadius, thickness,
          hasArc, startAngle: 0, sweepAngle, endAngle: sweepAngle, trackSweepAngle: maxSweepAngle, largeArc: sweepAngle > 180,
          startX: p0.x, startY: p0.y, endX: p1.x, endY: p1.y, trackEndX: pT.x, trackEndY: pT.y,
        });
        rows.push({
          index: i, label: item.label, valueText, colorIndex,
          x: frame.rowsX, y: cleanZero(frame.rowsTop + i * frame.rowPitch), width: frame.rowsWidth, height: frame.rowHeight,
        });
      }
    }
    return {
      width, height: frame.height, diameter: frame.diameter, cx: frame.cx, cy: frame.cy,
      outerRadius, innerRadius, gap: MARK_GAP, maxValue, maxSweepAngle, legendPosition: frame.legendPosition, rings, rows,
    };
  }

  /* ---- 8. RadarChart ---- */
  function truncateToWidth(label, maxPx, measure) {
    if (measure(label) <= maxPx) return { text: label, truncated: false, length: label.length };
    const ellipsis = "…";
    if (measure(ellipsis) > maxPx) return { text: "", truncated: true, length: 0 };
    for (let len = label.length - 1; len >= 0; len--) {
      if (len > 0) {
        const prev = label.charCodeAt(len - 1);
        if (prev >= 0xd800 && prev <= 0xdbff) continue;
      }
      const candidate = label.slice(0, len) + ellipsis;
      if (measure(candidate) <= maxPx) return { text: candidate, truncated: true, length: candidate.length };
    }
    return { text: ellipsis, truncated: true, length: 1 };
  }

  function layoutRadarChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const rawLabels = readLabels(args.labels, LIMITS.radarAxes);
    const series = readSeriesList(args.series, LIMITS.radarSeries, rawLabels.length);
    const legend = layoutLegend(series.map((s) => s.category), width, measure);
    const maxLabelWidth = 64, labelGap = 8;

    if (rawLabels.length < LIMITS.radarAxesMin) {
      const fallbackRadius = Math.min(100, Math.max(16, cleanZero(width / 2 - labelGap)));
      return {
        width, height: cleanZero(legend.height + Math.round(2 * fallbackRadius + 38)), empty: true,
        cx: cleanZero(width / 2), cy: cleanZero(legend.height + 20 + fallbackRadius), radius: fallbackRadius,
        maxLabelWidth, dotRadius: 2.5, fillOpacity: 0.16, strokeWidth: 2, legend,
        scale: niceScale(0, 4, 4), axes: [], rings: [], series: [],
      };
    }

    let widestLabel = 0;
    const preparedLabels = rawLabels.map((raw) => {
      const t = truncateToWidth(raw, maxLabelWidth, measure);
      widestLabel = Math.max(widestLabel, Math.min(maxLabelWidth, Math.ceil(measure(t.text))));
      return { raw, ...t };
    });

    const radius = cleanZero(Math.min(100, Math.max(16, width / 2 - widestLabel - labelGap)));
    const cx = cleanZero(width / 2), cy = cleanZero(legend.height + 20 + radius);
    const height = cleanZero(legend.height + Math.round(2 * radius + 38));

    const clampedVals = [];
    for (let k = 0; k < series.length; k++) {
      for (let i = 0; i < rawLabels.length; i++) {
        const v = series[k].values[i];
        clampedVals.push(v !== null && v > 0 ? v : 0);
      }
    }
    const radarScale = scaleFromZero(clampedVals, radius < 60 ? 2 : 4), axisCount = rawLabels.length;

    const axes = preparedLabels.map((item, i) => {
      const angle = cleanZero((i * 360) / axisCount), { cos, sin } = unitTrig(angle);
      const tip = polarPoint(cx, cy, radius, angle), labelPos = polarPoint(cx, cy, radius + labelGap, angle);
      return {
        index: i, rawLabel: item.raw, label: item.text, truncated: item.truncated, labelLength: item.length,
        angle, x: tip.x, y: tip.y, labelX: labelPos.x,
        labelY: cleanZero(labelPos.y + (sin < -0.2 ? -2 : sin > 0.2 ? 9 : 3.5)),
        anchor: Math.abs(cos) < 0.2 ? "middle" : cos > 0 ? "start" : "end",
      };
    });

    const rings = [];
    for (let tIdx = 0; tIdx < radarScale.ticks.length; tIdx++) {
      const t = radarScale.ticks[tIdx];
      if (t <= 0) continue;
      const ringRadius = cleanZero((t / radarScale.max) * radius), points = [];
      for (let i = 0; i < axisCount; i++) points.push(polarPoint(cx, cy, ringRadius, axes[i].angle));
      rings.push({
        value: t, text: formatValue(t), radius: ringRadius, isOuter: t === radarScale.max,
        labelX: cleanZero(cx - 4), labelY: cleanZero(cy - ringRadius + 3.5), points,
      });
    }

    const outSeries = series.map((s, k) => ({
      index: k, category: s.category, colorIndex: k % COLOR_RING,
      vertices: axes.map((ax, i) => {
        const rawV = s.values[i], hasValue = rawV !== null, clamped = hasValue && rawV > 0 ? rawV : 0;
        const vr = cleanZero((clamped / radarScale.max) * radius), pt = polarPoint(cx, cy, vr, ax.angle);
        return {
          index: i, label: ax.label, hasValue, rawValue: hasValue ? rawV : 0, value: clamped,
          valueText: hasValue ? formatValue(rawV) : "", angle: ax.angle, radius: vr, x: pt.x, y: pt.y,
        };
      }),
    }));

    return {
      width, height, empty: false, cx, cy, radius, maxLabelWidth,
      dotRadius: 2.5, fillOpacity: 0.16, strokeWidth: 2, legend, scale: radarScale, axes, rings, series: outSeries,
    };
  }

  /* ---- 9. ScatterChart ---- */
  function layoutScatterChart(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const rawDatasets = Array.isArray(args.datasets) ? args.datasets : [];
    const dsCount = Math.min(LIMITS.chartSeries, rawDatasets.length);
    const yTitle = readAxisTitle(args.yLabel), xTitle = readAxisTitle(args.xLabel);

    const parsedSets = [], allX = [], allY = [];
    let totalPoints = 0;
    for (let k = 0; k < dsCount; k++) {
      const ds = unwrap(rawDatasets[k]), rawPoints = Array.isArray(ds.points) ? ds.points : [], validPoints = [];
      for (let i = 0; i < rawPoints.length && totalPoints < LIMITS.scatterPoints; i++) {
        const p = unwrap(rawPoints[i]);
        if (!isNum(p.x) || !isNum(p.y)) continue;
        const xVal = cleanZero(p.x), yVal = cleanZero(p.y), hasZ = isNum(p.z), zVal = hasZ ? cleanZero(p.z) : 0;
        allX.push(xVal); allY.push(yVal);
        validPoints.push({ xVal, yVal, hasZ, zVal });
        totalPoints += 1;
      }
      parsedSets.push({ name: String(ds.name ?? ""), validPoints });
    }

    const legend = layoutLegend(parsedSets.map((d) => d.name), width, measure);
    const bodyHeight = cartesianBodyHeight(width), height = cleanZero(legend.height + bodyHeight);
    const targetSteps = width < 240 ? 3 : 4;
    const xScale = scaleFit(allX, targetSteps), yScale = scaleFit(allY, targetSteps);
    const topPad = yTitle ? 20 : 8, bottomPad = xTitle ? 31 : 18, rightPad = 8;
    const leftPad = measureLeftTickGutter(yScale.ticks, measure);
    const plot = {
      x: cleanZero(leftPad), y: cleanZero(legend.height + topPad),
      width: cleanZero(Math.max(1, width - leftPad - rightPad)),
      height: cleanZero(Math.max(1, bodyHeight - topPad - bottomPad)),
    };
    const xSpan = xScale.max - xScale.min, ySpan = yScale.max - yScale.min;
    const px = (v) => cleanZero(plot.x + ((v - xScale.min) / xSpan) * plot.width);
    const py = (v) => cleanZero(plot.y + plot.height - ((v - yScale.min) / ySpan) * plot.height);

    const datasets = parsedSets.map((ds, k) => ({
      index: k, name: ds.name, colorIndex: k % COLOR_RING,
      points: ds.validPoints.map((pt, idx) => ({
        index: idx, xValue: pt.xVal, yValue: pt.yVal, xText: formatValue(pt.xVal), yText: formatValue(pt.yVal),
        hasZ: pt.hasZ, zValue: pt.zVal, zText: pt.hasZ ? formatValue(pt.zVal) : "", x: px(pt.xVal), y: py(pt.yVal),
      })),
    }));

    return {
      width, height, dotRadius: 3, dotRingWidth: 1, totalPoints, legend, plot, xScale, yScale,
      xTicks: buildXTicks(xScale, plot), yTicks: buildYTicks(yScale, plot),
      axisLabels: buildAxisLabels(yTitle, xTitle, legend.height, height, plot.x + plot.width), datasets,
    };
  }

  /* ---- 10. Table ---- */
  function measureCellText(cell, measure) {
    if (cell === null || cell === undefined) return 0;
    if (typeof cell === "number") return isNum(cell) ? measure(formatValue(cell)) : 0;
    if (typeof cell === "string") return measure(cell);
    if (typeof cell === "boolean") return measure(cell ? "true" : "false");
    if (typeof cell === "object") {
      const p = unwrap(cell);
      if (typeof p.text === "string") return measure(p.text);
      if (typeof p.label === "string") return measure(p.label) + 16;
      if (typeof p.name === "string") return measure(p.name) + 20;
      if (typeof p.hex === "string") return measure(p.hex) + 20;
      return 60;
    }
    return 0;
  }

  function layoutTable(rawArgs, rawWidth, measureText) {
    const args = unwrap(rawArgs), width = safeWidth(rawWidth), measure = resolveMeasureText(measureText);
    const rawCols = Array.isArray(args.columns) ? args.columns : [], colCount = Math.min(LIMITS.tableColumns, rawCols.length);

    let maxDataLen = 0;
    const parsedCols = [];
    for (let c = 0; c < colCount; c++) {
      const col = unwrap(rawCols[c]), data = Array.isArray(col.data) ? col.data : [];
      const type = col.type === "number" || col.type === "action" ? col.type : "string";
      if (data.length > maxDataLen) maxDataLen = data.length;
      parsedCols.push({ label: String(col.label ?? ""), data, type, align: type === "number" ? "right" : "left" });
    }

    const rowCount = Math.min(LIMITS.tableRows, maxDataLen), pageSize = LIMITS.tablePageRows;
    const pageCount = Math.max(1, Math.ceil(rowCount / pageSize));
    const page = clamp(isNum(args.page) ? Math.floor(args.page) : 0, 0, pageCount - 1);
    const pageNumber = page + 1, startRow = rowCount === 0 ? 0 : page * pageSize;
    const endRow = Math.min(rowCount, startRow + pageSize);

    const naturalWidths = parsedCols.map((col) => {
      let maxW = Math.ceil(measure(col.label));
      const limit = Math.min(rowCount, col.data.length);
      for (let r = 0; r < limit; r++) maxW = Math.max(maxW, Math.ceil(measureCellText(col.data[r], measure)));
      return Math.max(32, maxW + 12);
    });

    let totalNatural = 0;
    for (let c = 0; c < naturalWidths.length; c++) totalNatural += naturalWidths[c];

    let cumNatural = 0, prevEnd = 0;
    const columns = parsedCols.map((col, c) => {
      cumNatural += naturalWidths[c];
      const end = totalNatural > 0 ? Math.round((cumNatural * width) / totalNatural) : 0;
      const colX = prevEnd, colW = cleanZero(end - colX);
      prevEnd = end;
      return { index: c, label: col.label, type: col.type, align: col.align, naturalWidth: naturalWidths[c], x: cleanZero(colX), width: colW };
    });

    return {
      width, rowCount, pageSize, pageCount, page, pageNumber,
      pageLabel: String(pageNumber) + " / " + String(pageCount),
      showPager: rowCount > pageSize, hasPrev: page > 0, hasNext: page + 1 < pageCount,
      startRow, endRow, visibleRowCount: endRow - startRow, columns,
    };
  }

  const layout = Object.freeze({
    barChart: layoutBarChart,
    horizontalBarChart: layoutHorizontalBarChart,
    lineChart: layoutLineChart,
    areaChart: layoutAreaChart,
    pieChart: layoutPieChart,
    singleStackedBarChart: layoutSingleStackedBarChart,
    radialChart: layoutRadialChart,
    radarChart: layoutRadarChart,
    scatterChart: layoutScatterChart,
    table: layoutTable,
  });

  return Object.freeze({ limits: LIMITS, numbers, scale, layout });
})();
