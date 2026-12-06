// Shows the frame of the page's <video> at `t` seconds and waits until it has been presented, so a screenshot taken now
// shows that frame; gives back the time it stopped at.
async (t, presentMs) => {
  const v = document.getElementById('v')
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms))
  if (Math.abs(v.currentTime - t) > 0.001) {
    const seeked = new Promise((r) => v.addEventListener('seeked', r, { once: true }))
    v.currentTime = t
    await Promise.race([seeked, sleep(5000)])
  }
  // a frame already on screen is not presented again: the sleep ends the wait
  await Promise.race([new Promise((r) => v.requestVideoFrameCallback(() => r())), sleep(presentMs)])
  return v.currentTime
}
