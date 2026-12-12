// A live card's data parts (Table and the nine charts) drawn as DOM from their evaluated props. The sizes and numbers
// come from LiveCardCharts.layout (63-livecard-charts.js, held to Board/Charts/Vectors); this file only paints them: a
// chart is one SVG, a table one <table>. Marks take the series colours through the classes m1..m6 (--s1..--s6, put in
// by build_viewer.mjs), words the text colours; a mark's hover text is its SVG <title>.
// A part is drawn once its element has a width and again whenever that width changes: the page has no timer for it.
const UI_DATA_PARTS = new Set(["Table", "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "PieChart", "RadarChart", "RadialChart", "ScatterChart", "SingleStackedBarChart"]);
const DV_MARK = 8, DV_ROW_TEXT = 12, DV_TABLE_PX = 11, DV_CHART_PX = 10;
/** Screen reader names of the parts: Korean, English. */
const DV_KIND = dict({
  Table: ["표", "Table"], BarChart: ["막대 차트", "Bar chart"], HorizontalBarChart: ["가로 막대 차트", "Horizontal bar chart"],
  LineChart: ["선 차트", "Line chart"], AreaChart: ["영역 차트", "Area chart"], PieChart: ["원 차트", "Pie chart"],
  SingleStackedBarChart: ["누적 막대 차트", "Stacked bar chart"], RadialChart: ["원형 막대 차트", "Radial bar chart"],
  RadarChart: ["방사형 차트", "Radar chart"], ScatterChart: ["분산형 차트", "Scatter chart"],
});
const dvEnglish = () => /^en/i.test(document.documentElement.lang);
/** The page's own language picks the text: Korean unless <html lang> says English. */
const dvTr = (ko, en) => (dvEnglish() ? en : ko);
const dvKind = (type) => dvTr(DV_KIND[type][0], DV_KIND[type][1]);
const dvN = (v) => Math.round(v * 100) / 100;
const dvProps = (v) => (v !== null && typeof v === "object" && v.props !== null && typeof v.props === "object" ? v.props : v);
const dvIsNode = (v) => v !== null && typeof v === "object" && typeof v.type === "string" && v.props !== null && typeof v.props === "object";
const dvPages = new Map(); // card key + statement → { page } of a table; kept while the card is redrawn, never stored or shared
const dvDraws = new WeakMap(); // element → its draw function
let dvRuler = null;

/** A (text) => width function in the font the element draws in, from a canvas; a flat estimate when there is none. */
function dvMeasure(host, px) {
  if (!dvRuler) dvRuler = document.createElement("canvas").getContext("2d");
  if (!dvRuler) return { perChar: px * 0.6, widePerChar: px };
  dvRuler.font = `${px}px ${getComputedStyle(host).fontFamily}`;
  return (text) => dvRuler.measureText(text).width;
}
/** `text` cut with an ellipsis to fit `max` pixels. */
function dvFit(text, max, measure) {
  if (measure(text) <= max) return text;
  let end = text.length;
  while (end > 0 && measure(text.slice(0, end) + "…") > max) end--;
  return end > 0 ? text.slice(0, end) + "…" : "";
}
const dvSizes = typeof ResizeObserver === "function" ? new ResizeObserver((entries) => {
  for (const e of entries) {
    const draw = dvDraws.get(e.target);
    if (!draw) continue;
    if (!e.target.isConnected) { dvSizes.unobserve(e.target); dvDraws.delete(e.target); continue; } // its card was redrawn
    if (Math.round(e.contentRect.width) !== draw.width) draw();
  }
}) : null;

/** The element for a data part `n` (a node whose type is in UI_DATA_PARTS); null for any other node.
    `opts.key` names the card so that a table keeps its page when the card is redrawn; `opts.drawNode(node)` draws a
    table cell that is itself a component (null or absent: its text, label or name). */
function uiDataPart(n, opts) {
  if (!n || !UI_DATA_PARTS.has(n.type)) return null;
  const o = opts || {}, table = n.type === "Table", host = h("div.dv." + (table ? "dvtbl" : "dvchart"), { data: { part: n.type } });
  const pageKey = o.key != null ? `${o.key}|${n.statementId || ""}` : null;
  let view = pageKey !== null ? dvPages.get(pageKey) : null;
  if (!view) { view = { page: 0 }; if (pageKey !== null) dvPages.set(pageKey, view); }
  const draw = () => {
    const w = Math.round(host.clientWidth);
    draw.width = w;
    clear(host);
    if (w < 1) return;
    if (table) dvTable(host, n.props, w, view, o.drawNode, draw);
    else host.appendChild(DV_CHARTS[n.type](n.props, w, dvMeasure(host, DV_CHART_PX)));
  };
  draw.width = -1;
  dvDraws.set(host, draw);
  if (dvSizes) dvSizes.observe(host);
  return host;
}


// table
/** A cell's content: its text, or the element `drawNode` makes of a component in it. */
function dvCell(cell, drawNode) {
  if (cell === null || cell === undefined) return "";
  if (typeof cell === "number") return Number.isFinite(cell) ? LiveCardCharts.numbers.value(cell) : "";
  if (typeof cell === "string" || typeof cell === "boolean") return String(cell);
  if (!dvIsNode(cell)) return "";
  const drawn = typeof drawNode === "function" ? drawNode(cell) : null;
  if (drawn) return drawn;
  const p = cell.props;
  return typeof p.text === "string" ? p.text : typeof p.label === "string" ? p.label : typeof p.name === "string" ? p.name : typeof p.hex === "string" ? p.hex : "";
}
function dvTable(host, props, w, view, drawNode, redraw) {
  const L = LiveCardCharts.layout.table({ ...props, page: view.page }, w, dvMeasure(host, DV_TABLE_PX));
  view.page = L.page;
  const data = L.columns.map((c) => dvProps(props.columns[c.index]).data);
  const side = (c) => (c.align === "right" ? ".n" : "");
  const rows = [];
  for (let r = L.startRow; r < L.endRow; r++) {
    rows.push(h("tr", L.columns.map((c, i) => h("td" + side(c), dvCell(Array.isArray(data[i]) ? data[i][r] : null, drawNode)))));
  }
  host.appendChild(h("table.dvt", { "aria-label": dvKind("Table") },
    h("colgroup", L.columns.map((c) => h("col", { style: { width: c.width + "px" } }))),
    h("thead", h("tr", L.columns.map((c) => h("th" + side(c), { scope: "col" }, c.label)))),
    h("tbody", rows)));
  if (!L.showPager) return;
  // a press on a page button is the table's own: it never selects or drags the card under it
  const button = (cls, label, glyph, enabled, step) => h("button." + cls, {
    type: "button", title: label, "aria-label": label, disabled: !enabled, onpointerdown: (e) => e.stopPropagation(),
    onclick: () => {
      view.page = L.page + step;
      redraw();
      (host.querySelector(step > 0 ? ".nx:not(:disabled)" : ".pv:not(:disabled)") || host.querySelector(".dvpg button:not(:disabled)"))?.focus();
    },
  }, glyph);
  host.appendChild(h("div.dvpg", button("pv", dvTr("이전 쪽", "Previous page"), "‹", L.hasPrev, -1), h("span", L.pageLabel), button("nx", dvTr("다음 쪽", "Next page"), "›", L.hasNext, 1)));
}

// chart pieces
const sv = (tag, attrs, text) => { const e = s(tag, attrs); if (text != null) e.textContent = text; return e; };
const dvTitled = (el, text) => { el.appendChild(sv("title", null, text)); return el; };
const dvMarkClass = (cls, colorIndex) => `${cls} m${colorIndex + 1}`;
const dvPoints = (pts) => pts.map((p) => `${dvN(p.x)},${dvN(p.y)}`).join(" ");
const dvTxt = (x, y, text, anchor, cls) => sv("text", { x: dvN(x), y: dvN(y), "text-anchor": anchor || null, class: cls || null }, text);
const dvPart = (parts) => parts.filter(Boolean).join(", ");
const dvNames = (list, key) => (Array.isArray(list) ? list.map((v) => String(dvProps(v)[key] ?? "")).filter(Boolean) : []);

/** The chart's SVG, named by its kind, then what the program called its axes and its series (or, for a circle or a
    bar of parts, its items: `noun` says which). */
function dvSvg(L, type, p, noun, names) {
  const axis = (v, ko, en) => (typeof v === "string" && v.trim() ? dvTr(ko, en) + v : "");
  const label = dvPart([dvKind(type), axis(p.yLabel, "세로축 ", "Vertical axis "), axis(p.xLabel, "가로축 ", "Horizontal axis "),
    names.length ? (noun === "series" ? dvTr("계열 ", "Series ") : dvTr("항목 ", "Items ")) + names.join(", ") : ""]);
  return sv("svg", { width: dvN(L.width), height: dvN(L.height), viewBox: `0 0 ${dvN(L.width)} ${dvN(L.height)}`, role: "img", "aria-label": label });
}
function dvLegend(svg, legend) {
  for (const it of legend.items) {
    svg.appendChild(sv("rect", { class: dvMarkClass("dvsw", it.colorIndex), x: dvN(it.swatchX), y: dvN(it.swatchY), width: DV_MARK, height: DV_MARK, rx: 2 }));
    svg.appendChild(dvTxt(it.textX, it.textY, it.label, "start"));
  }
}
function dvAxisTitles(svg, axisLabels) {
  for (const a of axisLabels) svg.appendChild(dvTxt(a.x, a.y, a.text, a.anchor, "dvaxt"));
}
/** A bar or slice path with the corner radii the layout gives it. */
function dvRound(x, y, w, hgt, r) {
  const arc = (rad, px, py) => (rad > 0 ? `A${dvN(rad)},${dvN(rad)} 0 0 1 ${dvN(px)},${dvN(py)}` : `L${dvN(px)},${dvN(py)}`);
  const { topLeft: a, topRight: b, bottomRight: c, bottomLeft: d } = r;
  return `M${dvN(x + a)},${dvN(y)}H${dvN(x + w - b)}${arc(b, x + w, y + b)}V${dvN(y + hgt - c)}${arc(c, x + w - c, y + hgt)}H${dvN(x + d)}${arc(d, x, y + hgt - d)}V${dvN(y + a)}${arc(a, x + a, y)}Z`;
}
/** A line of the grid or the axis. */
const dvRule = (x1, y1, x2, y2, axis) => sv("line", { class: axis ? "dvaxis" : "dvgrid", x1: dvN(x1), y1: dvN(y1), x2: dvN(x2), y2: dvN(y2) });
/** An axis label of one tick, kept inside the drawing and cut to its slot. */
function dvTickLabel(svg, x, y, text, width, slot, measure) {
  const t = dvFit(text, Math.max(8, slot), measure), tw = measure(t);
  let anchor = "middle";
  if (x + tw / 2 > width) { anchor = "end"; x = width; } else if (x - tw / 2 < 0) { anchor = "start"; x = 0; }
  const e = dvTxt(x, y, t, anchor);
  if (t !== text) dvTitled(e, text);
  svg.appendChild(e);
}
function dvBars(svg, L) {
  for (const b of L.bars) {
    svg.appendChild(dvTitled(sv("path", { class: dvMarkClass("dvbar", b.colorIndex), d: dvRound(b.x, b.y, b.width, b.height, b.radii) }), dvPart([b.label, b.series, b.valueText])));
  }
  for (const v of L.valueLabels) svg.appendChild(dvTxt(v.x, v.y, v.text, v.anchor, "dvv"));
}
function dvYAxis(svg, L) {
  const right = L.plot.x + L.plot.width;
  for (const t of L.yTicks) {
    svg.appendChild(dvRule(L.plot.x, t.y + 0.5, right, t.y + 0.5, t.isZero));
    svg.appendChild(dvTxt(t.textX, t.textY, t.text, "end"));
  }
}
const dvSlot = (L, count) => (count > 1 ? L.plot.width / (count - 1) : L.plot.width);

// the nine charts, each (props, width, measure) -> svg
function dvBarChart(p, w, measure) {
  const L = LiveCardCharts.layout.barChart(p, w, measure), svg = dvSvg(L, "BarChart", p, "series", dvNames(p.series, "category"));
  dvLegend(svg, L.legend);
  dvYAxis(svg, L);
  for (const x of L.xLabels) dvTickLabel(svg, x.x, x.y, x.text, L.width, L.plot.width / L.xLabels.length - 2, measure);
  dvAxisTitles(svg, L.axisLabels);
  dvBars(svg, L);
  return svg;
}
function dvHorizontalBarChart(p, w, measure) {
  const L = LiveCardCharts.layout.horizontalBarChart(p, w, measure), svg = dvSvg(L, "HorizontalBarChart", p, "series", dvNames(p.series, "category"));
  dvLegend(svg, L.legend);
  const bottom = L.plot.y + L.plot.height;
  for (const t of L.xTicks) {
    svg.appendChild(dvRule(t.x + 0.5, L.plot.y, t.x + 0.5, bottom, t.isZero));
    svg.appendChild(dvTxt(t.textX, t.textY, t.text, "middle"));
  }
  for (const y of L.yLabels) {
    const t = dvFit(y.text, L.plot.x - 8, measure), e = dvTxt(y.x, y.y, t, "end");
    svg.appendChild(t !== y.text ? dvTitled(e, y.text) : e);
  }
  dvAxisTitles(svg, L.axisLabels);
  dvBars(svg, L);
  return svg;
}
function dvLineChart(p, w, measure) {
  const L = LiveCardCharts.layout.lineChart(p, w, measure), svg = dvSvg(L, "LineChart", p, "series", dvNames(p.series, "category"));
  dvLegend(svg, L.legend);
  dvYAxis(svg, L);
  for (const x of L.xLabels) dvTickLabel(svg, x.x, x.y, x.text, L.width, dvSlot(L, L.xLabels.length) - 2, measure);
  dvAxisTitles(svg, L.axisLabels);
  for (const s of L.series) {
    for (const seg of s.segments) svg.appendChild(sv("polyline", { class: dvMarkClass("dvln", s.colorIndex), points: dvPoints(seg) }));
    for (const pt of s.points) {
      svg.appendChild(dvTitled(sv("circle", { class: dvMarkClass("dvpt", s.colorIndex), cx: dvN(pt.x), cy: dvN(pt.y), r: L.dotRadius, "stroke-width": L.dotRingWidth * 2 }), dvPart([pt.label, s.category, pt.valueText])));
    }
  }
  return svg;
}
function dvAreaChart(p, w, measure) {
  const L = LiveCardCharts.layout.areaChart(p, w, measure), svg = dvSvg(L, "AreaChart", p, "series", dvNames(p.series, "category"));
  dvLegend(svg, L.legend);
  dvYAxis(svg, L);
  for (const x of L.xLabels) dvTickLabel(svg, x.x, x.y, x.text, L.width, L.thinnedXLabels ? L.plot.width / 2 : dvSlot(L, L.xLabels.length) - 2, measure);
  dvAxisTitles(svg, L.axisLabels);
  for (const s of L.series) {
    for (const band of s.bands) {
      svg.appendChild(sv("polygon", { class: dvMarkClass("dvband", s.colorIndex), points: dvPoints(band.polygon) }));
      svg.appendChild(sv("polyline", { class: dvMarkClass("dvln", s.colorIndex), points: dvPoints(band.topPoints) }));
    }
  }
  // one hover column per label that has a value: its tooltip lists every series at that label
  const at = new Map();
  for (const s of L.series) for (const pt of s.points) {
    const col = at.get(pt.index) || { x: pt.x, label: pt.label, lines: [] };
    col.lines.push(dvPart([s.category, pt.valueText]));
    at.set(pt.index, col);
  }
  const cols = [...at.entries()].sort((a, b) => a[0] - b[0]).map((e) => e[1]), right = L.plot.x + L.plot.width;
  cols.forEach((col, i) => {
    const left = i === 0 ? (cols.length > 1 ? col.x - (cols[1].x - col.x) / 2 : L.plot.x) : (cols[i - 1].x + col.x) / 2;
    const to = i === cols.length - 1 ? (cols.length > 1 ? col.x + (col.x - cols[i - 1].x) / 2 : right) : (col.x + cols[i + 1].x) / 2;
    const x0 = Math.max(L.plot.x, left), x1 = Math.min(right, to);
    svg.appendChild(dvTitled(sv("rect", { class: "dvhit", x: dvN(x0), y: dvN(L.plot.y), width: dvN(Math.max(1, x1 - x0)), height: dvN(L.plot.height) }), [col.label, ...col.lines].join("\n")));
  });
  return svg;
}
/** The rows under or beside a circle or a bar: a swatch, the name, the value, the share when `percent`. */
function dvRows(svg, rows, measure, percent) {
  const pctW = percent ? Math.ceil(Math.max(0, ...rows.map((r) => measure(r.percentText)))) : 0;
  for (const r of rows) {
    const g = sv("g", { class: "dvrow" }), name = r.isOther ? dvTr("기타", "Other") : r.label;
    const right = r.x + r.width, valueX = right - (percent ? pctW + 8 : 0), valueW = measure(r.valueText);
    g.appendChild(sv("rect", { class: dvMarkClass("dvsw", r.colorIndex), x: dvN(r.x), y: dvN(r.y + 4), width: DV_MARK, height: DV_MARK, rx: 2 }));
    const text = dvFit(name, Math.max(8, valueX - valueW - 8 - (r.x + 13)), measure), label = dvTxt(r.x + 13, r.y + DV_ROW_TEXT, text, "start");
    g.appendChild(text !== name ? dvTitled(label, name) : label);
    g.appendChild(dvTxt(valueX, r.y + DV_ROW_TEXT, r.valueText, "end", "dvv"));
    if (percent) g.appendChild(dvTxt(right, r.y + DV_ROW_TEXT, r.percentText, "end", "dvpc"));
    svg.appendChild(g);
  }
}
function dvPieChart(p, w, measure) {
  const L = LiveCardCharts.layout.pieChart(p, w), svg = dvSvg(L, "PieChart", p, "items", L.slices.map((x) => (x.isOther ? dvTr("기타", "Other") : x.label)));
  const donut = L.innerRadius > 0;
  for (const sl of L.slices) {
    const name = sl.isOther ? dvTr("기타", "Other") : sl.label, tip = dvPart([name, sl.valueText, sl.percentText]);
    let d;
    if (sl.sweepAngle >= 359.99) { // a whole circle has no start and end to draw an arc between
      const R = L.outerRadius, r = L.innerRadius, ring = (rad) => `M${dvN(L.cx - rad)},${dvN(L.cy)}a${dvN(rad)},${dvN(rad)} 0 1 0 ${dvN(2 * rad)},0a${dvN(rad)},${dvN(rad)} 0 1 0 ${dvN(-2 * rad)},0Z`;
      d = ring(R) + (donut ? ring(r) : "");
    } else {
      const big = sl.largeArc ? 1 : 0;
      d = `M${dvN(sl.startX)},${dvN(sl.startY)}A${dvN(L.outerRadius)},${dvN(L.outerRadius)} 0 ${big} 1 ${dvN(sl.endX)},${dvN(sl.endY)}L${dvN(sl.innerEndX)},${dvN(sl.innerEndY)}`
        + (donut ? `A${dvN(L.innerRadius)},${dvN(L.innerRadius)} 0 ${big} 0 ${dvN(sl.innerStartX)},${dvN(sl.innerStartY)}` : "") + "Z";
    }
    svg.appendChild(dvTitled(sv("path", { class: dvMarkClass("dvslice", sl.colorIndex), d, "fill-rule": "evenodd", "stroke-width": L.sliceGap }), tip));
  }
  dvRows(svg, L.rows, measure, true);
  return svg;
}
function dvSingleStackedBarChart(p, w, measure) {
  const L = LiveCardCharts.layout.singleStackedBarChart(p, w), svg = dvSvg(L, "SingleStackedBarChart", p, "items", L.slices.map((x) => x.label));
  for (const sl of L.slices) {
    svg.appendChild(dvTitled(sv("path", { class: dvMarkClass("dvbar", sl.colorIndex), d: dvRound(sl.x, sl.y, sl.width, sl.height, sl.radii) }), dvPart([sl.label, sl.valueText, sl.percentText])));
  }
  dvRows(svg, L.rows, measure, true);
  return svg;
}
function dvRadialChart(p, w, measure) {
  const L = LiveCardCharts.layout.radialChart(p, w), svg = dvSvg(L, "RadialChart", p, "items", L.rings.map((x) => x.label));
  for (const r of L.rings) {
    const g = sv("g", { class: dvMarkClass("dvring", r.colorIndex) }), arc = (x, y, big) => `M${dvN(r.startX)},${dvN(r.startY)}A${dvN(r.radius)},${dvN(r.radius)} 0 ${big} 1 ${dvN(x)},${dvN(y)}`;
    dvTitled(g, dvPart([r.label, r.valueText]));
    g.appendChild(sv("path", { class: "dvtrack", d: arc(r.trackEndX, r.trackEndY, r.trackSweepAngle > 180 ? 1 : 0), "stroke-width": dvN(r.thickness) }));
    if (r.hasArc) g.appendChild(sv("path", { class: "dvarc", d: arc(r.endX, r.endY, r.largeArc ? 1 : 0), "stroke-width": dvN(r.thickness) }));
    svg.appendChild(g);
  }
  dvRows(svg, L.rows, measure, false);
  return svg;
}
function dvRadarChart(p, w, measure) {
  const L = LiveCardCharts.layout.radarChart(p, w, measure), svg = dvSvg(L, "RadarChart", p, "series", dvNames(p.series, "category"));
  dvLegend(svg, L.legend);
  if (L.empty) return svg;
  for (const ring of L.rings) svg.appendChild(sv("polygon", { class: "dvgrid", points: dvPoints(ring.points) }));
  for (const ax of L.axes) svg.appendChild(dvRule(L.cx, L.cy, ax.x, ax.y, false));
  for (const ring of L.rings) svg.appendChild(dvTxt(ring.labelX, ring.labelY, ring.text, "end"));
  for (const ax of L.axes) {
    const e = dvTxt(ax.labelX, ax.labelY, ax.label, ax.anchor);
    svg.appendChild(ax.truncated ? dvTitled(e, ax.rawLabel) : e);
  }
  for (const s of L.series) {
    svg.appendChild(sv("polygon", { class: dvMarkClass("dvser", s.colorIndex), points: dvPoints(s.vertices) }));
    for (const v of s.vertices) {
      if (v.hasValue) svg.appendChild(dvTitled(sv("circle", { class: dvMarkClass("dvpt", s.colorIndex), cx: dvN(v.x), cy: dvN(v.y), r: L.dotRadius }), dvPart([v.label, s.category, v.valueText])));
    }
  }
  return svg;
}
function dvScatterChart(p, w, measure) {
  const L = LiveCardCharts.layout.scatterChart(p, w, measure), svg = dvSvg(L, "ScatterChart", p, "series", dvNames(p.datasets, "name"));
  dvLegend(svg, L.legend);
  const right = L.plot.x + L.plot.width, bottom = L.plot.y + L.plot.height;
  for (const t of L.yTicks) {
    svg.appendChild(dvRule(L.plot.x, t.y + 0.5, right, t.y + 0.5, false));
    svg.appendChild(dvTxt(t.textX, t.textY, t.text, "end"));
  }
  for (const t of L.xTicks) {
    svg.appendChild(dvRule(t.x + 0.5, L.plot.y, t.x + 0.5, bottom, false));
    dvTickLabel(svg, t.textX, t.textY, t.text, L.width, 60, measure);
  }
  dvAxisTitles(svg, L.axisLabels);
  for (const ds of L.datasets) {
    for (const pt of ds.points) {
      const tip = dvPart([ds.name, `x ${pt.xText}`, `y ${pt.yText}`, pt.hasZ ? `z ${pt.zText}` : ""]);
      svg.appendChild(dvTitled(sv("circle", { class: dvMarkClass("dvpt", ds.colorIndex), cx: dvN(pt.x), cy: dvN(pt.y), r: L.dotRadius, "stroke-width": L.dotRingWidth * 2 }), tip));
    }
  }
  return svg;
}
const DV_CHARTS = dict({
  BarChart: dvBarChart, HorizontalBarChart: dvHorizontalBarChart, LineChart: dvLineChart, AreaChart: dvAreaChart, PieChart: dvPieChart,
  SingleStackedBarChart: dvSingleStackedBarChart, RadialChart: dvRadialChart, RadarChart: dvRadarChart, ScatterChart: dvScatterChart,
});
