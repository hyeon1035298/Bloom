// Scrolls through the page once so lazy images and reveal animations have run; returns the page height.
// From extract-taste measure.mjs (MIT, Copyright (c) 2026 Julien Thibeaut; third_party/ExtractTaste/License.txt).
// Runs in the page through Runtime.evaluate (awaitPromise); its value comes back as JSON.
(async () => {
  const s = (ms) => new Promise((r) => setTimeout(r, ms))
  const H = () => document.documentElement.scrollHeight
  for (let y = 0; y < Math.min(H(), 20000); y += innerHeight * 0.8) { scrollTo(0, y); await s(160) }
  scrollTo(0, 0); await s(600)
  return Math.min(H(), 20000)
})()
