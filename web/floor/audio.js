/* Opal Works: sound.

   Off until someone turns it on, and silent until the first click or key press
   even then: a browser won't let a page make noise unasked, and neither will
   this one. So the siren can never sound on page load.

   Nothing is recorded. Every sound is synthesized with WebAudio from the notes
   in tables.js (`sound`): a parcel's thunk, a stamp, a verdict's seal, the
   gate's chime and its buzz, a merge chime, a six-note jingle when a job
   sails, and the siren: two voices sweeping slowly between two pitches, kept
   quiet, six seconds at the very most. A conveyor hum, quieter still, is a
   setting of its own: two low notes with their overtones left in, softened by
   a filter, because a pure low tone is one that a laptop's or a television's
   speakers can't play at all. All of it is original: no theme, no jingle
   anyone owns.

   create({ make }) takes the function that makes an AudioContext, so a test
   can hand it a stand-in and read back what was scheduled. No DOM in here. */
(function (OW) {
  const T = OW.tables
  const S = T.sound
  const AL = T.alarm
  const SIREN_MAX_MS = 6000
  const QUIET = 0.0001 // an exponential ramp can't reach zero

  // How long a sound lasts, in ms, from its notes.
  const length = (voices) => Math.max(...voices.map((v) => (v.at || 0) + v.ms))

  function create({ make = null, table = S, warn = (...a) => console.warn(...a) } = {}) {
    let enabled = false
    let paused = false // the tab is hidden: nothing plays, nothing queues up
    let failed = false
    let ctx = null
    let master = null
    let noise = null
    let wantHum = false
    let hum = null // the hum's nodes while it is on
    let siren = null // { until, gain, nodes } while one is sounding
    const playing = [] // when each sound still sounding ends, on the context's clock
    const lastAt = new Map() // sound name -> when it last started

    // Nothing is scheduled on a context that isn't running: it would all sound at once when it started.
    const live = () => enabled && !paused && ctx !== null && ctx.state === 'running'

    // Start or stop the context's clock to match what is wanted, then put the hum right.
    function turn(then) {
      if (!ctx || failed) return
      const run = enabled && !paused
      if ((ctx.state === 'running') === run) { syncHum(); if (run && then) then(); return }
      const asked = run ? ctx.resume() : ctx.suspend()
      Promise.resolve(asked).then(() => { syncHum(); if (run && then && ctx.state === 'running') then() }).catch(() => {})
    }

    // Call this from a click or a key press only: it is what a browser accepts
    // as leave to make sound. `ready` is called once sound can be heard, which
    // is a moment later. -> whether there is sound to unlock.
    function unlock(ready) {
      if (!enabled || failed || !make) return false
      try {
        if (!ctx) {
          ctx = make()
          master = ctx.createGain()
          master.gain.value = table.master
          master.connect(ctx.destination)
        }
      } catch (err) {
        failed = true
        ctx = null
        warn('Opal Works: no sound on this browser', err)
        return false
      }
      turn(ready)
      return true
    }

    // Let go of whatever a gain was scheduled to do, and bring it down quickly from where it is: no click.
    function fade(param, t) {
      const from = Math.max(QUIET, param.value)
      param.cancelScheduledValues(t)
      param.setValueAtTime(from, t)
      param.linearRampToValueAtTime(QUIET, t + 0.08)
    }

    function noiseBuffer() {
      if (noise) return noise
      const n = Math.floor(ctx.sampleRate * 0.25)
      noise = ctx.createBuffer(1, n, ctx.sampleRate)
      const data = noise.getChannelData(0)
      for (let i = 0; i < n; i++) data[i] = Math.random() * 2 - 1
      return noise
    }

    // One note: an oscillator (or a puff of noise) under a quick rise and a fall to nothing.
    function voice(v, start, scale) {
      const at = start + (v.at || 0) / 1000
      const end = at + v.ms / 1000
      const g = ctx.createGain()
      g.gain.setValueAtTime(QUIET, at)
      g.gain.linearRampToValueAtTime(v.gain * scale, at + Math.min(0.008, v.ms / 4000))
      g.gain.exponentialRampToValueAtTime(QUIET, end)
      let src
      if (v.noise) {
        src = ctx.createBufferSource()
        src.buffer = noiseBuffer()
        const f = ctx.createBiquadFilter()
        f.type = 'lowpass'
        f.frequency.value = v.lowpass
        src.connect(f)
        f.connect(g)
      } else {
        src = ctx.createOscillator()
        src.type = v.wave
        const [from, to] = Array.isArray(v.freq) ? v.freq : [v.freq, v.freq]
        src.frequency.setValueAtTime(from, at)
        if (to !== from) src.frequency.exponentialRampToValueAtTime(to, end)
        src.connect(g)
      }
      g.connect(master)
      src.start(at)
      src.stop(end + 0.02)
    }

    // Play a sound from the tables. Too many at once, or the same one again
    // within a moment, and it is simply not played. -> whether it was.
    function play(name, { delayMs = 0, gain = 1 } = {}) {
      const voices = table.sounds[name]
      if (!live() || !voices) return false
      const t = ctx.currentTime
      for (let i = playing.length - 1; i >= 0; i--) if (playing[i] <= t) playing.splice(i, 1)
      const start = t + delayMs / 1000
      if (playing.length >= table.maxVoices) return false
      if (lastAt.has(name) && Math.abs(start - lastAt.get(name)) < table.minGapMs / 1000) return false
      lastAt.set(name, start)
      playing.push(start + length(voices) / 1000)
      for (const v of voices) voice(v, start, gain)
      return true
    }

    // The siren: one at a time, eased in and out, over in six seconds at most
    // (`short`: under two, for an alarm that was already on when sound came on).
    function startSiren({ short = false, delayMs = 0 } = {}) {
      if (!live()) return false
      if (siren && siren.until > ctx.currentTime) return false
      const s = table.siren
      const ms = Math.min(short ? table.shortSirenMs : AL.sirenMs, SIREN_MAX_MS)
      const [rise, fall] = short ? [0.15, 0.4] : [AL.sirenRampMs / 1000, AL.sirenFadeMs / 1000]
      const t = ctx.currentTime + delayMs / 1000
      const end = t + ms / 1000
      const g = ctx.createGain()
      g.gain.setValueAtTime(QUIET, t)
      g.gain.linearRampToValueAtTime(s.gain, t + rise)
      g.gain.setValueAtTime(s.gain, end - fall)
      g.gain.linearRampToValueAtTime(QUIET, end)
      // A slow sweep between the two pitches, as a turning siren sounds going past.
      const sweep = ctx.createOscillator()
      sweep.type = 'sine'
      sweep.frequency.value = s.sweepHz
      const depth = ctx.createGain()
      depth.gain.value = (s.high - s.low) / 2
      sweep.connect(depth)
      const nodes = [sweep]
      for (const cents of [-s.detune, s.detune]) {
        const o = ctx.createOscillator()
        o.type = s.wave
        o.frequency.value = (s.low + s.high) / 2
        o.detune.value = cents
        depth.connect(o.frequency)
        o.connect(g)
        nodes.push(o)
      }
      g.connect(master)
      for (const n of nodes) { n.start(t); n.stop(end + 0.05) }
      siren = { until: end, gain: g, nodes }
      return true
    }

    function stopSiren() {
      if (!siren || !ctx) return
      const t = ctx.currentTime
      if (siren.until > t) {
        fade(siren.gain.gain, t)
        for (const n of siren.nodes) n.stop(t + 0.1)
      }
      siren = null
    }

    // The conveyor hum: there while it is wanted, sound is on and the tab can be seen.
    function syncHum() {
      const on = wantHum && live()
      if (on === (hum !== null)) return
      if (on) {
        const h = table.hum
        const t = ctx.currentTime
        const g = ctx.createGain()
        g.gain.setValueAtTime(QUIET, t)
        g.gain.linearRampToValueAtTime(h.gain, t + 0.6)
        const wobble = ctx.createOscillator()
        wobble.type = 'sine'
        wobble.frequency.value = h.wobbleHz
        const depth = ctx.createGain()
        depth.gain.value = h.gain * 0.3
        wobble.connect(depth)
        depth.connect(g.gain)
        // The notes' overtones are what small speakers can play; the filter takes the buzz off them.
        const soft = ctx.createBiquadFilter()
        soft.type = 'lowpass'
        soft.frequency.value = h.lowpass
        soft.connect(g)
        const nodes = [wobble]
        for (const f of h.freqs) {
          const o = ctx.createOscillator()
          o.type = h.wave
          o.frequency.value = f
          o.connect(soft)
          nodes.push(o)
        }
        g.connect(master)
        for (const n of nodes) n.start(t)
        hum = { gain: g, nodes }
      } else {
        const t = ctx.currentTime
        fade(hum.gain.gain, t)
        for (const n of hum.nodes) n.stop(t + 0.1)
        hum = null
      }
    }

    return {
      unlock, play,
      siren: startSiren,
      quiet: stopSiren,
      // Sound on or off. Turning it on doesn't make a sound by itself: unlock() does, from a click or a key.
      set(on) {
        enabled = on === true
        if (!enabled) { stopSiren(); syncHum() }
        turn()
      },
      hum(on) { wantHum = on === true; syncHum() },
      // The tab went out of sight, or came back.
      pause(on) {
        paused = on === true
        if (paused) { stopSiren(); syncHum() }
        turn()
      },
      state: () => ({
        enabled, paused,
        available: Boolean(make) && !failed,
        unlocked: ctx !== null,
        running: ctx !== null && ctx.state === 'running',
        siren: Boolean(siren && ctx && siren.until > ctx.currentTime),
        humming: hum !== null,
        sounding: ctx ? playing.filter((end) => end > ctx.currentTime).length : 0,
      }),
    }
  }

  OW.audio = { create, length, SIREN_MAX_MS }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
