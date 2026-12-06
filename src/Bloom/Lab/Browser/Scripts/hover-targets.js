// The first screen's actions as boxes, with their transition.
// From extract-taste measure.mjs (MIT, Copyright (c) 2026 Julien Thibeaut; third_party/ExtractTaste/License.txt).
// Runs in the page through Runtime.evaluate (awaitPromise); its value comes back as JSON.
(() => {
    const seen = new Set(), out = []
    const vis = (el) => { const r = el.getBoundingClientRect(), cs = getComputedStyle(el); return r.width > 16 && r.height > 12 && r.width < 600 && r.top >= 0 && r.bottom <= innerHeight && cs.visibility !== 'hidden' && +cs.opacity > 0 }
    const filled = (el) => { const cs = getComputedStyle(el); return !/rgba\(0, 0, 0, 0\)|transparent/.test(cs.backgroundColor) || parseFloat(cs.borderTopWidth) > 0 }
    const all = [...document.querySelectorAll('a[href], button')].filter(vis)
    const pick = (list, n) => { for (const el of list) { if (out.length >= 4 || n <= 0) break; const k = el.textContent.trim().slice(0, 30); if (!k || seen.has(k)) continue; seen.add(k); n--; const r = el.getBoundingClientRect(), cs = getComputedStyle(el)
      out.push({ x: r.x, y: r.y, w: r.width, h: r.height, label: k, transition: cs.transitionDuration === '0s' ? 'no transition' : cs.transitionProperty.slice(0, 50) + ' ' + cs.transitionDuration.split(',')[0] + ' ' + cs.transitionTimingFunction.split(/,(?![^(]*\))/)[0] }) } }
    pick(all.filter(filled), 2)
    pick(all.filter((el) => !filled(el)), 2)
    return out
  })()
