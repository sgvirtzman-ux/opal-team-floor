/* Opal Works: what the page gives up to keep its frame rate.

   ?quality=high draws everything, always. ?quality=low draws the plain
   version, always. ?quality=auto (the default) starts with everything and
   steps down the levels in tables.js when frames come too slowly, in the
   order the tables give them: fewer particles first, then no glow, then a
   smaller canvas stretched to fit. When frames come easily again for a good
   while it steps back up, one level at a time, and waits twice as long before
   trying a step that didn't hold.

   "Too slowly" is measured against the screen, not against 60: a display that
   refreshes 30 times a second can't show more, and giving things up for it
   would buy nothing. The renderer times a few empty frames at the start and
   tells the governor what the screen can do.

   A step is judged by what it did. On a machine with no graphics card a
   smaller canvas can cost more than it saves, because stretching it to the
   screen is work too. So a step down that leaves the frame rate lower than
   before is undone, and not tried again.

   Pure: no drawing and no DOM. The renderer feeds it one frame rate a second. */
(function (OW) {
  const Q = OW.tables.quality
  const MODES = ['auto', 'high', 'low']
  const LAST = Q.levels.length - 1

  // The screen's refresh rate, from the gaps between frames that did no work:
  // the shorter gaps are the screen's own beat, the longer ones a busy page.
  function refreshOf(gaps) {
    const sorted = gaps.filter((g) => g > 0).sort((a, b) => a - b)
    if (sorted.length < 5) return Q.targetFps
    const beat = sorted[Math.floor(sorted.length * 0.2)]
    return Math.min(240, Math.max(20, Math.round(1000 / beat)))
  }

  const mean = (list) => list.reduce((a, b) => a + b, 0) / list.length

  function createGovernor({ mode = 'auto' } = {}) {
    let refresh = Q.targetFps
    let level = 0
    let cap = LAST // the lowest level worth going to: below it, giving more up only made things worse
    let changedAt = -Infinity
    let slowSince = null
    let fastSince = null
    let slow = [] // the last few slow seconds: what a step down has to beat
    let trial = null // a step down still being judged: { before, got }
    let raisedAt = null // when it last stepped up: a step down soon after means that step didn't hold
    let upAfter = Q.upAfterMs

    const pin = () => { level = mode === 'low' ? Q.low : mode === 'high' ? 0 : level }
    const target = () => Math.min(Q.targetFps, refresh)

    function move(to, now) {
      level = to
      changedAt = now
      slowSince = null
      fastSince = null
      slow = []
    }

    function set(next) {
      mode = MODES.includes(next) ? next : 'auto'
      if (mode === 'auto') { level = 0; cap = LAST; upAfter = Q.upAfterMs; raisedAt = null }
      changedAt = -Infinity
      slowSince = null
      fastSince = null
      slow = []
      trial = null
      pin()
    }
    set(mode)

    return {
      set,
      // What the screen can do, timed by the renderer.
      calibrate(gaps) { refresh = refreshOf(gaps) },
      // Frames stopped for a while (a hidden tab): what was measured before no longer counts.
      rest(now) { changedAt = now; slowSince = null; fastSince = null; slow = []; trial = null },
      // One second's frame rate. -> the level to draw at from now on.
      sample(fps, now) {
        if (mode !== 'auto' || now - changedAt < Q.settleMs) return level
        if (trial) {
          // The last step down, judged by what it did: worse than before, and it is undone for good.
          trial.got.push(fps)
          if (trial.got.length < Q.judgeSamples) return level
          const worse = mean(trial.got) < trial.before * Q.worseShare
          trial = null
          if (worse) { cap = level - 1; move(level - 1, now); return level }
        }
        const want = target()
        if (fps < want * Q.downShare) {
          fastSince = null
          if (slowSince === null) slowSince = now
          slow = [...slow, fps].slice(-Q.judgeSamples)
          // Under the floor there is no waiting to see whether it passes.
          const under = fps < Q.floorFps * (want / Q.targetFps)
          if (level < cap && (under || now - slowSince >= Q.downAfterMs)) {
            if (raisedAt !== null && now - raisedAt < Q.regretMs) upAfter = Math.min(upAfter * 2, Q.upAfterMaxMs)
            const before = mean(slow)
            move(level + 1, now)
            trial = { before, got: [] }
          }
        } else if (fps >= want * Q.upShare) {
          slowSince = null
          slow = []
          if (fastSince === null) fastSince = now
          if (level > 0 && now - fastSince >= upAfter) { move(level - 1, now); raisedAt = now }
        } else {
          slowSince = null
          fastSince = null
          slow = []
        }
        return level
      },
      state: () => ({ mode, level, ...Q.levels[level], refresh, target: target(), cap, upAfterMs: upAfter }),
    }
  }

  OW.quality = { createGovernor, refreshOf, MODES }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
