/* Opal Works: the debug panel (?debug=1).

   For building and showing the page, not for running the factory: the world is
   read-only, and this panel never writes a job file. It takes hold of the demo
   instead (?demo=1): force any job to any stage, into the Alarm Bay for any of
   the causes, and back out of it by any of the ways a person resolves one;
   pause the demo's clock or step it; add a job that arrives now and plays any
   scenario; raise or lower the demo's concurrency, which is how many bays the
   island keeps. With or without the demo it can cut the
   power (every read fails, as when the server stops) and give it back; play
   any event on a job as if a poll had just seen it (a gate result, a verdict,
   the approver's stamp, a new round, a cost), which shows and sounds the
   event and changes nothing; play each sound; pin the quality level. And it
   shows the numbers: frames a second and the script's share of each, the
   quality level, the transit queue, the alarm, the bays, the pools that are
   capped, and the world's authoritative state as JSON.

   Built from DOM nodes and text; nothing here is markup from job data. */
(function (OW) {
  const T = OW.tables
  const STAGES = T.stages.map((s) => s.stage)
  const CAUSES = T.alarm.causes.map((c) => c.kind)
  const RESOLVE = [['feedback', 'build'], ['reject', 'rejected'], ['merged', 'merged']]
  const SOUNDS = Object.keys(T.sound.sounds)
  // An event to play on a job, as the data layer would have made it. (view) -> event
  const EVENTS = [
    ['gate PASS', (v) => ({ type: 'gate-result', job: v.id, round: v.round || 1, result: 'PASS' })],
    ['gate FAIL', (v) => ({ type: 'gate-result', job: v.id, round: v.round || 1, result: 'FAIL' })],
    ['verdict PASS', (v) => ({ type: 'verdict', job: v.id, round: v.round || 1, reviewer: v.reviewers[0] || 'code', verdict: 'PASS', advisory: false })],
    ['verdict CHANGES', (v) => ({ type: 'verdict', job: v.id, round: v.round || 1, reviewer: v.reviewers[0] || 'code', verdict: 'CHANGES', advisory: false })],
    ['approve', (v) => ({ type: 'decision', job: v.id, decision: 'APPROVE' })],
    ['new round', (v) => ({ type: 'new-round', job: v.id, round: (v.round || 1) + 1 })],
    ['coin', (v) => ({ type: 'coin', job: v.id, from: v.cost, to: v.cost + 0.1 })],
  ]

  function el(tag, props, ...children) {
    const node = document.createElement(tag)
    for (const [key, value] of Object.entries(props || {})) {
      if (value === null || value === undefined || value === false) continue
      if (key === 'text') node.textContent = value
      else if (key.startsWith('on')) node.addEventListener(key.slice(2), value)
      else node.setAttribute(key, value === true ? '' : value)
    }
    node.append(...children.flat().filter(Boolean))
    return node
  }

  function create({ app, root }) {
    const demo = app.demo
    const jobs = el('select', { 'aria-label': 'Job', disabled: !demo })
    const stages = el('select', { 'aria-label': 'Stage', disabled: !demo }, STAGES.map((s) => el('option', { value: s, text: s })))
    const scenario = el('select', { 'aria-label': 'Scenario for the job to add', disabled: !demo },
      el('option', { value: '', text: 'each scenario in turn' }), T.demo.scenarios.map((sc) => el('option', { value: sc.name, text: sc.name, title: sc.what })))
    const concurrency = el('span', { text: '' })
    const numbers = el('div', { 'aria-live': 'off' })
    const state = el('pre')
    const details = el('details', {}, el('summary', { text: 'floor state' }), state)
    const button = (text, onclick, extra) => el('button', { type: 'button', text, onclick, disabled: extra && extra.disabled, 'aria-pressed': extra && extra.pressed, 'aria-label': extra && extra.label })

    // Move the chosen job, by rewriting the demo's files for it; the next poll sees it like any other change.
    function force(stage, cause) {
      if (!demo || !jobs.value) return
      demo.force(jobs.value, stage ? { stage, cause } : null)
      app.poll()
    }

    // Show an event on the chosen job. The job's files are not touched.
    function play(make) {
      const view = app.snapshot && app.snapshot.byId.get(jobs.value)
      if (view) app.play(make(view))
    }
    // The page's sounds only play with sound on (S, or the Sound pill): this panel doesn't get round that.
    const sounds = () => !app.audio.state().enabled

    // A new job, down the tube now. The scripted jobs go on as they were.
    const add = button('add a job', () => { demo.add(scenario.value); app.poll(); refresh() }, { disabled: !demo })
    // config.json's concurrency: the island keeps that many bays. It doesn't change how many scripted jobs are at work.
    const bays = (by) => { demo.concurrency(demo.concurrency() + by); app.poll(); refresh() }
    const fewer = button('\u2212', () => bays(-1), { disabled: !demo, label: 'Lower the concurrency: one bay fewer' })
    const more = button('+', () => bays(1), { disabled: !demo, label: 'Raise the concurrency: one bay more' })

    const power = button('cut the power', () => { app.power(!app.cut); power.setAttribute('aria-pressed', String(app.cut)); power.textContent = app.cut ? 'give it back' : 'cut the power' }, { pressed: 'false' })
    const pause = button('pause', () => { demo.pause(!demo.paused); pause.textContent = demo.paused ? 'run' : 'pause'; app.poll() }, { disabled: !demo })

    root.append(...[
      el('h2', { text: 'Debug' }),
      numbers,
      el('div', { class: 'row' }, el('span', { text: 'power' }), power),
      el('div', { class: 'row' }, el('span', { text: 'job' }), jobs, stages, button('force', () => force(stages.value, null), { disabled: !demo }), button('release', () => force(null), { disabled: !demo })),
      el('div', { class: 'row' }, el('span', { text: 'add' }), scenario, add),
      el('div', { class: 'row' }, el('span', { text: 'bays' }), fewer, concurrency, more),
      el('div', { class: 'row' }, el('span', { text: 'escalate' }), CAUSES.map((c) => button(c, () => force('needs-human', c), { disabled: !demo }))),
      el('div', { class: 'row' }, el('span', { text: 'resolve' }), RESOLVE.map(([name, stage]) => button(name, () => force(stage, null), { disabled: !demo }))),
      el('div', { class: 'row' }, el('span', { text: 'clock' }), pause, button('+5 s', () => { demo.step(5); app.poll() }, { disabled: !demo }), button('+30 s', () => { demo.step(30); app.poll() }, { disabled: !demo })),
      el('div', { class: 'row' }, el('span', { text: 'event' }), EVENTS.map(([name, make]) => button(name, () => play(make)))),
      el('div', { class: 'row' }, el('span', { text: 'sound' }), SOUNDS.map((name) => button(name, () => app.audio.play(name))),
        button('siren', () => app.audio.siren()), button('short siren', () => app.audio.siren({ short: true })), button('quiet', () => app.audio.quiet())),
      el('div', { class: 'row' }, el('span', { text: 'quality' }), OW.quality.MODES.map((mode) => button(mode, () => app.set('quality', mode)))),
      demo ? null : el('div', { text: 'Forcing jobs and the clock need ?demo=1: the real factory is read-only. Events play on real jobs too: they show, and change nothing.' }),
      details,
    ].filter(Boolean))
    root.hidden = false

    function refresh() {
      const snapshot = app.snapshot
      const i = app.inspect()
      if (demo) {
        const [n, held] = [demo.concurrency(), demo.extras()]
        concurrency.textContent = `concurrency ${n}`
        fewer.disabled = n <= 1
        more.disabled = n >= T.demo.maxConcurrency
        // The demo holds only so many added jobs at once; each is tidied away like any other, in time.
        add.disabled = held >= T.demo.maxExtras
        add.title = `${held} of ${T.demo.maxExtras} added jobs on the island`
      }
      if (snapshot) {
        const ids = snapshot.jobs.map((v) => v.id)
        if (jobs.dataset.shown !== ids.join()) {
          const keep = jobs.value
          jobs.replaceChildren(...snapshot.jobs.map((v) => el('option', { value: v.id, text: `${v.num} ${v.stage}` })))
          jobs.dataset.shown = ids.join()
          if (ids.includes(keep)) jobs.value = keep
        }
        for (const o of jobs.options) { const v = snapshot.byId.get(o.value); if (v && o.textContent !== `${v.num} ${v.stage}`) o.textContent = `${v.num} ${v.stage}` }
      }
      const world = app.world
      if (!i || !world) return
      const bays = world.pads.filter((p) => p.station === 'build')
      const live = i.alarm.incidents.map((x) => `${x.job.split('-')[0]} ${x.phase}`).join(', ')
      numbers.textContent = [
        `${i.fps} fps, ${i.frameMs.toFixed(1)} ms of script a frame`,
        `quality ${i.quality.mode}: ${i.quality.name} (screen ${i.quality.refresh} Hz), canvas ${i.canvas.width}x${i.canvas.height}`,
        `queue ${i.queue.active} playing, ${i.queue.waiting} waiting`,
        `bays ${bays.filter((p) => !p.free).length}/${bays.length}${world.racks.length ? `, on the rack ${world.racks.map((r) => `${r.station} ${r.count}`).join(', ')}` : ''}`,
        `alarm ${i.alarm.waiting ? `on, ${i.alarm.waiting} waiting` : 'calm'}${live ? ` (${live})` : ''}`,
        `siren ${i.alarm.siren.toFixed(2)}, wash ${i.alarm.haze.toFixed(2)}`,
        `power ${i.power.on ? 'on' : 'out'} ${Math.round(i.power.run * 100)}%`,
        `camera ${i.tour.mode}${i.tour.mode === 'follow' && i.tour.follow ? ` ${i.tour.follow.split('-')[0]}` : ''} x${i.look.f.toFixed(2)}`,
        `pools ${Object.entries(i.pools).map(([k, v]) => `${k} ${Array.isArray(v) ? v.join('/') : v}`).join(', ')}`,
        `sound ${sounds() ? 'off' : `on${app.audio.state().unlocked ? '' : ' (waiting for a click)'}, ${app.audio.state().sounding} sounding`}`,
        `news ${app.news().announcer.waiting} to say, ${app.news().announcer.dropped} dropped`,
        demo ? `clock ${demo.seconds().toFixed(0)} s${demo.paused ? ' (paused)' : ''}, forced ${demo.forced().size}, added ${demo.extras()}` : null,
      ].filter(Boolean).join(' · ')
      if (details.open) {
        state.textContent = JSON.stringify({
          alarm: world.alarm,
          products: world.products.map((p) => ({ id: p.id, station: p.station, slot: p.slot, facets: p.facets })),
          crew: world.crew.filter((c) => !c.offDuty).map((c) => c.key),
          people: world.people.map((p) => p.who),
          districts: Object.fromEntries(world.districts.map((d) => [d.id, d.count])),
        }, null, 1)
      }
    }
    setInterval(refresh, 500)
    refresh()
    return { refresh }
  }

  OW.debug = { create }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
