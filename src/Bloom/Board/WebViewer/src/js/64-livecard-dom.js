// Live cards (kind "Ui") drawn as DOM from the tree 62-openui-core.js evaluates out of a card's ui.program and
// ui.state. Each card keeps one controller, so its element outlives a redraw. For now a card shows its header and an
// empty body; the controls come with the renderer.
const uiCards = new Map(); // card id → controller (the element, the card it was drawn from)

function cardUi(it, v) {
  let c = uiCards.get(it.id);
  if (!c) {
    c = uiController(it);
    c.el = h("div.card.live", c.cin = h("div.cin"));
    uiCards.set(it.id, c);
  }
  c.it = it; c.v = v;
  const el = c.el;
  el.dataset.id = it.id; el.dataset.kind = it.kind;
  Object.assign(el.style, { left: it.x + "px", top: it.y + "px", width: it.w + "px", transform: it.rotation ? `rotate(${it.rotation}deg)` : "" });
  const pin = el.querySelector(":scope > .lockpin");
  if (it.locked && !pin) el.appendChild(h("i.lockpin", { title: "고정됨", html: ic("pin", 12, 2) }));
  else if (!it.locked && pin) pin.remove();
  uiDraw(c);
  return el;
}
const uiController = (it) => ({ id: it.id, it, v: null });
/** The card drawn read only, for the document view. */
function uiStatic(it) {
  return h("div.a2", uiBody(uiController(it)));
}
/** Forgets the cards no longer on the board; with no view (the share ended), every card. */
function uiPrune(v) {
  for (const id of uiCards.keys()) if (!v || !v.byId.has(id) || v.byId.get(id).kind !== "Ui") uiCards.delete(id);
}
function uiDraw(c) {
  clear(c.cin).append(
    h("div.chead.lhead", h("b.grow.cut", c.v ? cardTitle(c.it, c.v) : str(c.it.ui && c.it.ui.title)), h("span.chipx.live", "라이브")),
    h("div.a2", uiBody(c)));
}
/** The card's body: empty until the renderer draws its program. */
function uiBody(c) {
  return h("div.a2body", { data: { program: c.it.ui && typeof c.it.ui.program === "string" && c.it.ui.program ? "1" : "0" } });
}
