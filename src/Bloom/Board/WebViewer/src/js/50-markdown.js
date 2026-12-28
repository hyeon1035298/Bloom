// A small Markdown renderer that only ever builds DOM nodes (no HTML string from a participant's text is parsed):
// headings, paragraphs, bullet / numbered / task lists, quotes, fenced code, rules, and inline bold, italic, code, links.
function mdInline(text, into) {
  const re = /(`[^`\n]+`)|(\*\*[^*\n]+\*\*)|(\*[^*\s][^*\n]*\*)|(\[[^\]\n]+\]\([^)\s]+\))|(https?:\/\/[^\s<>()]+[^\s<>().,;:!?'"])/g;
  let last = 0, m;
  while ((m = re.exec(text))) {
    if (m.index > last) into.appendChild(document.createTextNode(text.slice(last, m.index)));
    const t = m[0];
    if (m[1]) into.appendChild(h("code", t.slice(1, -1)));
    else if (m[2]) into.appendChild(h("strong", t.slice(2, -2)));
    else if (m[3]) into.appendChild(h("em", { style: { fontStyle: "italic" } }, t.slice(1, -1)));
    else {
      const label = m[4] ? t.slice(1, t.indexOf("](")) : t;
      const href = m[4] ? t.slice(t.indexOf("](") + 2, -1) : t;
      if (/^https?:\/\//i.test(href)) into.appendChild(h("a", { href, target: "_blank", rel: "noopener noreferrer nofollow" }, label));
      else into.appendChild(document.createTextNode(label));
    }
    last = m.index + t.length;
  }
  if (last < text.length) into.appendChild(document.createTextNode(text.slice(last)));
  return into;
}
/** `onToggle(lineIndex, checked)` makes task boxes clickable (edit links). Returns { el, tasks, done }. */
function renderMarkdown(source, onToggle) {
  const root = h("div.md");
  const lines = str(source).replace(/\r\n?/g, "\n").split("\n").slice(0, 2000);
  let tasks = 0, done = 0, list = null, listKind = "", para = null;
  const flush = () => { list = null; listKind = ""; para = null; };
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i];
    if (/^```/.test(line)) {
      const code = [];
      for (i++; i < lines.length && !/^```/.test(lines[i]); i++) code.push(lines[i]);
      root.appendChild(h("pre", h("code", code.join("\n"))));
      flush(); continue;
    }
    if (!line.trim()) { flush(); continue; }
    let m;
    if ((m = /^(#{1,6})\s+(.*)$/.exec(line))) { root.appendChild(mdInline(m[2], h("h" + Math.min(3, m[1].length)))); flush(); continue; }
    if (/^\s*([-*_])(\s*\1){2,}\s*$/.test(line)) { root.appendChild(h("hr")); flush(); continue; }
    if ((m = /^\s*>\s?(.*)$/.exec(line))) { root.appendChild(mdInline(m[1], h("blockquote"))); flush(); continue; }
    if ((m = /^\s*[-*+]\s+\[( |x|X)\]\s+(.*)$/.exec(line))) {
      if (listKind !== "task") { list = h("ul.tasks"); root.appendChild(list); listKind = "task"; para = null; }
      const checked = m[1] !== " ", index = i;
      tasks++; if (checked) done++;
      const label = mdInline(m[2], h("span"));
      const mark = { role: "checkbox", "aria-checked": String(checked), "aria-label": label.textContent, html: checked ? ic("check", 10, 3.4) : "" };
      const box = onToggle
        ? h("button.check" + (checked ? ".done" : ""), { ...mark, type: "button", onclick: (e) => { e.stopPropagation(); onToggle(index, !checked); } })
        : h("i.check" + (checked ? ".done" : ""), { ...mark, "aria-readonly": "true" });
      list.appendChild(h("li.todo" + (checked ? ".done" : ""), box, label));
      continue;
    }
    if ((m = /^\s*[-*+]\s+(.*)$/.exec(line))) {
      if (listKind !== "ul") { list = h("ul"); root.appendChild(list); listKind = "ul"; para = null; }
      list.appendChild(mdInline(m[1], h("li"))); continue;
    }
    if ((m = /^\s*\d{1,3}[.)]\s+(.*)$/.exec(line))) {
      if (listKind !== "ol") { list = h("ol"); root.appendChild(list); listKind = "ol"; para = null; }
      list.appendChild(mdInline(m[1], h("li"))); continue;
    }
    if (para) { para.appendChild(h("br")); mdInline(line, para); }
    else { flush(); para = mdInline(line, h("p")); root.appendChild(para); }
  }
  return { el: root, tasks, done };
}
/** `text` with the task on line `lineIndex` checked or cleared. */
function toggleTask(text, lineIndex, checked) {
  const nl = str(text).includes("\r\n") ? "\r\n" : "\n";
  const lines = str(text).split(/\r?\n/);
  if (lineIndex < 0 || lineIndex >= lines.length) return text;
  lines[lineIndex] = lines[lineIndex].replace(/^(\s*[-*+]\s+\[)( |x|X)(\])/, (_, a, __, c) => a + (checked ? "x" : " ") + c);
  return lines.join(nl);
}
