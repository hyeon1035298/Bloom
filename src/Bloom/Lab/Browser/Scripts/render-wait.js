// Waits until a page has finished drawing, then says how: 'done' (the page set window.__done = true), 'loaded' (the page
// never uses __done: fonts are ready and two frames have painted) or 'timeout' (__done stayed false).
// A page that reports itself defines window.__done = false before it loads and sets it true when its last draw is done;
// one that sets it only at the end is still waited for during graceMs after the fonts are ready.
async (maxMs, graceMs) => {
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms))
  await document.fonts.ready
  if (window.__done === undefined) await sleep(graceMs)
  const end = Date.now() + maxMs
  while (window.__done !== undefined && window.__done !== true) {
    if (Date.now() > end) return 'timeout'
    await sleep(50)
  }
  // the last paint is in the surface when two frames have passed (a hidden tab has none: the sleep ends the wait)
  await Promise.race([new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r))), sleep(250)])
  return window.__done === true ? 'done' : 'loaded'
}
