// A live card's data parts (Table and the nine charts) drawn as DOM from their evaluated props. None is drawn yet:
// uiDataPart answers null and the card leaves the part out.
const UI_DATA_PARTS = new Set(["Table", "BarChart", "HorizontalBarChart", "LineChart", "AreaChart", "PieChart", "RadarChart", "RadialChart", "ScatterChart", "SingleStackedBarChart"]);

/** The element for a data part `n` (a node whose type is in UI_DATA_PARTS); null for any other node. Nothing is drawn yet. */
function uiDataPart(n) {
  if (!n || !UI_DATA_PARTS.has(n.type)) return null;
  return null; // a data part: drawn here once its renderer comes
}
