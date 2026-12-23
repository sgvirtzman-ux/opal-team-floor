/* Opal Works: start-up. Reads the URL and what was chosen last time, picks
   where the jobs come from (the team snapshot, the sample, or the demo), and runs the loop:
   poll, place, show, say.

   ?source=fixture    the repo's sample snapshot instead of the real one, for
                      working on the floor: serve the repo's root, not web/
   ?demo=1            the scripted demo instead of the team's jobs
   &seed=<n>          make the demo repeatable
   &speed=<x>         run the demo's clock x times faster
   &at=<seconds>      start the demo's clock here, to watch one part of it
   &freeze=<seconds>  hold the demo at one moment, for screenshots
   ?camera=overview|tour|follow   which camera to start with
   ?sound=1           sound on (still silent until the first click or key)
   ?quality=auto|high|low         what to draw when frames are short
   ?kiosk=1           a wall display: no status, links or menu; starts in Tour;
                      hides the pointer and the controls after three idle
                      seconds; goes fullscreen on the first click
   ?debug=1           the debug panel: force a demo job to a stage, add a demo
                      job, change the demo's concurrency, play an event or a
                      sound, cut the power, pause the clock, see the numbers

   The camera, sound, hum, quality and motion choices made on the page are
   remembered in localStorage; the URL wins (prefs.js). */
