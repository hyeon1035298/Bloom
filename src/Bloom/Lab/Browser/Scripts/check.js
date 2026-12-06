// The canvas gate: problems to fix, warnings and the items to shoot.
// From extract-taste measure.mjs (MIT, Copyright (c) 2026 Julien Thibeaut; third_party/ExtractTaste/License.txt). One regex escape in the repeated-headline test (the whitespace class) is kept here; measure.mjs loses it inside its template literal.
// Runs in the page through Runtime.evaluate (awaitPromise); its value comes back as JSON.
(async () => {
  await document.fonts.ready
  await new Promise((r) => setTimeout(r, 600))
  const problems = [], warnings = []
  const tpls = [...document.querySelectorAll('template[data-name]')]
  const header = [...document.body.childNodes].find((n) => n.nodeType === 8 && /Rules:/.test(n.textContent))?.textContent ?? ''
  if (!header) problems.push('No header comment with Feels / Rules / Swaps / Avoid.')
  if (/\bSOURCE\b|\bDATE\b|FAMILY|URL, file name|one line, in plain words/.test(header) || /Taste · SOURCE/.test(document.title)) problems.push('The header or <title> still has template placeholders.')
  const rules = (header.split(/Rules:/)[1] || '').split(/\n\s*(Swaps|Avoid):/)[0].split('\n').filter((l) => /^\s*-\s/.test(l))
  if (rules.length < 3 || rules.length > 6) problems.push('Rules: ' + rules.length + ' found; write 3–6.')
  rules.filter((l) => !/\d/.test(l)).forEach((l) => problems.push('Rule without a number: ' + l.trim()))
  const short = (l) => l.trim().slice(2, 60) + '…'
  rules.filter((l) => l.trim().length > 130).forEach((l) => problems.push('Rule longer than one line (' + l.trim().length + ' chars, keep ≤ 130): ' + short(l)))
  rules.filter((l) => /\b[xy]\s*[=:]?\s*\d|\(\s*≈?\s*\d+\s*,\s*\d+\s*\)|\bat\s+[xy]\b/i.test(l)).forEach((l) => problems.push('Rule pins a position, which only fits the source: say it as a share or a relation (“text starts at 52% of the width”): ' + short(l)))
  const vars = [...document.querySelectorAll('head style')].map((s) => s.textContent).join('\n').match(/--(?!canvas)[\w-]+\s*:/g) || []
  if (vars.length < 4) problems.push('Put the taste’s values in :root (--taste-ink, --taste-ground, --taste-sans, --taste-ease…), at least 4, and use them in the pieces.')
  const named = (re) => tpls.some((t) => re.test(t.dataset.name || ''))
  if (!named(/^Palette\b/i)) problems.push('No “Palette · …” piece: a swatch for every colour in use, with hex, role and where it appears.')
  if (!named(/^Fonts?\b/i)) problems.push('No “Fonts · …” piece: a card per family with its weights and uses (skip only for a still without text).')
  if (!named(/^Type scale\b/i)) problems.push('No “Type scale · …” piece: every text style in use, labelled role · weight · size/line · tracking.')
  if (!named(/^Signature\b/i)) problems.push('No “Signature · …” piece: the moment people remember from the source, drawn at full fidelity, up to 960 wide.')
  if (!named(/^Application\b/i)) problems.push('No “Application · …” piece: the taste on an element the source does not have.')
  const kind = (t) => (/^(Layout|Signature)\b/i.exec(t.dataset.name || '') || [''])[0].toLowerCase()
  const wide = tpls.filter((t) => +t.dataset.w > 720)
  const bad = wide.filter((t) => !kind(t) || (kind(t) === 'signature' && +t.dataset.w > 960))
  if (bad.length || wide.filter((t) => kind(t) === 'layout').length > 1 || wide.filter((t) => kind(t) === 'signature').length > 1) problems.push('Pieces are elements, not sections: only one Layout piece and one Signature piece (≤ 960) may be wider than 720 (' + wide.map((t) => t.id + ' ' + t.dataset.w).join(', ') + ').')
  if (tpls.length < 6 || tpls.length > 14) problems.push(tpls.length + ' items; make 6–14.')
  const seen = new Set(), names = new Set()
  for (const t of tpls) {
    if (seen.has(t.id)) problems.push('Duplicate id: ' + t.id); seen.add(t.id)
    if (names.has(t.dataset.name)) problems.push('Duplicate name: ' + t.dataset.name); names.add(t.dataset.name)
    if (!t.dataset.w) warnings.push(t.id + ': no data-w; it falls back to 640.')
    if (/TEMPLATE EXAMPLE/.test(t.innerHTML)) problems.push(t.id + ': still the example from the template.')
  }
  const ctx = new OffscreenCanvas(8, 8).getContext('2d')
  const width = (f) => { ctx.font = '40px ' + f; return ctx.measureText('mmmmmmmmmmlli WQ@#gy 0123').width }
  const generic = /^(serif|sans-serif|monospace|cursive|fantasy|system-ui|ui-[a-z-]+|-apple-system|blinkmacsystemfont|math|emoji|inherit|initial)$/i
  const missing = new Set()
  const items = []
  const grounds = []
  const big = {}
  const lum = (c) => { const m = (c || '').match(/[\d.]+/g); if (!m || (m[3] !== undefined && +m[3] === 0)) return null; const [r, g, b] = m.map(Number); return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255 }
  for (const sec of document.querySelectorAll('.tc-item')) {
    const id = sec.dataset.id, tpl = document.getElementById(id), host = sec.querySelector('.tc-preview'), root = host.shadowRoot
    const src = tpl.innerHTML
    const fams = new Set()
    for (const el of root.querySelectorAll('*')) {
      const cs = getComputedStyle(el)
      if ([...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim())) fams.add(cs.fontFamily.split(',')[0].replace(/["']/g, '').trim())
      const urls = [el.getAttribute('src'), el.getAttribute('href'), cs.backgroundImage, cs.maskImage].join(' ').match(/https?:[^"')\s]+/g)
      if (urls) urls.forEach((u) => warnings.push(id + ': loads ' + u.slice(0, 90) + ' — never the source’s own images or files.'))
    }
    const hb = host.getBoundingClientRect()
    // the text itself, not its box: a centred line in a full-width block is fine
    const edge = [...root.querySelectorAll('*')].find((el) => [...el.childNodes].some((n) => {
      if (n.nodeType !== 3 || !n.textContent.trim()) return false
      const range = document.createRange(); range.selectNodeContents(n); const r = range.getBoundingClientRect()
      return r.width > 0 && (r.left - hb.left < 2 || hb.right - r.right < 2)
    }))
    if (edge) warnings.push(id + ': text touches the frame edge ("' + edge.textContent.trim().slice(0, 30) + '"); keep the source’s side margin inside the piece.')
    for (const f of fams) if (!generic.test(f) && ['monospace', 'serif'].every((b) => width('"' + f + '", ' + b) === width(b))) missing.add(f + ' (in ' + id + ')')
    const frame = sec.querySelector('.tc-frame')
    if (tpl.dataset.h && (host.scrollHeight > frame.clientHeight + 1 || [...root.children].some((c) => c.scrollHeight > c.clientHeight + 1 && getComputedStyle(c).overflow === 'visible'))) warnings.push(id + ': content is taller than data-h=' + tpl.dataset.h + ' and is cut off.')
    if (/transition|animation|@keyframes/.test(src) && !/prefers-reduced-motion/.test(src)) problems.push(id + ': has motion but no prefers-reduced-motion rule.')
    if (/<(button|a |input|select|textarea)/.test(src) && !/:focus-visible/.test(src)) problems.push(id + ': interactive but no :focus-visible style.')
    if (!/:host\s*\{[^}]*background/.test(src)) warnings.push(id + ': :host has no background; the source’s ground is part of the taste.')
    grounds.push(lum(getComputedStyle(host).backgroundColor))
    // large lines, to catch the same headline shown in several pieces
    for (const el of root.querySelectorAll('*')) {
      const own = [...el.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent).join('').replace(/\s+/g, ' ').trim().toLowerCase()
      if (own.length < 4 || parseFloat(getComputedStyle(el).fontSize) < 28) continue
      ;(big[own] ||= new Set()).add(id)
    }
    const grey = [...root.querySelectorAll('*')].find((el) => {
      const cs = getComputedStyle(el), r = el.getBoundingClientRect(), hint = (el.className + ' ' + (el.getAttribute('aria-label') || '') + ' ' + (el.getAttribute('role') || '')).toLowerCase()
      if (r.width < 100 || r.height < 80 || el.textContent.trim() || cs.backgroundImage !== 'none' || el.children.length > 1 || el.querySelector('svg, canvas, img, video')) return false
      if (!/photo|image|img|picture|media|device|screen|product|hero|shot|thumb|cover/.test(hint)) return false
      const m = cs.backgroundColor.match(/[\d.]+/g); if (!m || (m[3] !== undefined && +m[3] === 0)) return false
      const [r0, g0, b0] = m.map(Number), mx = Math.max(r0, g0, b0), mn = Math.min(r0, g0, b0)
      return mx - mn < 14
    })
    if (grey) warnings.push(id + ': a flat grey box stands in for a picture (.' + String(grey.className).split(' ')[0] + '); draw it in the source’s colours and light.')
    items.push({ id, w: +tpl.dataset.w || 640 })
  }
  for (const [line, ids] of Object.entries(big)) if (ids.size > 1) problems.push('“' + line + '” is a large line in ' + [...ids].join(', ') + ': each piece gets its own copy, so the canvas shows more of the taste.')
  missing.forEach((f) => problems.push('Font not loaded, falling back: ' + f + '. Add its <link> in <head> or swap it.'))
  return { problems, warnings, items, title: document.title }
})()
