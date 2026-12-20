/* Opal Works: the alarm, as numbers.

   When a job needs a human the island has an accident: a shake, a siren, a
   rescue cart, and then a calm alarm that can run for days. This file is the
   timing of all of it, as pure functions of the plain numbers in tables.js
   (`alarm`, `power`, `tour`), with no drawing and no DOM, so a test can hold
   every one of them against the limits that matter:

     nothing flashes more than three times a second;
     no full-screen light changes by more than a tenth in one frame;
     the settled beacon pulses once a second at most;
     the accident, the siren and the rescue start in that order and are over
       inside ten seconds.

   The siren is a slowly turning cone of light and a gentle shift of the
   island's color. It is never a strobe. */
(function (OW) {
  const T = OW.tables
  const AL = T.alarm
  const PW = T.power
  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v))
  const CAUSES = new Map(AL.causes.map((c) => [c.kind, c]))

  // What the accident for a cause looks like; a cause nobody could read is the plain stall.
  const cause = (kind) => CAUSES.get(kind) || CAUSES.get('unknown')

  // One live escalation runs this long, from the poll that saw it to the calm after.
  const totalMs = Math.max(AL.accidentMs, AL.sirenDelayMs + AL.sirenMs, AL.rescueDelayMs + AL.rescueMaxMs)

  // How loud the siren is (0..1), `ms` after the poll that saw the escalation:
  // nothing while the accident plays, a rise, the full effect, a fall to calm.
  function siren(ms) {
    const t = ms - AL.sirenDelayMs
    if (t <= 0 || t >= AL.sirenMs) return 0
    return Math.min(1, t / AL.sirenRampMs, (AL.sirenMs - t) / AL.sirenFadeMs)
  }

  // Which part of a live escalation is playing.
  function phase(ms) {
    if (ms < 0 || ms >= totalMs) return 'settled'
    if (ms < AL.sirenDelayMs) return 'accident'
    return ms < AL.rescueDelayMs ? 'siren' : 'rescue'
  }

  // The screen-space shake at the moment of the accident: a few pixels, gone in under half a second.
  function shake(ms) {
    if (ms < 0 || ms >= AL.shakeMs) return { x: 0, y: 0 }
    const amp = AL.shakePx * (1 - ms / AL.shakeMs) ** 2
    return { x: Math.sin(ms * 0.081) * amp, y: Math.cos(ms * 0.113) * amp * 0.6 }
  }

  // Where the cone of light points, in radians: once round every coneRevMs.
  const cone = (ms) => ((ms % AL.coneRevMs) / AL.coneRevMs) * Math.PI * 2

  // A beacon lamp while the siren is on: a turning lamp seen from the side, sirenBeaconHz times a second.
  const sirenBeacon = (ms) => 0.5 - 0.5 * Math.cos((ms / 1000) * AL.sirenBeaconHz * Math.PI * 2)

  // The settled alarm's beacon (0..1): one slow pulse per waiting job, in a row, then a pause.
  function settledBeacon(ms, waiting) {
    const n = clamp(Math.floor(waiting), 0, AL.maxPulses)
    if (!n) return 0
    const t = ms % (n * AL.settledPulseMs + AL.settledGapMs)
    if (t >= n * AL.settledPulseMs) return 0
    return Math.sin(((t % AL.settledPulseMs) / AL.settledPulseMs) * Math.PI) ** 2
  }

  // The island's shift toward magenta, eased: it comes up with the siren and
  // drains away once nothing is escalated. -> the new level, never more than ambientShift.
  function ambient(level, sirenLevel, dt) {
    const want = AL.ambientShift * clamp(sirenLevel, 0, 1)
    const up = (AL.ambientShift * dt) / AL.ambientRampMs
    const down = (AL.ambientShift * dt) / AL.calmMs
    return clamp(level + clamp(want - level, -down, up), 0, AL.ambientShift)
  }

  // ---- Power: what the lights do when the factory can't be read -----------------

  // A district's lights as the power goes or comes back. `rank` is where it
  // sits across the island (0 the leftmost, 1 the rightmost): the lights come
  // back left to right. -> the new level, floor..1.
  function power(level, on, sinceMs, rank, dt) {
    const span = 1 - PW.floor
    if (!on) return Math.max(PW.floor, level - (span * dt) / PW.fadeMs)
    const starts = clamp(rank, 0, 1) * (PW.recoverMs - PW.riseMs)
    return sinceMs < starts ? level : Math.min(1, level + (span * dt) / PW.riseMs)
  }

  // ---- The Tour camera: what to watch ---------------------------------------------

  // The shot the Tour camera should hold after `event`, given the one it holds
  // now (or null). One thing at a time, and an escalation always takes it.
  function shot(current, event, now) {
    const urgent = event.type === 'move' && event.to === 'needs-human'
    if (!urgent && event.type !== 'move' && event.type !== 'arrive') return current
    const busy = current !== null && now < current.until
    if (busy && !urgent) return current
    return { job: event.job, urgent, since: now, until: now + (urgent ? totalMs : T.tour.shotMs) }
  }

  // The largest step any full-screen light takes in one frame, as a share of
  // full brightness: what the photosensitivity limit is about.
  function worstFrameStep(frameMs = AL.slowestFrameMs) {
    return Math.max(
      (AL.ambientShift * frameMs) / AL.ambientRampMs,
      (AL.ambientShift * frameMs) / AL.calmMs,
      (PW.veil * frameMs) / PW.fadeMs,
      (PW.veil * frameMs) / PW.riseMs,
    )
  }

  // Everything on the island that blinks, in times a second.
  const flashRates = () => ({
    siren: AL.sirenBeaconHz,
    settled: 1000 / AL.settledPulseMs,
    cone: 1000 / AL.coneRevMs,
    key: AL.keyBlinkHz,
    gate: T.timing.flashHz,
  })

  OW.alarm = { cause, totalMs, siren, phase, shake, cone, sirenBeacon, settledBeacon, ambient, power, shot, worstFrameStep, flashRates }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
