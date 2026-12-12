// 문서 보기: the same board read top to bottom — the overview, then each frame's cards in reading order.
let docSig = "";
function renderDoc() {
  const v = view();
  if (!v || U.view !== "doc") return;
  const sig = S.reducer.version + "|" + v.items.length + "|" + blobUrl.size;
  if (sig === docSig) return;
  docSig = sig;
  const page = h("div.page", h("h1", str(v.meta.title) || "제목 없는 보드"), h("div.lede", `카드 ${v.items.length} · 프레임 ${v.frames.length} · 코멘트 ${v.comments.length}`));
  if (str(v.meta.overviewMarkdown).trim()) page.appendChild(h("div.blk", renderMarkdown(v.meta.overviewMarkdown).el));
  const reading = (a, b) => (Math.abs(a.y - b.y) > 40 ? a.y - b.y : a.x - b.x);
  const groups = v.frames.slice().sort(reading).map((f) => ({ title: str(f.title) || "이름 없는 프레임", color: cssHex(f.colorTag), items: v.items.filter((i) => i.frameId === f.id).sort(reading) }));
  const loose = v.items.filter((i) => !i.frameId || !v.frames.some((f) => f.id === i.frameId)).sort(reading);
  if (loose.length) groups.push({ title: v.frames.length ? "프레임 밖 카드" : "카드", color: null, items: loose });
  for (const g of groups) {
    if (!g.items.length) continue;
    page.appendChild(h("h2", h("i", { style: { background: g.color } }), g.title));
    for (const it of g.items) page.appendChild(docBlock(it, v));
  }
  if (!v.items.length) page.appendChild(h("div.note", "아직 카드가 없습니다."));
  clear(D.doc).appendChild(page);
}
function docBlock(it, v) {
  const head = h("b", h("span.cut", cardTitle(it, v)), h("small", KIND_LABEL[it.kind]), h("span.grow"),
    h("button.btn.ghost.sm", { type: "button", html: ic("aim", 12, 1.9), onclick: () => focusCard(it.id) }, "보드에서 보기"));
  const blk = h("div.blk", { data: { id: it.id } }, head);
  switch (it.kind) {
    case "Markdown": blk.appendChild(renderMarkdown(str(it.markdown && it.markdown.text)).el); break;
    case "Sticky": blk.appendChild(h("div.quote", { data: { slot: str(it.sticky && it.sticky.colorSlot, "Amber") } }, str(it.sticky && it.sticky.text))); break;
    case "Ui": blk.appendChild(uiStatic(it)); break;
    case "Image": blk.appendChild(h("div", { "data-art": "" }, assetImg(it.image && it.image.assetHash, it.image && it.image.extension, cardTitle(it, v)))); break;
    case "Compare": { const c = it.compare || {}; blk.appendChild(h("div.pairimg", { "data-art": "" }, assetImg(c.assetHashA, c.extensionA, "이전"), assetImg(c.assetHashB, c.extensionB, "이후"))); break; }
    case "ColorToken": { const sc = tokenScale(it.colorToken || {}); if (sc.colors.length) { const st = scaleStrip(sc, 28, 7); st.dataset.art = ""; blk.append(st, h("div.steplabs", { style: { marginTop: "5px" } }, sc.steps.map((n) => h("span.steplab.num", String(n))))); } break; }
    case "Typo": blk.appendChild(h("div", { style: { overflow: "hidden", wordBreak: "keep-all", overflowWrap: "anywhere" } }, typoSpec(it.typo || {}))); break;
    case "FilePin": { const p = it.filePin || {}; blk.appendChild(h("div.note", { style: { marginTop: "0" } }, `${bytesLabel(p.bytes)} · ${str(p.storageMode, "Embedded") !== "LocalPath" ? "보드에 내장" : "호스트 PC 전용"}`)); break; }
    default: { const a = it.aiTask || {}; blk.appendChild(h("div.md", { style: { color: "var(--dim)" } }, `${(AI_STATUS[a.status] || AI_STATUS.Running)[0]} · ${str(a.summary) || "요약이 아직 없습니다"}`)); }
  }
  return blk;
}
