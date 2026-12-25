/* Opal Works: the team's data. Stands where data.js's store does, but reads one
   file, the team snapshot the reader writes (snapshot.json, format 1), instead
   of a factory's jobs/ folder. The demo still goes through data.js.

   Each entry becomes the same plain view data.js makes from a job.json, so the
   world, the HUD and the news don't know the difference. What is the team's own:

   - a job's id is `<factory>/<job>`, so two factories' 001s never collide, and
     its number is its Jira key, which is unique on the floor;
   - a view's `repo` (its tag, its pennant, its dock) is its factory;
   - a hint names the factory whose person has to act.

   A snapshot older than T.team.staleMs, by the server's own clock, means the
   reader has stopped: the poll fails, and the power goes out. A `reader_error`
   is the reader saying it can't read Jira: a note, and the power stays on. A
   factory the reader marks `online: false` has only its own jobs dimmed.

   No drawing and no DOM: the file comes through read(), which gives
   { text, served, written } (the response's Date and Last-Modified, in ms or
   NaN) or throws, with a `status` when the server answered. */
(function (OW) {
  const T = OW.tables
  const D = OW.data
  const FORMAT = 1

  const isObject = (v) => v !== null && typeof v === 'object' && !Array.isArray(v)
  const text = (v) => (typeof v === 'string' && v ? v : null)

  // "10:42", with the day when it wasn't today.
  function clock(ms, nowMs) {
    const at = new Date(ms)
    const time = at.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })
    return at.toDateString() === new Date(nowMs).toDateString() ? time
      : `${at.toLocaleDateString([], { day: 'numeric', month: 'short' })}, ${time}`
  }
  const timed = (word) => (when, nowMs) => (Number.isFinite(Date.parse(when)) ? ` ${word} ${clock(Date.parse(when), nowMs)}` : '')
  const since = timed('since')
  const at = timed('at')

  // ---- Factories --------------------------------------------------------------

  // Each factory's color: its own if the snapshot gives one, else one from the
  // board's palette, picked by its name so it stays put as other factories come
  // and go. Two that pick the same one: the later name takes the next free.
  function factoryColors(factories, isColor) {
    const palette = T.repoColors
    const taken = new Set()
    const colors = new Map()
    for (const name of Object.keys(factories).sort()) {
      const own = isObject(factories[name]) ? text(factories[name].color) : null
      if (own && isColor(own)) { colors.set(name, own); continue }
      let h = 0
      for (const c of name) h = (h * 31 + c.codePointAt(0)) >>> 0
      const free = palette.findIndex((_, i) => !taken.has((h + i) % palette.length))
      const n = free === -1 ? -1 : (h + free) % palette.length
      taken.add(n)
      colors.set(name, n === -1 ? D.hashColor(name) : palette[n])
    }
    return colors
  }

  // ---- One job ------------------------------------------------------------------

  const prNumber = (url) => { const m = /\/(\d+)\/?(?:[?#].*)?$/.exec(url || ''); return m ? Number(m[1]) : null }

  function links(entry, pr) {
    const out = [{ text: entry.key, url: D.webUrl(entry.url) }]
    if (D.webUrl(entry.job.pr_url)) out.push({ text: pr ? `PR #${pr}` : 'PR', url: entry.job.pr_url })
    return out
  }

  // What the job waits for, and whose it is to do: this page can't act on a job, and neither can its other viewers.
  function hint(view, hasPr) {
    const pr = view.pr ? `PR #${view.pr}` : 'its PR'
    const todo = view.stage === 'needs-decision' ? 'approve the spec or send it back'
      : view.stage === 'needs-human' ? (hasPr ? `merge ${pr} to approve, or give feedback` : 'give feedback')
      : view.stage === 'parked' ? 'reopen the ticket or put its label back to resume, or reject the job'
      : view.stage !== 'handoff' ? null
      : view.kind === 'files' ? 'run the files on the ticket, then close it'
      : `${view.kind === 'both' ? 'run the files, then ' : ''}${hasPr ? `merge ${pr}` : 'open a PR from the job\'s branch and merge it'}`
    return todo ? [`${view.factory}: ${todo}`] : []
  }

  function toView(entry, config, factories, nowMs) {
    const job = entry.job
    const pr = prNumber(job.pr_url)
    const reviews = isObject(job.reviews) ? job.reviews : {}
    const view = D.normalize(job.job, {
      id: job.job, title: text(entry.summary) || entry.key, stage: job.stage,
      round: job.round, round_limit: job.round_limit, deliverable: job.kind || 'code',
      intake: { risk: job.risk, surfaces: job.surfaces },
      // The property lists the routed reviewers' verdicts, not their models.
      agents: { reviewers: Object.fromEntries(Object.keys(reviews).map((r) => [r, null])) },
      repo: entry.factory, cost_usd: job.cost_usd, tokens: job.tokens, started: job.started, ended: job.ended,
      pr, pr_url: job.pr_url, issue_ref: entry.key, issue_url: entry.url,
    }, config, nowMs)
    view.id = `${entry.factory}/${job.job}`
    view.num = entry.key
    view.factory = entry.factory
    view.builds = text(job.repo)
    if (!Number.isFinite(job.cost_usd)) view.cost = null // not recorded yet, or the factory doesn't share it
    view.links = links(entry, pr)
    view.hint = hint(view, D.webUrl(job.pr_url) !== null)
    view.verdicts = D.verdictsFromJob(view, { gate: job.gate, reviews })
    if (view.stage === 'needs-human') {
      const known = Object.prototype.hasOwnProperty.call(D.CAUSES, job.cause)
      view.cause = { kind: known ? job.cause : 'unknown', text: known ? D.CAUSES[job.cause] : null, keyNeeded: false }
    }
    // #6: a factory that isn't running. Its own jobs dim; everyone else's go on. One that said it
    // was stopping is "stopped at"; one that just went quiet is "offline since" its last word.
    const f = isObject(factories[entry.factory]) ? factories[entry.factory] : {}
    view.offline = f.online !== false ? null
      : f.stopped === true ? `${entry.factory} stopped${at(f.last_seen, nowMs)}`
      : `${entry.factory} offline${since(f.last_seen, nowMs)}`
    return view
  }

  // ---- The whole snapshot ---------------------------------------------------------

  const whole = (e) => isObject(e) && text(e.factory) && text(e.key) && isObject(e.job) && text(e.job.job) && text(e.job.stage)

  function build(raw, { nowMs, isColor }) {
    const factories = isObject(raw.factories) ? raw.factories : {}
    const entries = (Array.isArray(raw.jobs) ? raw.jobs : []).filter(whole)
    for (const e of entries) if (!isObject(factories[e.factory])) factories[e.factory] = {}
    const colors = factoryColors(factories, isColor)
    const config = {
      concurrency: T.team.minBays, maxRounds: 3,
      // The reader leaves finished jobs out once they are old, so none are hidden here.
      doneDays: { compact: T.team.doneCompactDays, hide: null },
      repoColors: colors,
    }
    const byId = new Map()
    for (const e of entries) { const v = toView(e, config, factories, nowMs); if (!byId.has(v.id)) byId.set(v.id, v) }
    const jobs = [...byId.values()]
    const running = jobs.filter((v) => v.live).length
    // A bay for each job at work, whichever factory's; past the ceiling the rack takes them, as in Opal.
    config.concurrency = Math.min(T.team.maxBays, Math.max(T.team.minBays, running))
    // A dock per factory while the harbor has room; past that, plain docks rather than another factory's.
    const docks = colors.size <= T.harbor.docks.length ? colors : new Map()
    const counts = jobs.map((v) => v.tokens).filter((t) => t !== null)
    const costs = jobs.map((v) => v.cost).filter((c) => c !== null)
    const err = isObject(raw.reader_error) ? raw.reader_error : null
    return {
      at: nowMs, jobs, byId,
      problems: jobs.filter((v) => !v.known).map((v) => `${v.num} (${v.factory}) has unknown stage "${v.stage}"`),
      hidden: 0, hiddenIds: new Set(), hideDays: null,
      config: { ...config, repoColors: docks },
      running,
      factories: colors,
      cost: costs.length || !jobs.length ? costs.reduce((a, b) => a + b, 0) : null,
      tokens: counts.length ? counts.reduce((a, b) => a + b, 0) : null,
      note: err ? `The team reader can't read Jira: ${text(err.kind) || 'unknown trouble'}${since(err.at, nowMs)}` : null,
    }
  }

  // ---- The store ----------------------------------------------------------------------

  // `still` is for a sample file: its clock stands at the moment it was made, and it is never stale.
  function createStore({ read, now = () => Date.now(), isColor = () => false, still = false }) {
    let last = null // the last good snapshot
    let everOk = false
    let inflight = null
    let seq = 0
    let ahead = 0 // how far the server's clock is ahead of this screen's
    let fixed = null

    const time = () => (fixed === null ? now() + ahead : fixed)
    const trouble = (message, title = null) => Object.assign(new Error(message), { title })

    async function fetchRaw() {
      let got
      try { got = await read() } catch (err) {
        if (err && err.status === 404) throw trouble('No snapshot.json next to this page: the team reader hasn\'t written one yet', 'No team snapshot')
        throw err
      }
      let raw
      try { raw = JSON.parse(got.text) } catch { throw trouble('snapshot.json isn\'t JSON', 'Can\'t read the team snapshot') }
      if (!isObject(raw)) throw trouble('snapshot.json isn\'t a team snapshot', 'Can\'t read the team snapshot')
      if (raw.format !== FORMAT) throw trouble(`Reload this page: the team snapshot is in format ${JSON.stringify(raw.format)}, and this page reads format ${FORMAT}`, 'This page is out of date')
      return { raw, served: got.served, written: got.written }
    }

    async function run() {
      const first = !everOk
      const failed = (error, title) => ({ ok: false, seq: ++seq, first, snapshot: last, events: [], error, title })
      try {
        const { raw, served, written } = await fetchRaw()
        const made = Date.parse(raw.generated_at)
        if (still) fixed = Number.isFinite(made) ? made : now()
        else ahead = Number.isFinite(served) ? served - now() : 0
        const nowMs = time()
        const next = build(raw, { nowMs, isColor })
        const from = Number.isFinite(written) ? written : made
        // `!(<=)`: a snapshot whose age can't be told is not taken for a fresh one.
        if (!still && !(nowMs - from <= T.team.staleMs)) {
          // Opened while the reader is down: what it last saw is still worth showing, in the dark.
          if (!last) last = next
          return failed(`No word from the team reader${Number.isFinite(from) ? ` since ${clock(from, nowMs)}` : ''}`, 'The team reader has stopped')
        }
        const events = first ? [] : D.diff(last, next)
        last = next
        everOk = true
        return { ok: true, seq: ++seq, first, snapshot: next, events }
      } catch (err) {
        return failed(err && err.message ? err.message : String(err), (err && err.title) || null)
      }
    }

    return {
      poll() {
        if (!inflight) inflight = run().finally(() => { inflight = null })
        return inflight
      },
      now: time,
      get snapshot() { return last },
    }
  }

  OW.team = { createStore, build, factoryColors, FORMAT }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
