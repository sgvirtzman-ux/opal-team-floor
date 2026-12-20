/* Opal Works: the art kit.

   The palette, and a pen that draws in the island's isometric space: chunky
   rounded blocks, drums, shapes laid flat on a floor or upright on a wall, soft
   additive glows. Everything on the island is drawn with it, in code. There are
   no image files and no outlines: an edge is a step in value, or a rim of light.

   No new hues. Every color is one of the board's tokens (dashboard.html :root)
   mixed with black or white. Magenta means a human or an alarm and nothing
   else; green means PASS and nothing else. The one exception is skin (cast.js).

   A pen draws one of two variants of the same scene: lit, or dim (light = 0),
   where every surface falls to deep shadow and only rims and pilot lamps show.
   The renderer bakes both and fades between them, district by district. */
(function (OW) {
  const HALF_W = 32 // a tile is 64 by 32 screen pixels at zoom 1, and one z is 32 up
  const HALF_H = 16
  const UP = 32

  const C = {
    void: '#05070f', black: '#000000', white: '#ffffff',
    charcoal: '#0b0f1b', card: '#0f1424', line: '#1e2539', steel: '#151b2e', lifted: '#2a3350',
    cyan: '#00e5ff', blue: '#3b82f6', purple: '#885cfc', magenta: '#ec4899',
    pass: '#4ade80', amber: '#fbbf24',
    text: '#eceef4', muted: '#8b91a7', faint: '#5a6178',
  }

  // Two small caches, asked thousands of times a frame. A lamp that fades asks
  // for a new color every frame, so each cache is emptied when it fills: the
  // colors in use come straight back, the passing ones don't pile up.
  const CACHE = 4000
  const keep = (cache, key, value) => { if (cache.size >= CACHE) cache.clear(); cache.set(key, value); return value }
  // A color's three numbers.
  const parsed = new Map()
  const rgb = (hex) => parsed.get(hex) || keep(parsed, hex, [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)))
  // Hex in, hex out, so a mix can be mixed again.
  const mixes = new Map()
  function mix(a, b, t) {
    const key = a + b + t
    const had = mixes.get(key)
    if (had) return had
    const [p, q] = [rgb(a), rgb(b)]
    return keep(mixes, key, '#' + p.map((v, i) => Math.round(v + (q[i] - v) * t).toString(16).padStart(2, '0')).join(''))
  }
  const alpha = (hex, a) => `rgb(${rgb(hex).join(' ')} / ${a})`

  // Highlight, base, mid, shadow.
  const RAMPS = {
    cyan: ['#8cf6ff', '#00e5ff', '#0aa7bd', '#08616f'],
    blue: ['#93bbfa', '#3b82f6', '#2a5cb8', '#1c3a74'],
    purple: ['#b79bfd', '#885cfc', '#6340b8', '#3f2975'],
    magenta: ['#f59bc6', '#ec4899', '#b0336f', '#6e2045'],
    amber: [mix(C.amber, C.white, 0.5), C.amber, mix(C.amber, C.black, 0.3), mix(C.amber, C.black, 0.58)],
    pass: [mix(C.pass, C.white, 0.45), C.pass, mix(C.pass, C.black, 0.3), mix(C.pass, C.black, 0.58)],
    steel: [mix(C.lifted, C.white, 0.1), C.lifted, C.line, C.steel],
    faint: [C.muted, C.faint, mix(C.faint, C.black, 0.35), mix(C.faint, C.black, 0.6)],
  }
  const hue = (name) => (RAMPS[name] ? RAMPS[name][1] : C.faint)

  // What a surface looks like with its district's lights off.
  const dim = (hex) => mix(mix(hex, C.charcoal, 0.56), C.black, 0.08)

  const clamp = (v, lo, hi) => Math.min(hi, Math.max(lo, v))
  const ease = (t) => (t < 0.5 ? 4 * t * t * t : 1 - (-2 * t + 2) ** 3 / 2)
  const easeOut = (t) => 1 - (1 - t) ** 3
  // Overshoots a little, then settles: a stamp landing, a seal pressed on.
  const pop = (t) => { const s = 1.70158; const u = clamp(t, 0, 1) - 1; return 1 + (s + 1) * u * u * u + s * u * u }

  // A repeatable scatter: the same seed always gives the same numbers.
  function seeded(seed) {
    let s = seed >>> 0
    return () => {
      s = (s + 0x6d2b79f5) >>> 0
      let t = Math.imul(s ^ (s >>> 15), 1 | s)
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296
    }
  }
  function hash(text) {
    let h = 2166136261
    for (const c of String(text)) h = Math.imul(h ^ c.codePointAt(0), 16777619) >>> 0
    return h
  }

  // A rounded rectangle, added to the current path.
  function rr(g, x, y, w, h, r) {
    r = Math.max(0, Math.min(r, w / 2, h / 2))
    g.moveTo(x + r, y)
    g.lineTo(x + w - r, y); g.arcTo(x + w, y, x + w, y + r, r)
    g.lineTo(x + w, y + h - r); g.arcTo(x + w, y + h, x + w - r, y + h, r)
    g.lineTo(x + r, y + h); g.arcTo(x, y + h, x, y + h - r, r)
    g.lineTo(x, y + r); g.arcTo(x, y, x + r, y, r)
    g.closePath()
  }

  // ---- Icons: every status has a shape, never a color alone ------------------

  // Drawn around (0, 0), about `s` across, in the current fill and stroke colors.
  const ICONS = {
    check(g, s) {
      g.lineWidth = s * 0.2; g.lineCap = 'round'; g.lineJoin = 'round'
      g.beginPath(); g.moveTo(-s * 0.3, 0); g.lineTo(-s * 0.08, s * 0.24); g.lineTo(s * 0.32, -s * 0.24); g.stroke()
    },
    x(g, s) {
      g.lineWidth = s * 0.2; g.lineCap = 'round'
      g.beginPath(); g.moveTo(-s * 0.26, -s * 0.26); g.lineTo(s * 0.26, s * 0.26); g.moveTo(s * 0.26, -s * 0.26); g.lineTo(-s * 0.26, s * 0.26); g.stroke()
    },
    // An open-ended spanner, handle down and to the left.
    wrench(g, s) {
      g.lineWidth = s * 0.2; g.lineCap = 'round'
      g.beginPath(); g.moveTo(-s * 0.32, s * 0.32); g.lineTo(s * 0.06, -s * 0.06); g.stroke()
      g.lineWidth = s * 0.15
      g.beginPath(); g.arc(s * 0.17, -s * 0.17, s * 0.19, Math.PI * 0.05, Math.PI * 1.45); g.stroke()
    },
    dot(g, s) { g.beginPath(); g.arc(0, 0, s * 0.17, 0, Math.PI * 2); g.fill() },
    question(g, s) {
      g.lineWidth = s * 0.17; g.lineCap = 'round'
      g.beginPath(); g.arc(0, -s * 0.14, s * 0.19, Math.PI * 1.05, Math.PI * 2.45); g.lineTo(0, s * 0.12); g.stroke()
      g.beginPath(); g.arc(0, s * 0.34, s * 0.1, 0, Math.PI * 2); g.fill()
    },
    bang(g, s) {
      g.lineWidth = s * 0.19; g.lineCap = 'round'
      g.beginPath(); g.moveTo(0, -s * 0.34); g.lineTo(0, s * 0.08); g.stroke()
      g.beginPath(); g.arc(0, s * 0.34, s * 0.11, 0, Math.PI * 2); g.fill()
    },
    lock(g, s) {
      g.lineWidth = s * 0.14
      g.beginPath(); g.arc(0, -s * 0.1, s * 0.2, Math.PI, 0); g.stroke()
      g.beginPath(); rr(g, -s * 0.32, -s * 0.1, s * 0.64, s * 0.5, s * 0.1); g.fill()
    },
    key(g, s) {
      g.lineWidth = s * 0.13; g.lineCap = 'round'
      g.beginPath(); g.arc(-s * 0.2, 0, s * 0.16, 0, Math.PI * 2); g.stroke()
      g.beginPath(); g.moveTo(-s * 0.04, 0); g.lineTo(s * 0.36, 0); g.moveTo(s * 0.24, 0); g.lineTo(s * 0.24, s * 0.16); g.stroke()
    },
    // A four-point star: a model tier's insignia, a glint on a gem.
    star(g, s) {
      g.beginPath()
      for (let i = 0; i < 8; i++) {
        const a = (i / 8) * Math.PI * 2 - Math.PI / 2
        const r = i % 2 ? s * 0.17 : s * 0.48
        g.lineTo(Math.cos(a) * r, Math.sin(a) * r)
      }
      g.closePath(); g.fill()
    },
    // A bolt of lightning: a short circuit.
    zap(g, s) {
      g.beginPath()
      for (const [x, y] of [[0.1, -0.5], [-0.3, 0.06], [-0.04, 0.06], [-0.14, 0.5], [0.3, -0.1], [0.04, -0.1]]) g.lineTo(x * s, y * s)
      g.closePath(); g.fill()
    },
    // A cog: something jammed.
    gear(g, s) {
      g.beginPath()
      for (let i = 0; i < 16; i++) {
        const a = (i / 16) * Math.PI * 2 - Math.PI / 16
        const r = i % 4 < 2 ? s * 0.46 : s * 0.33
        g.lineTo(Math.cos(a) * r, Math.sin(a) * r)
      }
      g.closePath()
      g.moveTo(s * 0.14, 0); g.arc(0, 0, s * 0.14, 0, Math.PI * 2, true)
      g.fill('evenodd')
    },
    // A track that splits in two: a call somebody has to make.
    fork(g, s) {
      g.lineWidth = s * 0.17; g.lineCap = 'round'; g.lineJoin = 'round'
      g.beginPath(); g.moveTo(0, s * 0.4); g.lineTo(0, 0); g.lineTo(-s * 0.3, -s * 0.36); g.moveTo(0, 0); g.lineTo(s * 0.3, -s * 0.36); g.stroke()
    },
    // A burst: a collision.
    crash(g, s) {
      g.beginPath()
      for (let i = 0; i < 14; i++) {
        const a = (i / 14) * Math.PI * 2 - Math.PI / 2
        const r = i % 2 ? s * 0.22 : s * (0.4 + 0.1 * ((i * 7) % 3) / 2)
        g.lineTo(Math.cos(a) * r, Math.sin(a) * r)
      }
      g.closePath(); g.fill()
    },
    // Two strips of tape, crossed: a patch.
    patch(g, s) {
      for (const a of [-0.6, 0.6]) {
        g.save(); g.rotate(a); g.beginPath(); rr(g, -s * 0.5, -s * 0.14, s, s * 0.28, s * 0.05); g.fill(); g.restore()
      }
    },
  }

  function icon(g, name, size, color) {
    g.save()
    g.fillStyle = color
    g.strokeStyle = color
    ICONS[name](g, size)
    g.restore()
  }

  // ---- The pen ----------------------------------------------------------------

  // cam: { zoom, ox, oy }. light: 1 draws the lit variant, 0 the dim one.
  // `glows` false leaves out the soft light (glow, pool): the first thing of
  // any size a struggling machine can do without.
  function pen(g, cam, light = 1, { glows = true } = {}) {
    const k = cam.zoom
    const pt = (x, y, z = 0) => ({ x: (x - y) * HALF_W * k + cam.ox, y: ((x + y) * HALF_H - z * UP) * k + cam.oy })
    const tone = (hex) => (light ? hex : dim(hex))
    // Something that gives off light: full when lit, all but out when dim. `pilot` keeps a little of it on.
    const emit = (hex, pilot = 0) => (light ? hex : mix(hex, C.charcoal, 0.9 - pilot * 0.6))
    const rim = light ? alpha(C.white, 0.17) : alpha(mix(C.cyan, C.white, 0.35), 0.2)

    // Draw flat on a floor at height z, or upright on a wall: the callback's
    // coordinates are tiles. On a wall they are (along the wall, up).
    function floor(z, fn) {
      g.save()
      g.transform(HALF_W * k, HALF_H * k, -HALF_W * k, HALF_H * k, cam.ox, cam.oy - z * UP * k)
      fn(g)
      g.restore()
    }
    function wallX(x, fn) { // the plane x = const: (y, z)
      g.save()
      g.transform(-HALF_W * k, HALF_H * k, 0, -UP * k, cam.ox + x * HALF_W * k, cam.oy + x * HALF_H * k)
      fn(g)
      g.restore()
    }
    function wallY(y, fn) { // the plane y = const: (x, z)
      g.save()
      g.transform(HALF_W * k, HALF_H * k, 0, -UP * k, cam.ox - y * HALF_W * k, cam.oy + y * HALF_H * k)
      fn(g)
      g.restore()
    }

    function poly(points, fill) {
      g.beginPath()
      points.forEach((p, i) => (i ? g.lineTo(p.x, p.y) : g.moveTo(p.x, p.y)))
      g.closePath()
      g.fillStyle = fill
      g.fill()
    }

    // A line through points in tile space; `width` is screen pixels at zoom 1.
    function line(points, width, color, dash) {
      g.save()
      g.lineCap = 'round'
      g.lineJoin = 'round'
      g.strokeStyle = color
      g.lineWidth = Math.max(0.75, width * k)
      if (dash) g.setLineDash(dash.map((d) => d * k))
      g.beginPath()
      points.forEach(([x, y, z], i) => { const p = pt(x, y, z || 0); if (i) g.lineTo(p.x, p.y); else g.moveTo(p.x, p.y) })
      g.stroke()
      g.restore()
    }

    // A chunky block with rounded corners, x..x+w by y..y+d on the ground and h
    // tall from z. The top is the lightest, the face toward the lower left
    // catches the light, the one toward the lower right is in shade; where they
    // meet the shading turns softly, so a rounded block looks round.
    function block(x, y, z, w, d, h, color, o = {}) {
      const r = Math.max(0, Math.min(o.r === undefined ? 0.18 * Math.min(w, d) : o.r, w / 2, d / 2))
      const top = tone(o.top || mix(color, C.white, 0.13))
      const left = tone(o.left || mix(color, C.black, 0.16))
      const right = tone(o.right || mix(color, C.black, 0.42))
      const q = r * (1 - Math.SQRT1_2)
      const outline = (zz) => { g.beginPath(); floor(zz, () => rr(g, x, y, w, d, r)) }
      if (h > 0) {
        const [lb, lt] = [pt(x + q, y + d - q, z), pt(x + q, y + d - q, z + h)]
        const [rb, rt] = [pt(x + w - q, y + q, z), pt(x + w - q, y + q, z + h)]
        const front = pt(x + w, y + d, z)
        const span = Math.max(1e-6, rb.x - lb.x)
        const mid = (front.x - lb.x) / span
        const soft = Math.max(0.6, r * HALF_W * k * 0.8) / span
        const side = g.createLinearGradient(lb.x, 0, rb.x, 0)
        side.addColorStop(0, left)
        side.addColorStop(clamp(mid - soft, 0, 1), left)
        side.addColorStop(clamp(mid + soft, 0, 1), right)
        side.addColorStop(1, right)
        g.fillStyle = side
        outline(z); g.fill()
        g.beginPath(); g.moveTo(lb.x, lb.y); g.lineTo(lt.x, lt.y); g.lineTo(rt.x, rt.y); g.lineTo(rb.x, rb.y); g.closePath(); g.fill()
      }
      g.fillStyle = top
      outline(z + h); g.fill()
      if (o.rim !== false && h > 0) {
        // A rim of light along the top of the lit face.
        const [a, b] = [pt(x + r, y + d, z + h), pt(x + w - r, y + d, z + h)]
        g.strokeStyle = rim
        g.lineWidth = Math.max(1, 1.5 * k)
        g.lineCap = 'round'
        g.beginPath(); g.moveTo(a.x, a.y); g.lineTo(b.x, b.y); g.stroke()
      }
    }

    // A circle of radius r on a floor is an ellipse this wide and half as high.
    const rx = (r) => r * HALF_W * k * Math.SQRT2

    function disc(x, y, z, r, fill) {
      const p = pt(x, y, z)
      g.beginPath(); g.ellipse(p.x, p.y, rx(r), rx(r) / 2, 0, 0, Math.PI * 2)
      g.fillStyle = fill
      g.fill()
    }

    function hoop(x, y, z, r, color, width, dash) {
      const p = pt(x, y, z)
      g.save()
      g.strokeStyle = color
      g.lineWidth = Math.max(0.75, width * k)
      if (dash) g.setLineDash(dash.map((d) => d * k))
      g.beginPath(); g.ellipse(p.x, p.y, rx(r), rx(r) / 2, 0, 0, Math.PI * 2); g.stroke()
      g.restore()
    }

    // An upright drum (a pipe, a post, a tank), round in its shading.
    function drum(x, y, z, r, h, color, o = {}) {
      const [b, t] = [pt(x, y, z), pt(x, y, z + h)]
      const a = rx(r)
      const side = g.createLinearGradient(b.x - a, 0, b.x + a, 0)
      side.addColorStop(0, tone(o.left || mix(color, C.white, 0.06)))
      side.addColorStop(0.45, tone(color))
      side.addColorStop(1, tone(o.right || mix(color, C.black, 0.46)))
      g.fillStyle = side
      g.beginPath(); g.ellipse(b.x, b.y, a, a / 2, 0, 0, Math.PI * 2); g.fill()
      g.fillRect(b.x - a, t.y, a * 2, b.y - t.y)
      g.fillStyle = tone(o.top || mix(color, C.white, 0.16))
      g.beginPath(); g.ellipse(t.x, t.y, a, a / 2, 0, 0, Math.PI * 2); g.fill()
    }

    // Light, added to what is under it. Only the lit variant glows, unless
    // `pilot` says this one stays on in the dark.
    function glow(x, y, z, r, color, a, pilot = false) {
      if (!glows || (!light && !pilot)) return
      const p = pt(x, y, z)
      const R = r * HALF_W * k
      const grad = g.createRadialGradient(p.x, p.y, 0, p.x, p.y, R)
      grad.addColorStop(0, alpha(color, light ? a : a * 0.5))
      grad.addColorStop(1, alpha(color, 0))
      g.save()
      g.globalCompositeOperation = 'lighter'
      g.fillStyle = grad
      g.fillRect(p.x - R, p.y - R, R * 2, R * 2)
      g.restore()
    }

    // The same, lying on a floor: a pool of light.
    function pool(x, y, z, r, color, a) {
      if (!glows || !light) return
      const p = pt(x, y, z)
      const R = rx(r)
      g.save()
      g.translate(p.x, p.y)
      g.scale(1, 0.5)
      const grad = g.createRadialGradient(0, 0, 0, 0, 0, R)
      grad.addColorStop(0, alpha(color, a))
      grad.addColorStop(1, alpha(color, 0))
      g.globalCompositeOperation = 'lighter'
      g.fillStyle = grad
      g.fillRect(-R, -R, R * 2, R * 2)
      g.restore()
    }

    // Draw at a point in the world in screen pixels at zoom 1, y down: for the
    // small upright things (a sign, a lamp, a lens) that face the viewer.
    function at(x, y, z, fn) {
      const p = pt(x, y, z)
      g.save()
      g.translate(p.x, p.y)
      g.scale(k, k)
      fn(g)
      g.restore()
    }

    return { g, cam, k, light, pt, tone, emit, floor, wallX, wallY, poly, line, block, disc, hoop, drum, glow, pool, at, rx }
  }

  OW.art = { HALF_W, HALF_H, UP, C, RAMPS, hue, mix, alpha, dim, clamp, ease, easeOut, pop, seeded, hash, rr, icon, pen }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
