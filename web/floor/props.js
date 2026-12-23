/* Opal Works: the set pieces that move or change with the jobs.

   The scenery (scene.js) is drawn once and reused; these are drawn every frame,
   in depth order with the products and the crew: the lens stations and their
   dust sheets, the gate's lamps and beam, the stamp press, beacons, boats, the
   return truck, the rail trolley, a letter in flight; and, when a job needs a
   human, the accident for its cause, the siren's cone of light and the rescue
   cart.

   Plain drawing functions: each takes the art kit's pen and where to draw. */
(function (OW) {
  const A = OW.art
  const { C, mix, alpha, rr } = A
  const MONO = 'ui-monospace, SFMono-Regular, Menlo, Consolas, monospace'
  const SANS = '"Inter", -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif'
  const STEEL = C.lifted

  // A lens station with someone at it, or a verdict in: a post with a lens that looks at the turntable.
  function lensPost(pen, st, ring, z, live) {
    const s = ring.scale
    pen.drum(st.x, st.y, z, 0.07 * s, 0.95 * s, mix(STEEL, C.white, 0.12))
    const toward = (ring.x - ring.y) - (st.x - st.y) > 0 ? 1 : -1
    pen.at(st.x, st.y, z + 1.0 * s, (g) => {
      g.scale(toward * s, s)
      g.beginPath(); rr(g, -5, -4.5, 11, 9, 3); g.fillStyle = mix(STEEL, C.white, 0.2); g.fill()
      g.beginPath(); g.arc(6.5, 0, 4, 0, Math.PI * 2); g.fillStyle = live ? mix(C.cyan, C.white, 0.35) : mix(C.charcoal, C.blue, 0.25); g.fill()
      g.lineWidth = 1.4; g.strokeStyle = mix(STEEL, C.white, 0.34); g.stroke()
    })
  }

  // A station nobody was routed to: under a dust sheet.
  function dustSheet(pen, st, ring, z, light) {
    const s = ring.scale
    const cloth = mix(mix(C.muted, C.lifted, 0.55), C.charcoal, 0.45 * (1 - light))
    pen.at(st.x, st.y, z, (g) => {
      g.scale(s, s)
      g.beginPath()
      g.moveTo(-13, 3); g.quadraticCurveTo(-13, -14, -8, -24); g.quadraticCurveTo(0, -32, 8, -24); g.quadraticCurveTo(13, -14, 13, 3)
      g.quadraticCurveTo(8, 6.5, 4, 3.5); g.quadraticCurveTo(0, 7, -5, 3.5); g.quadraticCurveTo(-9, 6.5, -13, 3); g.closePath()
      g.fillStyle = cloth; g.fill()
      g.strokeStyle = alpha(C.black, 0.2); g.lineWidth = 1.2; g.lineCap = 'round'
      g.beginPath(); g.moveTo(-4, -24); g.quadraticCurveTo(-7, -10, -6, 1); g.moveTo(4, -23); g.quadraticCurveTo(6, -10, 7, 1); g.stroke()
      g.strokeStyle = alpha(C.white, 0.14)
      g.beginPath(); g.moveTo(-11.5, -2); g.quadraticCurveTo(-11, -15, -6.5, -24); g.stroke()
    })
  }

  // A reviewer's lens on the product: a thin line for a gem, scan rings for a canister.
  function beam(pen, from, to, rings, t, strength) {
    const g = pen.g
    const [a, b] = [pen.pt(from.x, from.y, from.z), pen.pt(to.x, to.y, to.z)]
    g.save()
    g.globalCompositeOperation = 'lighter'
    g.lineCap = 'round'
    g.strokeStyle = alpha(C.cyan, 0.16 * strength); g.lineWidth = Math.max(2, 5 * pen.k)
    g.beginPath(); g.moveTo(a.x, a.y); g.lineTo(b.x, b.y); g.stroke()
    g.strokeStyle = alpha(mix(C.cyan, C.white, 0.4), 0.6 * strength); g.lineWidth = Math.max(0.75, 1.2 * pen.k)
    g.beginPath(); g.moveTo(a.x, a.y); g.lineTo(b.x, b.y); g.stroke()
    if (rings) {
      for (let i = 0; i < 2; i++) {
        const f = (t * 0.45 + i / 2) % 1
        g.strokeStyle = alpha(C.cyan, 0.5 * strength * Math.sin(f * Math.PI))
        g.lineWidth = Math.max(0.75, 1.4 * pen.k)
        g.beginPath(); g.ellipse(b.x, b.y + (0.5 - f) * 34 * pen.k, 20 * pen.k, 7.5 * pen.k, 0, 0, Math.PI * 2); g.stroke()
      }
    }
    g.restore()
  }

  // The lamp row on the Control Gate's arch. mode: off, run (ticking through), pass, fail.
  function gateLamps(pen, gate, mode, t) {
    for (let i = 0; i < 4; i++) {
      const y = gate.y - 0.96 + i * 0.64
      const top = gate.z + gate.top + 0.24
      const on = mode === 'run' ? Math.floor(t * 3) % 4 === i : mode !== 'off'
      const color = mode === 'pass' ? C.pass : mode === 'fail' ? C.magenta : C.cyan
      pen.at(gate.x + 0.33, y, top, (g) => {
        g.beginPath(); g.arc(0, 0, 3.4, 0, Math.PI * 2)
        g.fillStyle = on ? color : mix(C.charcoal, C.blue, 0.2); g.fill()
      })
      if (on) pen.glow(gate.x + 0.33, y, top, 0.5, color, 0.5)
    }
  }

  // The scanner's sheet of light between the pillars, at height f (0..1) of the arch.
  function scan(pen, gate, f, color, strength) {
    const g = pen.g
    const zz = gate.z + 0.3 + f * (gate.top - 0.7)
    const [a, b] = [pen.pt(gate.x, gate.y - gate.half + 0.24, zz), pen.pt(gate.x, gate.y + gate.half - 0.24, zz)]
    g.save()
    g.globalCompositeOperation = 'lighter'
    g.lineCap = 'round'
    g.strokeStyle = alpha(color, 0.2 * strength); g.lineWidth = Math.max(3, 9 * pen.k)
    g.beginPath(); g.moveTo(a.x, a.y); g.lineTo(b.x, b.y); g.stroke()
    g.strokeStyle = alpha(mix(color, C.white, 0.4), 0.75 * strength); g.lineWidth = Math.max(1, 1.6 * pen.k)
    g.beginPath(); g.moveTo(a.x, a.y); g.lineTo(b.x, b.y); g.stroke()
    g.restore()
  }

  // The stamp press over the approver's bed. down: 0 hanging, 1 on the product.
  function press(pen, at, z, down, color) {
    const top = z + 2.5
    const head = top - 0.55 - down * 0.72
    pen.drum(at.x + 1.05, at.y - 0.12, z, 0.1, 2.5, mix(STEEL, C.white, 0.1))
    pen.line([[at.x - 1.05, at.y - 0.12, top], [at.x + 1.05, at.y - 0.12, top]], 6, mix(STEEL, C.white, 0.16))
    pen.line([[at.x, at.y - 0.12, top], [at.x, at.y - 0.12, head]], 3, mix(STEEL, C.white, 0.3))
    pen.at(at.x, at.y - 0.12, head, (g) => {
      g.beginPath(); rr(g, -13, -2, 26, 11, 3.5); g.fillStyle = color; g.fill()
      g.beginPath(); rr(g, -13, 6, 26, 3.4, 1.6); g.fillStyle = mix(color, C.black, 0.4); g.fill()
      g.beginPath(); rr(g, -13, -2, 4, 11, 2); g.fillStyle = mix(color, C.white, 0.4); g.fill()
    })
  }

  // The tower's signal lamps, bottom to top. modes: one of off, pilot, run, pass, human per lamp.
  function lampStack(pen, at, lamps, t) {
    lamps.forEach((mode, i) => {
      const z = at.z + 0.2 + i * 0.3
      const color = mode === 'pass' ? C.pass : mode === 'human' ? C.magenta : C.cyan
      const level = mode === 'off' ? 0 : mode === 'pilot' ? 0.35 : mode === 'run' ? 0.6 + 0.4 * Math.sin(t * 2.4) : 1
      pen.at(at.x, at.y, z, (g) => {
        g.beginPath(); rr(g, -4.6, -3.6, 9.2, 7.2, 2.6)
        g.fillStyle = level ? mix(mix(C.charcoal, C.blue, 0.2), color, level) : mix(C.charcoal, C.blue, 0.2); g.fill()
      })
      if (level > 0.4) pen.glow(at.x, at.y, z, 0.7, color, 0.45 * level)
    })
  }

  // A lamp on a post. level 0 is dark. `size` 1 is the Alarm Bay's; the districts' are smaller.
  function beacon(pen, at, color, level, size = 1) {
    pen.at(at.x, at.y, at.z, (g) => {
      g.scale(size, size)
      g.beginPath(); rr(g, -5.5, -9, 11, 10, 4.5)
      g.fillStyle = level > 0.02 ? mix(mix(C.charcoal, color, 0.25), color, level) : mix(C.charcoal, C.blue, 0.2); g.fill()
    })
    if (level > 0.02) pen.glow(at.x, at.y, at.z + 0.15 * size, 1.5 * size, color, 0.5 * level)
  }

  // The siren: a cone of light lying on the ground, turning slowly about the
  // Alarm Bay's beacon. Soft at its edges, and never the whole screen.
  function cone(pen, at, angle, width, reach, a) {
    const g = pen.g
    pen.floor(0.04, () => {
      const grad = g.createRadialGradient(at.x, at.y, 0, at.x, at.y, reach)
      grad.addColorStop(0, alpha(C.magenta, a)); grad.addColorStop(0.55, alpha(C.magenta, a * 0.45)); grad.addColorStop(1, alpha(C.magenta, 0))
      g.globalCompositeOperation = 'lighter'
      g.fillStyle = grad
      for (const part of [1, 0.66, 0.36]) {
        g.beginPath(); g.moveTo(at.x, at.y); g.arc(at.x, at.y, reach, angle - (width * part) / 2, angle + (width * part) / 2); g.closePath(); g.fill()
      }
    })
  }

  // A steady lamp beside a pad slot with a job on it.
  function padLamp(pen, x, y, z, level) {
    pen.drum(x, y, z, 0.05, 0.34, mix(STEEL, C.white, 0.14))
    pen.at(x, y, z + 0.42, (g) => { g.beginPath(); g.arc(0, 0, 3.2, 0, Math.PI * 2); g.fillStyle = mix(mix(C.charcoal, C.magenta, 0.3), C.magenta, level); g.fill() })
    pen.glow(x, y, z + 0.42, 0.6, C.magenta, 0.4 * level)
  }

  // The rescue cart: low, flat, hazard-striped, a lamp on a mast. The product rides on its deck.
  const CART_DECK = 0.46 // how far above the floor its deck is, in z
  function cart(pen, x, y, z, level, lamp, size = 1.7) {
    pen.at(x, y, z, (g) => {
      g.globalAlpha = level
      g.scale(size, size)
      const fill = (pts, color) => { g.beginPath(); pts.forEach((p, i) => (i ? g.lineTo(p[0], p[1]) : g.moveTo(p[0], p[1]))); g.closePath(); g.fillStyle = color; g.fill() }
      g.fillStyle = alpha(C.black, 0.4); g.beginPath(); g.ellipse(0, 3, 31, 12, 0, 0, Math.PI * 2); g.fill()
      g.fillStyle = mix(C.charcoal, C.black, 0.2)
      for (const [wx, wy] of [[-18, 1.5], [0, 10.5], [18, 1.5]]) { g.beginPath(); g.ellipse(wx, wy, 3.8, 3.4, 0, 0, Math.PI * 2); g.fill() }
      const [left, right] = [[[-28, -9], [0, 4], [0, 9.5], [-28, -3.5]], [[0, 4], [28, -9], [28, -3.5], [0, 9.5]]]
      fill(left, mix(C.charcoal, C.lifted, 0.3)); fill(right, mix(C.charcoal, C.black, 0.2))
      // Hazard stripes along the side that faces the light.
      g.save()
      g.beginPath(); left.forEach((p, i) => (i ? g.lineTo(p[0], p[1]) : g.moveTo(p[0], p[1]))); g.closePath(); g.clip()
      g.fillStyle = mix(C.magenta, C.charcoal, 0.15)
      for (let sx = -34; sx < 4; sx += 8) fill([[sx, 12], [sx + 4, 12], [sx + 12, -12], [sx + 8, -12]], g.fillStyle)
      g.restore()
      fill([[0, -22], [28, -9], [0, 4], [-28, -9]], mix(STEEL, C.white, 0.12))
      g.strokeStyle = alpha(C.white, 0.16); g.lineWidth = 1.2; g.beginPath(); g.moveTo(-28, -9); g.lineTo(0, 4); g.lineTo(28, -9); g.stroke()
      // The lamp, on a mast at the back.
      g.strokeStyle = mix(STEEL, C.white, 0.3); g.lineWidth = 1.6; g.beginPath(); g.moveTo(-19, -13); g.lineTo(-19, -30); g.stroke()
      g.beginPath(); rr(g, -22.5, -36, 7, 7, 3); g.fillStyle = mix(mix(C.charcoal, C.magenta, 0.3), C.magenta, lamp); g.fill()
    })
    if (lamp > 0.05 && level > 0.5) pen.glow(x - 0.5, y + 0.1, z + 1.75, 1.1, C.magenta, 0.4 * lamp)
  }

  // A sign over the place something went wrong: the cause as a shape and in words. Never color alone.
  function incidentSign(pen, x, y, z, icon, text, level, blink = 1) {
    pen.at(x, y, z, (g) => {
      g.globalAlpha = level
      g.scale(1.5, 1.5)
      g.font = `800 8px ${SANS}`
      const label = text.toUpperCase()
      const w = g.measureText(label).width + 27
      g.beginPath(); rr(g, -w / 2, -9.5, w, 19, 5.5); g.fillStyle = C.magenta; g.fill()
      g.beginPath(); g.moveTo(-w / 2 + 3, 5); g.lineTo(-w / 2 - 7, 13); g.lineTo(-w / 2 + 11, 9); g.closePath(); g.fill()
      g.save(); g.globalAlpha = level * blink; g.translate(-w / 2 + 11, 0); A.icon(g, icon, 12.5, C.charcoal); g.restore()
      g.fillStyle = C.charcoal; g.textAlign = 'left'; g.textBaseline = 'middle'
      g.fillText(label, -w / 2 + 20.5, 0.5)
    })
  }

  // ---- The accidents: one per cause, so a viewer can tell them apart ---------------

  // Each draws at `site` (the product's place on the floor) from f, how far the
  // accident is through its two seconds (it then holds at 1), and a, how much of
  // it is still there. o carries what only the renderer knows.

  const upright = (pen, x, y, z, fn) => pen.at(x, y, z, fn)

  const ACCIDENTS = {
    // The builder is blocked: a vault door slams shut in front of the bench.
    vault(pen, site, f, a) {
      const shut = A.pop(A.clamp(f * 3.2, 0, 1))
      upright(pen, site.x + 0.85, site.y + 0.85, site.z, (g) => {
        g.globalAlpha = a
        g.translate(0, -27 * shut); g.scale(shut * 1.4, shut * 1.4)
        g.fillStyle = alpha(C.black, 0.35); g.beginPath(); g.ellipse(0, 20, 20, 6, 0, 0, Math.PI * 2); g.fill()
        g.beginPath(); rr(g, -24, -8, 6, 16, 2); g.fillStyle = mix(STEEL, C.black, 0.2); g.fill()
        g.beginPath(); g.arc(0, 0, 20, 0, Math.PI * 2); g.fillStyle = mix(STEEL, C.white, 0.26); g.fill()
        g.beginPath(); g.arc(0.8, 0.8, 16.5, 0, Math.PI * 2); g.fillStyle = mix(STEEL, C.white, 0.08); g.fill()
        g.save(); g.rotate((1 - A.clamp(f * 1.6, 0, 1)) * 2.4)
        g.strokeStyle = mix(STEEL, C.white, 0.4); g.lineWidth = 2.6; g.lineCap = 'round'
        for (let i = 0; i < 3; i++) { const an = (i / 3) * Math.PI * 2; g.beginPath(); g.moveTo(0, 0); g.lineTo(Math.cos(an) * 11, Math.sin(an) * 11); g.stroke() }
        g.beginPath(); g.arc(0, 0, 11, 0, Math.PI * 2); g.lineWidth = 2; g.stroke()
        g.restore()
        g.beginPath(); g.arc(0, 0, 6.4, 0, Math.PI * 2); g.fillStyle = C.magenta; g.fill()
        A.icon(g, 'lock', 8, C.charcoal)
      })
    },

    // The gate failed on the last round: a short circuit across the arch.
    short(pen, site, f, a, o) {
      const g = pen.g
      const gate = o.gate
      // The arcs come in bursts, flashHz times a second, each a different shape; then only the smoke is left.
      const beat = Math.floor(o.ms / (1000 / o.flashHz))
      if (f >= 1 || (o.ms % (1000 / o.flashHz)) > 600 / o.flashHz) return
      const rand = A.seeded(beat * 97 + 5)
      g.save()
      g.globalCompositeOperation = 'lighter'
      g.lineCap = 'round'; g.lineJoin = 'round'
      for (let n = 0; n < 3; n++) {
        const z = gate.z + 0.7 + rand() * (gate.top - 1)
        const pts = []
        for (let i = 0; i <= 7; i++) pts.push(pen.pt(gate.x + (rand() - 0.5) * 0.3, gate.y - gate.half + 0.26 + (i / 7) * (gate.half * 2 - 0.52), z + (i % 7 ? (rand() - 0.5) * 0.7 : 0)))
        for (const [width, color] of [[5, alpha(C.cyan, 0.2 * a)], [1.4, alpha(mix(C.cyan, C.white, 0.6), 0.9 * a)]]) {
          g.strokeStyle = color; g.lineWidth = Math.max(0.8, width * pen.k)
          g.beginPath(); pts.forEach((p, i) => (i ? g.lineTo(p.x, p.y) : g.moveTo(p.x, p.y))); g.stroke()
        }
      }
      g.restore()
    },

    // Review rounds exhausted: gears stuck at the turntable, and a pile-up under the rework rail.
    jam(pen, site, f, a, o) {
      const strain = Math.sin((o.ms / 1000) * 1.5 * Math.PI * 2) * 0.09 * (o.calm ? 0 : 1)
      for (const [dx, dy, size, turn] of [[0.35, 1.2, 36, 1], [1.2, 0.75, 25, -1]]) {
        upright(pen, site.x + dx, site.y + dy, site.z + 0.55, (g) => {
          g.globalAlpha = a
          const grow = A.pop(A.clamp(f * 4, 0, 1))
          g.scale(grow, grow); g.rotate(strain * turn + turn * 0.3)
          A.icon(g, 'gear', size, mix(STEEL, C.white, turn > 0 ? 0.34 : 0.2))
        })
      }
      // What was on its way back for rework, backed up at the hoist.
      const h = o.hoist
      if (!h) return
      pen.g.save(); pen.g.globalAlpha = a
      ;[[0, 0, 0, 0.2], [0.5, -0.35, 0, 0.45], [0.2, -0.1, 0.5, 0.7]].forEach(([dx, dy, dz, from], i) => {
        const drop = 1 - A.easeOut(A.clamp((f - from) / 0.25, 0, 1))
        if (f < from) return
        pen.block(h.x + 0.5 + dx - 0.3, h.y + 0.5 + dy - 0.3, h.z + dz + drop * 2.2, 0.6, 0.6, 0.5, mix(STEEL, C.amber, 0.12 + i * 0.07), { r: 0.07 })
      })
      pen.g.restore()
    },

    // The approver handed the call to a person: the line forks, and the switch needs a lever pulled.
    fork(pen, site, f, a, o) {
      const g = pen.g
      const z = site.z + 0.02
      const grow = A.easeOut(A.clamp(f * 2.5, 0, 1))
      const [sx, sy] = [site.x + 0.2, site.y + 1.15]
      g.save(); g.globalAlpha = a
      pen.line([[sx, sy, z], [sx + 0.9 * grow, sy, z]], 4, mix(STEEL, C.white, 0.3))
      pen.line([[sx + 0.9, sy, z], [sx + 0.9 + 1.1 * grow, sy - 0.6 * grow, z]], 3, alpha(C.magenta, 0.9), [4, 5])
      pen.line([[sx + 0.9, sy, z], [sx + 0.9 + 1.1 * grow, sy + 0.6 * grow, z]], 3, alpha(C.magenta, 0.9), [4, 5])
      g.restore()
      // The lever: upright, undecided, with a slow ring around its handle.
      const sway = o.calm ? 0 : Math.sin((o.ms / 1000) * 0.8 * Math.PI * 2) * 0.16
      upright(pen, sx + 0.9, sy + 0.05, site.z, (c) => {
        c.globalAlpha = a
        c.beginPath(); rr(c, -6, -4, 12, 6, 2.4); c.fillStyle = mix(STEEL, C.white, 0.16); c.fill()
        c.rotate(sway)
        c.strokeStyle = mix(STEEL, C.white, 0.42); c.lineWidth = 2.4; c.lineCap = 'round'
        c.beginPath(); c.moveTo(0, -3); c.lineTo(0, -21 * grow); c.stroke()
        c.beginPath(); c.arc(0, -21 * grow, 3.6, 0, Math.PI * 2); c.fillStyle = C.magenta; c.fill()
        const beat = o.calm ? 0.5 : (o.ms / 1000) % 1
        c.strokeStyle = alpha(C.magenta, 0.8 * (1 - beat)); c.lineWidth = 1.4
        c.beginPath(); c.arc(0, -21 * grow, 5 + beat * 7, 0, Math.PI * 2); c.stroke()
      })
    },

    // The merge failed: the crane drops a crate on the loading dock and its parts scatter.
    crash(pen, site, f, a) {
      const fall = A.clamp(f / 0.22, 0, 1)
      const bounce = f > 0.22 && f < 0.42 ? Math.sin(((f - 0.22) / 0.2) * Math.PI) * 0.35 : 0
      const h = (1 - fall * fall) * 3.2 + bounce
      const out = A.easeOut(A.clamp((f - 0.22) / 0.5, 0, 1))
      const rand = A.seeded(31)
      if (f > 0.22) {
        for (let i = 0; i < 8; i++) {
          const an = rand() * Math.PI * 2
          const far = 0.7 + rand() * 1.3
          const tint = [mix(STEEL, C.amber, 0.25), mix(STEEL, C.white, 0.3), mix(C.blue, C.lifted, 0.5), mix(C.cyan, C.lifted, 0.6)][i % 4]
          upright(pen, site.x + 0.6 + Math.cos(an) * far * out, site.y + 0.5 + Math.sin(an) * far * out, site.z + Math.sin(out * Math.PI) * (0.5 + rand() * 0.9), (g) => {
            g.globalAlpha = a
            g.rotate(an + out * 3)
            g.beginPath(); g.moveTo(-3.5, 2); g.lineTo(0, -4); g.lineTo(4, 2.5); g.closePath(); g.fillStyle = tint; g.fill()
          })
        }
      }
      upright(pen, site.x + 0.6, site.y + 0.5, site.z + h, (g) => {
        g.globalAlpha = a
        if (h < 0.5) { g.fillStyle = alpha(C.black, 0.35); g.beginPath(); g.ellipse(0, 1, 15, 5, 0, 0, Math.PI * 2); g.fill() }
        g.rotate(f > 0.22 ? 0.36 : 0.08)
        g.beginPath(); rr(g, -12, -17, 24, 17, 2.5); g.fillStyle = mix(STEEL, C.amber, 0.22); g.fill()
        g.beginPath(); rr(g, -12, -17, 24, 5, 2); g.fillStyle = mix(STEEL, C.amber, 0.36); g.fill()
        if (f > 0.22) { g.strokeStyle = alpha(C.black, 0.6); g.lineWidth = 1.3; g.lineJoin = 'round'; g.beginPath(); g.moveTo(-3, -17); g.lineTo(1, -10); g.lineTo(-2, -6); g.lineTo(3, 0); g.stroke() }
      })
    },

    // A cause nobody could read: the line has simply stopped. One stuck gear.
    stall(pen, site, f, a, o) {
      const strain = o.calm ? 0 : Math.sin((o.ms / 1000) * 1.5 * Math.PI * 2) * 0.08
      upright(pen, site.x + 0.85, site.y + 0.85, site.z + 0.5, (g) => {
        g.globalAlpha = a
        const grow = A.pop(A.clamp(f * 4, 0, 1))
        g.scale(grow, grow); g.rotate(strain)
        A.icon(g, 'gear', 28, mix(STEEL, C.white, 0.3))
      })
    },
  }

  const accident = (name, pen, site, f, a, o) => (ACCIDENTS[name] || ACCIDENTS.stall)(pen, site, f, a, o)

  // The Alarm Bay's wall panel: who is waiting for a person.
  // Two jobs' numbers fit side by side, but only one Jira key.
  function panel(pen, at, waiting) {
    const shown = waiting.slice(0, waiting[0].length > 4 ? 1 : 2)
    const more = waiting.length - shown.length
    pen.at(at.x, at.y + 0.04, at.z, (g) => {
      g.transform(1, 0.5, 0, 1, 0, 0) // lie along the wall
      g.textAlign = 'center'; g.textBaseline = 'middle'
      g.fillStyle = C.magenta; g.font = `700 11px ${MONO}`
      g.fillText(shown.join(' ') + (more ? ` +${more}` : ''), 0, -4, 62)
      g.fillStyle = C.muted; g.font = `600 5.5px ${SANS}`
      g.fillText('WAITING FOR YOU', 0, 6.5)
    })
  }

  // The flag on the ticket tower: up when a delivered job is on the shelf.
  function flag(pen, at, up, t, calm) {
    pen.line([[at.x, at.y, at.z], [at.x, at.y, at.z + 1.2]], 1.6, mix(STEEL, C.white, 0.3))
    const h = at.z + 0.25 + up * 0.7
    pen.at(at.x, at.y, h, (g) => {
      const flap = calm ? 0 : Math.sin(t * 3) * 1.6
      g.beginPath(); g.moveTo(0.8, -8); g.quadraticCurveTo(8, -9 + flap, 15, -5.5 + flap); g.quadraticCurveTo(8, -2 + flap, 0.8, -1); g.closePath()
      g.fillStyle = up > 0.5 ? mix(C.purple, C.white, 0.25) : mix(STEEL, C.white, 0.1); g.fill()
    })
  }

  // A cargo boat. `cargo(g)` draws what it carries, around its deck.
  function boat(pen, x, y, color, bob, alphaLevel, cargo) {
    pen.at(x, y, 0, (g) => {
      g.globalAlpha = alphaLevel
      g.translate(0, bob)
      g.fillStyle = alpha(C.black, 0.3); g.beginPath(); g.ellipse(0, 5, 25, 7, 0, 0, Math.PI * 2); g.fill()
      g.beginPath(); g.moveTo(-23, -5); g.lineTo(24, -5); g.quadraticCurveTo(20, 6, 12, 6); g.lineTo(-14, 6); g.quadraticCurveTo(-21, 4, -23, -5); g.closePath()
      g.fillStyle = mix(STEEL, C.blue, 0.34); g.fill()
      g.beginPath(); rr(g, -23, -7.5, 47, 4, 2); g.fillStyle = mix(STEEL, C.white, 0.26); g.fill()
      g.beginPath(); rr(g, -19, -16, 11, 9.5, 2.4); g.fillStyle = mix(STEEL, C.white, 0.12); g.fill()
      g.beginPath(); rr(g, -17, -14, 4.5, 3.6, 1); g.fillStyle = mix(C.amber, C.white, 0.25); g.fill()
      g.strokeStyle = C.muted; g.lineWidth = 1.2; g.beginPath(); g.moveTo(-13.5, -16); g.lineTo(-13.5, -30); g.stroke()
      g.beginPath(); g.moveTo(-13, -30); g.lineTo(-3, -27); g.lineTo(-13, -24); g.closePath(); g.fillStyle = color || mix(STEEL, C.white, 0.3); g.fill()
      if (cargo) { g.save(); g.translate(8, -7); cargo(g); g.restore() }
    })
  }

  // The return truck, parked by the Receiving Dock while a reopened job is being taken in.
  function truck(pen, x, y, z, level) {
    const g = pen.g
    g.save()
    g.globalAlpha = level
    pen.block(x - 1.1, y - 0.5, z + 0.18, 1.5, 1.0, 0.85, mix(STEEL, C.amber, 0.14), { r: 0.14 })
    pen.block(x + 0.44, y - 0.46, z + 0.18, 0.66, 0.92, 0.62, mix(STEEL, C.white, 0.14), { r: 0.16 })
    pen.wallX(x + 1.1, () => { g.beginPath(); rr(g, y - 0.34, z + 0.42, 0.68, 0.28, 0.07); g.fillStyle = mix(C.amber, C.white, 0.3); g.fill() })
    for (const ox of [-0.7, 0.62]) pen.at(x + ox, y + 0.5, z + 0.16, (c) => { c.beginPath(); c.arc(0, 0, 5, 0, Math.PI * 2); c.fillStyle = mix(C.charcoal, C.black, 0.2); c.fill(); c.beginPath(); c.arc(0, 0, 2, 0, Math.PI * 2); c.fillStyle = C.faint; c.fill() })
    pen.at(x - 0.35, y + 0.5, z + 0.62, (c) => {
      c.transform(1, 0.5, 0, 1, 0, 0)
      c.fillStyle = mix(C.text, C.lifted, 0.1); c.font = `800 6.5px ${SANS}`; c.textAlign = 'center'; c.textBaseline = 'middle'
      c.fillText('RETURN', 0, 0)
    })
    g.restore()
  }

  // The lantern the crew gather around when a job merges.
  function lantern(pen, x, y, z, t, level, calm) {
    const flick = calm ? 1 : 0.88 + 0.12 * Math.sin(t * 9) * Math.sin(t * 5.3)
    pen.drum(x, y, z, 0.07, 1.25, mix(STEEL, C.white, 0.2))
    pen.at(x, y, z + 1.3, (g) => {
      g.globalAlpha = level
      g.beginPath(); rr(g, -5, -11, 10, 12, 3.5); g.fillStyle = mix(C.amber, C.white, 0.35 * flick); g.fill()
      g.beginPath(); rr(g, -6.5, -13, 13, 3, 1.5); g.fillStyle = mix(STEEL, C.white, 0.3); g.fill()
    })
    pen.glow(x, y, z + 1.4, 2.6, C.amber, 0.5 * level * flick)
    pen.pool(x, y, z, 3.2, C.amber, 0.26 * level * flick)
  }

  // What a product hangs from on the rework rail, or from the crane.
  function trolley(pen, x, y, top, hold, color) {
    pen.line([[x, y, top], [x, y, hold]], 1.3, C.muted)
    pen.at(x, y, top, (g) => {
      g.beginPath(); rr(g, -7, -3, 14, 7, 2.5); g.fillStyle = color || mix(STEEL, C.amber, 0.4); g.fill()
      g.fillStyle = mix(C.charcoal, C.black, 0.2)
      for (const ox of [-4, 4]) { g.beginPath(); g.arc(ox, -3.4, 2.1, 0, Math.PI * 2); g.fill() }
    })
  }

  // A letter folded into a plane: a question for the author, or the answer coming back.
  function plane(pen, x, y, z, heading, level) {
    pen.at(x, y, z, (g) => {
      g.globalAlpha = level
      g.rotate(heading)
      g.beginPath(); g.moveTo(8, 0); g.lineTo(-6, -5); g.lineTo(-3, 0); g.closePath(); g.fillStyle = C.text; g.fill()
      g.beginPath(); g.moveTo(8, 0); g.lineTo(-6, 4); g.lineTo(-3, 0); g.closePath(); g.fillStyle = mix(C.text, C.lifted, 0.35); g.fill()
    })
  }

  // The round counter on a bench: which round the job on it is in.
  function plate(pen, x, y, z, round, limit) {
    pen.at(x, y, z, (g) => {
      const worn = round > 1
      g.beginPath(); rr(g, -11, -6.5, 22, 13, 4); g.fillStyle = alpha(C.charcoal, 0.9); g.fill()
      g.fillStyle = worn ? C.amber : C.muted
      g.font = `700 8px ${MONO}`; g.textAlign = 'center'; g.textBaseline = 'middle'
      g.fillText(`R${round}/${limit}`, 0, 0.5)
    })
  }

  // The maintenance drone: decoration, so small, slow and dull.
  function drone(pen, x, y, z, t) {
    pen.at(x, y, z, (g) => {
      g.translate(0, Math.sin(t * 2.2) * 1.5)
      g.beginPath(); rr(g, -5, -3, 10, 6, 3); g.fillStyle = mix(C.faint, C.lifted, 0.5); g.fill()
      g.strokeStyle = alpha(C.muted, 0.55); g.lineWidth = 1
      g.beginPath(); g.moveTo(-9, -4); g.lineTo(-3, -4); g.moveTo(3, -4); g.lineTo(9, -4); g.stroke()
      g.beginPath(); g.arc(0, 1.2, 1.1, 0, Math.PI * 2); g.fillStyle = alpha(C.cyan, 0.35 + 0.3 * Math.sin(t * 3)); g.fill()
    })
  }

  OW.props = { lensPost, dustSheet, beam, gateLamps, scan, press, lampStack, beacon, cone, padLamp, cart, incidentSign, accident, ACCIDENTS, CART_DECK, panel, flag, boat, truck, lantern, trolley, plane, plate, drone }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