(function (OW) {
  const T = OW.tables
  const params = new URLSearchParams(location.search)
  const on = (name) => OW.prefs.flag(params, name) === true
  const number = (name) => {
    const v = Number(params.get(name))
    return params.get(name) && Number.isFinite(v) ? v : null
  }

  // What was chosen: by the link, last time, or nobody yet.
  const stored = OW.prefs.storage(() => window.localStorage)
  const prefs = OW.prefs.resolve(params, stored)
  const remember = (key, value) => OW.prefs.remember(stored, key, value)
  // Less motion: the system's own setting, or the Menu's.
  const system = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null
  const lessMotion = () => prefs.motion === 'less' || Boolean(system && system.matches)

  // The team snapshot, with the two times that tell its age by the server's clock.
  async function readSnapshot(url) {
    if (location.protocol === 'file:') {
      throw new Error('Opened as a file, so Opal Works can\'t read the team snapshot. Serve it over HTTP (README.md says how), or add ?demo=1 for the demo')
    }
    const res = await fetch(url, { cache: 'no-store' })
    if (!res.ok) throw Object.assign(new Error(`${url}: HTTP ${res.status}`), { status: res.status })
    const time = (name) => Date.parse(res.headers.get(name) || '')
    return { text: await res.text(), served: time('Date'), written: time('Last-Modified') }
  }

  const demo = on('demo') ? OW.demo.createSource({ seed: number('seed'), speed: number('speed'), freeze: number('freeze'), at: number('at') }) : null
  // The debug panel can cut the power: every read then fails the way it does when the server is gone.
  const sample = !demo && params.get('source') === 'fixture'
  let cut = false
  const gone = () => Promise.reject(new TypeError('Failed to fetch (power cut from the debug panel)'))
  const isColor = (c) => CSS.supports('color', c)
  const store = demo
    ? OW.data.createStore({ source: { text: (url) => (cut ? gone() : demo.text(url)), list: (url) => (cut ? gone() : demo.list(url)) }, now: demo.now, isColor })
    : OW.team.createStore({ read: () => (cut ? gone() : readSnapshot(sample ? '../fixtures/team-snapshot.json' : 'snapshot.json')), isColor, still: sample })

  let snapshot = null
  let world = null
  let hovered = null // the job under the pointer or the keyboard
  let opened = null // the job whose panel is open
  let opener = null // what to give focus back to when the panel closes
  let alarmed = null // the job that just came to need a human: the plate is its, while the siren is on
  let followed = null // the job the Follow camera stays with
  let moved = null // the job that moved last: whom Follow takes up when it has nobody
  let lastSeq = 0
  let snapNext = false
  let failures = 0

  // ---- Sound: off until asked for, silent until a click or a key -------------------

  const AudioContext = window.AudioContext || window.webkitAudioContext
  const audio = OW.audio.create({ make: AudioContext ? () => new AudioContext() : null })
  audio.set(prefs.sound)
  audio.hum(prefs.hum)

  const waiting = () => (world ? world.alarm.waiting.length : 0)

  // Sound was asked for by the link or last time: it still waits for the first
  // click or key, which is the only leave a browser takes. An alarm that is
  // already on is then said once, briefly: the siren's full six seconds are
  // for an escalation seen as it happens.
  let greeted = false
  function firstTouch() {
    audio.unlock(() => {
      if (!greeted && waiting()) audio.siren({ short: true })
      greeted = true
      hud.sound(audio.state())
    })
  }
  document.addEventListener('pointerdown', firstTouch, true)
  document.addEventListener('keydown', firstTouch, true)

  // A choice made on the page. It is itself a click or a key, so sound can start with it.
  function setSound(wanted) {
    prefs.sound = wanted
    remember('sound', wanted)
    audio.set(wanted)
    // Heard at once, so it is plain that it is on: the short siren if a job is waiting, a chime if not.
    if (wanted) audio.unlock(() => { if (!waiting() || greeted) audio.play('chime'); else audio.siren({ short: true }); greeted = true; hud.sound(audio.state()) })
    hud.sound(audio.state())
  }

  // The renderer says when a sound belongs; this is which sound.
  function onSound(name, opts) {
    if (name === 'quiet') return audio.quiet()
    if (name !== 'alarm') return void audio.play(name, opts)
    // The accident, then the siren as its light comes up.
    audio.play('thunk')
    audio.siren({ delayMs: T.alarm.sirenDelayMs })
  }

  // ---- The page ---------------------------------------------------------------------

  const hud = OW.hud.create({
    demo: Boolean(demo),
    sample,
    alerts: prefs.alerts,
    onOpen: open,
    onClose: close,
    onHover: (id) => { hovered = id; show() },
    onCamera: (mode) => setCamera(mode, true),
    // The camera by hand, from the keys. A wall display has none.
    free: !prefs.kiosk,
    held: () => Boolean(view && view.held()),
    onZoom: (dir) => { if (view) view.zoom(dir) },
    onPan: (x, y) => { if (view) view.pan(x, y) },
    onSound: setSound,
    onSetting: set,
  })
  const view = OW.render.create({
    canvas: document.getElementById('floor'),
    layer: document.getElementById('products'),
    places: document.getElementById('districts'),
    still: Boolean(demo && demo.frozen),
    reduced: lessMotion(),
    camera: prefs.camera,
    free: !prefs.kiosk,
    quality: prefs.quality,
    onOpen: open,
    onHover: (id) => { hovered = id; show() },
    // A district's name was clicked: the list, narrowed to the jobs there.
    onDistrict: (id) => {
      const d = world && world.districts.find((x) => x.id === id)
      if (d) hud.tray(true, { focus: true, district: { id: d.id, name: d.name } })
    },
    onSound,
    // The camera was moved by hand while it followed a job: it is the Map view now, a choice made on the page like any other.
    onHand: () => { prefs.camera = 'overview'; remember('camera', 'overview'); showCamera() },
  })
  if (!view) {
    // No canvas to draw on: the list is the page.
    document.body.classList.add('no-canvas')
    hud.tray(true)
  }

  const ticker = OW.news.createTicker()
  const announcer = OW.news.createAnnouncer({ say: hud.say })

  // ---- Choices ------------------------------------------------------------------------

  // The Follow camera stays with the job someone opened or pointed at; with
  // nobody chosen, with whichever moved last.
  function retarget() {
    const there = (id) => (id && snapshot && snapshot.byId.has(id) ? id : null)
    followed = there(opened) || there(followed) || there(hovered) || there(moved)
      || (snapshot && snapshot.jobs.some((v) => v.live) ? snapshot.jobs.filter((v) => v.live).pop().id : null)
    if (view) view.follow(followed)
  }

  function showCamera() {
    const v = prefs.camera === 'follow' && followed && snapshot ? snapshot.byId.get(followed) : null
    hud.camera(prefs.camera, v ? v.num : null)
  }

  // Which camera; a choice made on the page is remembered.
  function setCamera(mode, keep = false) {
    prefs.camera = mode
    if (keep) remember('camera', mode)
    if (mode === 'follow') retarget()
    if (view) view.mode(mode)
    showCamera()
  }

  function showSettings() {
    hud.settings({ hum: prefs.hum, motion: prefs.motion, system: Boolean(system && system.matches), quality: prefs.quality, drawing: view ? view.inspect().quality : null })
  }

  function applyMotion() {
    document.body.classList.toggle('less-motion', lessMotion())
    if (view) view.motion(lessMotion())
    showSettings()
  }

  // One of the page's other choices: hum, motion, quality, and whether the list of waiting jobs is folded away.
  function set(key, value) {
    prefs[key] = value
    remember(key, value)
    if (key === 'hum') audio.hum(value)
    if (key === 'motion') applyMotion()
    if (key === 'quality' && view) view.quality(value)
    showSettings()
  }

  if (system) {
    // Safari before 14 has only addListener.
    if (system.addEventListener) system.addEventListener('change', applyMotion)
    else if (system.addListener) system.addListener(applyMotion)
  }

  // ---- ?kiosk=1: a wall display -------------------------------------------------------

  if (prefs.kiosk) {
    document.body.classList.add('kiosk')
    let idle = 0
    const wake = () => {
      document.body.classList.remove('idle')
      clearTimeout(idle)
      idle = setTimeout(() => document.body.classList.add('idle'), T.hud.idleMs)
    }
    for (const type of ['pointermove', 'pointerdown', 'keydown']) document.addEventListener(type, wake, { passive: true })
    wake()
    // A browser only goes fullscreen when asked from a click.
    document.addEventListener('click', () => {
      const page = document.documentElement
      if (document.fullscreenElement || !page.requestFullscreen) return
      try { Promise.resolve(page.requestFullscreen()).catch(() => {}) } catch { /* not allowed here: stay in the window */ }
    }, { once: true })
  }

  // ---- Jobs: open, close, show ----------------------------------------------------------

  function open(id, from) {
    opened = id
    opener = from || document.activeElement
    if (prefs.camera === 'follow') { followed = id; if (view) view.follow(id) }
    show({ focus: true })
  }

  function close() {
    opened = null
    show()
    if (opener && opener.isConnected) opener.focus()
    opener = null
  }

  // The HUD and the focus ring, from what is known now.
  function show({ focus = false } = {}) {
    if (!snapshot) return
    if (opened && !snapshot.byId.has(opened)) opened = null
    if (hovered && !snapshot.byId.has(hovered)) hovered = null
    // While its siren is on, a job that just came to need a human has the plate, unless someone is looking at another.
    const live = alarmed && performance.now() < alarmed.until && snapshot.byId.has(alarmed.id) && snapshot.byId.get(alarmed.id).stage === 'needs-human'
    if (alarmed && !live) alarmed = null
    // The Follow camera's job has the plate when nobody is pointing at another.
    const following = prefs.camera === 'follow' && followed && snapshot.byId.has(followed) ? followed : null
    const focused = snapshot.byId.get(hovered || opened || (live ? alarmed.id : null) || following) || null
    hud.banner(snapshot.problems)
    hud.alerts(snapshot)
    hud.plate(focused, snapshot)
    hud.items(snapshot)
    hud.panel(opened ? snapshot.byId.get(opened) : null, store.now(), { focus })
    hud.note(snapshot.note || null)
    showCamera()
    if (view && hud.menuOpen) hud.quality(view.inspect().quality)
    if (view) view.select(focused ? focused.id : null)
  }

  // What a poll saw, in plain words: on the ticker for the eye, and one sentence at a time for a screen reader.
  function tell(result) {
    if (result.first) announcer.push(OW.news.summary(result.snapshot))
    const at = new Date().toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    for (const e of result.events) {
      const text = OW.news.words(e, result.snapshot.byId.get(e.job))
      if (!text) continue
      const urgent = OW.news.urgent(e)
      ticker.add(text, { urgent, at })
      announcer.push(text, { urgent })
    }
    hud.ticker(ticker.list())
  }

  async function poll() {
    const result = await store.poll()
    if (result.seq <= lastSeq) return // the same poll, already handled
    lastSeq = result.seq
    if (!result.ok) {
      // The last known world stays up, with the power out; the lantern says why the factory can't be read.
      hud.status(false, result.snapshot ? 'connection lost' : 'no connection')
      hud.outage(result.error, Boolean(result.snapshot), result.title)
      // Opened during the outage, but there is something to show: the team as the reader last saw it.
      if (!world && result.snapshot) {
        snapshot = result.snapshot
        world = OW.state.place(snapshot, null)
        if (view) view.update(world, snapshot, null)
        show()
      }
      if (view) view.power(false)
      audio.hum(false)
      // More than one poll missed: what happened meanwhile is not replayed when it is back.
      if (++failures > 1) snapNext = true
      return
    }
    failures = 0
    hud.outage(null)
    if (view) view.power(true)
    audio.hum(prefs.hum)
    snapshot = result.snapshot
    world = OW.state.place(snapshot, world)
    for (const e of result.events) if (e.type === 'move' || e.type === 'arrive') moved = e.job
    // The Follow camera's job is gone, or it never had one: take up whoever moved last.
    if (prefs.camera === 'follow' && !(followed && snapshot.byId.has(followed))) retarget()
    // First load, a hidden tab, or the first poll after coming back: no replay, just the state.
    const animate = !result.first && !document.hidden && !snapNext
    snapNext = false
    if (view) view.update(world, snapshot, animate ? result.events : null)
    if (animate) {
      const escalation = result.events.filter((e) => e.type === 'move' && e.to === 'needs-human').pop()
      if (escalation) {
        alarmed = { id: escalation.job, until: performance.now() + OW.alarm.totalMs }
        setTimeout(show, OW.alarm.totalMs + 50)
      }
    }
    tell(result)
    show()
    hud.status(true, `${demo ? 'demo' : sample ? 'sample' : 'team'} · ${new Date().toLocaleTimeString()}`)
  }

  document.addEventListener('visibilitychange', () => {
    // Out of sight: no frames and no sound. Polling goes on, so the world is right when it is back.
    audio.pause(document.hidden)
    if (document.hidden) return
    snapNext = true
    if (view) view.snap()
    poll()
  })

  document.body.classList.toggle('less-motion', lessMotion())
  hud.sound(audio.state())
  showCamera()
  showSettings()

  poll()
  setInterval(poll, demo ? T.timing.pollMs : T.team.pollMs)

  // For checking the page by hand, and for the debug panel.
  OW.app = {
    store, demo, poll, audio, prefs, setCamera, setSound, set,
    get snapshot() { return snapshot },
    get world() { return world },
    get cut() { return cut },
    get followed() { return followed },
    // Cut the power, or give it back: every read fails while it is cut.
    power(off) { cut = off === true; poll() },
    // Show one event as if a poll had just seen it. Nothing about the job changes.
    play(event) { if (view && world) view.update(world, snapshot, [event]) },
    news: () => ({ ticker: ticker.list(), announcer: announcer.size() }),
    inspect: () => (view ? view.inspect() : null),
    camera: () => (view ? view.camera() : null),
  }
  if (on('debug')) OW.debug.create({ app: OW.app, root: document.getElementById('debug') })
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
