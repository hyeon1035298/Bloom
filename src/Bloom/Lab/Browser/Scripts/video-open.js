// Puts the video file in a <video> of the page and reports its size and length, or why it cannot be played (and what the
// browser says about the common types, so a caller can tell a missing codec from a broken file).
async (src, loadMs) => {
  const v = document.createElement('video')
  v.id = 'v'
  v.muted = true
  v.preload = 'auto'
  v.playsInline = true
  document.body.appendChild(v)
  const once = (name) => new Promise((r) => v.addEventListener(name, r, { once: true }))
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms))
  const types = ['video/mp4; codecs="avc1.42E01E"', 'video/mp4; codecs="hvc1.1.6.L93.B0"', 'video/mp4; codecs="av01.0.05M.08"', 'video/webm; codecs="vp8"', 'video/webm; codecs="vp9"', 'video/ogg; codecs="theora"', 'video/quicktime']
  const canPlay = Object.fromEntries(types.map((t) => [t, v.canPlayType(t)]))
  v.src = src
  const state = await Promise.race([once('loadeddata').then(() => 'ok'), once('error').then(() => 'error'), sleep(loadMs).then(() => 'timeout')])
  if (state !== 'ok') return { error: state === 'error' ? 'code ' + v.error?.code + ' ' + (v.error?.message ?? '') : 'no data in ' + loadMs + ' ms', canPlay }
  if (!isFinite(v.duration)) {
    // a recording without a length: seeking to the end makes the browser work it out
    v.currentTime = 1e101
    await Promise.race([once('seeked'), sleep(5000)])
    v.currentTime = 0
    await Promise.race([once('seeked'), sleep(5000)])
  }
  return { w: v.videoWidth, h: v.videoHeight, duration: v.duration, canPlay }
}
