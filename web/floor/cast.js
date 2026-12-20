/* Opal Works: the cast. Robots and people, and the split carries meaning.

   Agents are robots: every worker that does a stage's job. People are the
   humans at the edges of the factory: the operator, the issue's author at
   their window, the courier at the hand-off pad, the QA driver. So "a person
   appears" always means "a human is involved". A person never works a bench.

   A robot is a seeded recipe from a small kit: 4 bodies, 6 heads, 8 tints. The
   seed is the role plus the job's number, so the same role on the same job is
   always the same robot. Its prop says what it does; the insignia on its chest
   says which model tier does it (Fable three stars, Opus two, Sonnet one,
   Haiku a dot), never its color. All flat, faceless, no outlines.

   Everything draws around (0, 0), the feet, in pixels at zoom 1 with y down,
   facing right; the renderer flips and scales. */
(function (OW) {
  const A = OW.art
  const { C, mix, alpha, rr, icon } = A

  // No magenta (humans and alarms), no green (PASS), no amber (CHANGES, waiting): a robot's tint means nothing.
  const TINTS = [
    mix(C.cyan, C.lifted, 0.42), mix(C.blue, C.white, 0.22), mix(C.purple, C.white, 0.18), mix(C.blue, C.purple, 0.5),
    mix(C.muted, C.white, 0.22), mix(C.cyan, C.white, 0.5), mix(C.cyan, C.blue, 0.6), mix(C.purple, C.lifted, 0.36),
  ]
  // w, h, corner radius, how much wider at the hips.
  const BODIES = [[18, 21, 9, 0], [22, 19, 8, 0], [20, 21, 4.5, 0], [17, 21, 7, 4]]
  const HEADS = 6
  // The one place outside the palette: a warm range, so the people are a mix of people.
  const SKIN = ['#f2c3a0', '#d99a6c', '#b0713f', '#7a4a2a', '#4f3020']
  const HAIR = [mix(C.blue, C.charcoal, 0.72), C.charcoal, mix(C.purple, C.charcoal, 0.7), C.line]
  const CLOTHES = { operator: mix(C.cyan, C.lifted, 0.5), author: mix(C.purple, C.white, 0.25), courier: mix(C.blue, C.white, 0.15), driver: mix(C.muted, C.lifted, 0.3) }

  function recipe(seed) {
    const rand = A.seeded(A.hash(seed))
    return { body: Math.floor(rand() * BODIES.length), head: Math.floor(rand() * HEADS), tint: Math.floor(rand() * TINTS.length), phase: rand() }
  }

  // ---- Props: one per role, held in the forward hand ----------------------------

  const STEEL = mix(C.text, C.lifted, 0.35)
  const PROPS = {
    magnifier(g) {
      g.strokeStyle = STEEL; g.lineWidth = 2.2; g.lineCap = 'round'
      g.beginPath(); g.moveTo(0, 0); g.lineTo(0, -6); g.stroke()
      g.fillStyle = alpha(C.cyan, 0.28); g.beginPath(); g.arc(0, -11, 5.5, 0, Math.PI * 2); g.fill()
      g.lineWidth = 1.8; g.beginPath(); g.arc(0, -11, 5.5, 0, Math.PI * 2); g.stroke()
    },
    pencil(g) {
      g.strokeStyle = C.amber; g.lineWidth = 2.4; g.lineCap = 'butt'
      g.beginPath(); g.moveTo(0, 3); g.lineTo(0, -9); g.stroke()
      g.fillStyle = C.text; g.beginPath(); g.moveTo(-1.2, 3); g.lineTo(1.2, 3); g.lineTo(0, 6.5); g.fill()
    },
    hammer(g) {
      g.strokeStyle = STEEL; g.lineWidth = 2.2; g.lineCap = 'round'
      g.beginPath(); g.moveTo(0, 2); g.lineTo(0, -11); g.stroke()
      g.beginPath(); rr(g, -5.5, -15.5, 11, 6, 1.6); g.fillStyle = mix(C.muted, C.white, 0.3); g.fill()
    },
    stamp(g) {
      g.beginPath(); rr(g, -2, -12, 4, 9, 1.5); g.fillStyle = STEEL; g.fill()
      g.beginPath(); rr(g, -6.5, -4, 13, 6.5, 1.8); g.fillStyle = mix(C.purple, C.white, 0.3); g.fill()
      g.beginPath(); g.arc(0, -13, 3.2, 0, Math.PI * 2); g.fillStyle = STEEL; g.fill()
    },
    // ux: a small test user, watched while it uses the thing.
    figure(g) {
      g.fillStyle = mix(C.text, C.lifted, 0.2)
      g.beginPath(); g.arc(0, -11, 2.8, 0, Math.PI * 2); g.fill()
      g.beginPath(); rr(g, -2.6, -8, 5.2, 8, 2.2); g.fill()
    },
    calipers(g, pose) {
      g.strokeStyle = STEEL; g.lineWidth = 1.8; g.lineCap = 'round'
      const open = 0.28 + 0.2 * (pose.work || 0)
      for (const s of [-1, 1]) { g.beginPath(); g.moveTo(0, -1); g.lineTo(Math.sin(open) * 11 * s, -1 - Math.cos(open) * 11); g.stroke() }
      g.fillStyle = STEEL; g.beginPath(); g.arc(0, -1, 1.8, 0, Math.PI * 2); g.fill()
    },
    keys(g, pose) {
      g.strokeStyle = STEEL; g.lineWidth = 1.5
      g.beginPath(); g.arc(0, -4, 3.6, 0, Math.PI * 2); g.stroke()
      for (const a of [-0.5, 0.15, 0.7]) {
        g.save(); g.translate(0, -0.4); g.rotate(a + 0.35 * (pose.work || 0)); g.translate(5, 5); icon(g, 'key', 9, mix(C.text, C.lifted, 0.15)); g.restore()
      }
    },
    stethoscope(g) {
      g.strokeStyle = STEEL; g.lineWidth = 1.5; g.lineCap = 'round'
      g.beginPath(); g.moveTo(0, 0); g.quadraticCurveTo(7, -3, 9, -9); g.stroke()
      g.fillStyle = mix(C.text, C.lifted, 0.15); g.beginPath(); g.arc(9.5, -10.5, 2.8, 0, Math.PI * 2); g.fill()
    },
    clipboard(g) {
      g.beginPath(); rr(g, -5.5, -14, 11, 14, 1.8); g.fillStyle = mix(C.muted, C.lifted, 0.3); g.fill()
      g.beginPath(); rr(g, -4, -11.5, 8, 10, 1); g.fillStyle = C.text; g.fill()
      g.fillStyle = C.faint; g.fillRect(-2.6, -9.5, 5.2, 1.2); g.fillRect(-2.6, -6.6, 5.2, 1.2); g.fillRect(-2.6, -3.7, 3.4, 1.2)
    },
    wrench(g) {
      g.save(); g.translate(0, -6); g.rotate(-0.8); icon(g, 'wrench', 15, STEEL); g.restore()
    },
    letter(g) {
      g.beginPath(); rr(g, -6, -11, 12, 8.5, 1.2); g.fillStyle = C.text; g.fill()
      g.strokeStyle = C.faint; g.lineWidth = 1; g.beginPath(); g.moveTo(-6, -11); g.lineTo(0, -6); g.lineTo(6, -11); g.stroke()
    },
    parcel(g) {
      g.beginPath(); rr(g, -6, -12, 12, 10, 1.6); g.fillStyle = mix(C.amber, C.lifted, 0.45); g.fill()
      g.fillStyle = alpha(C.black, 0.25); g.fillRect(-1, -12, 2, 10)
    },
  }

  // ---- Motions: what a role's work looks like, as a pose at time t --------------

  // Angles are from an arm hanging straight down, swinging forward. `work` runs 0..1 for a prop that moves.
  const still = { bob: 0, lean: 0, fore: 0.25, aft: -0.15, head: 0, step: null, work: 0 }
  const wave = (t, hz) => Math.sin(t * hz * Math.PI * 2)
  const MOTIONS = {
    // Squints, tilts, and every few seconds brings the stamp down.
    inspect(t) { const s = (t % 4.2) / 4.2; return { ...still, fore: 1.25 + 0.2 * wave(t, 0.22), lean: 0.09 * wave(t, 0.15), head: 0.1 * wave(t, 0.22), aft: s > 0.86 ? 1.5 - 9 * (s - 0.86) : 0.3 } },
    draw(t) { return { ...still, fore: 0.95 + 0.14 * wave(t, 1.6), lean: 0.13, bob: 0.4 * wave(t, 0.3), aft: 0.5 } },
    // `strike` counts the strokes landed so far: it steps each time the arm reaches the bottom.
    hammer(t) { const s = Math.abs(wave(t, 0.75)); return { ...still, fore: 0.7 + 1.5 * s, lean: 0.1 - 0.06 * s, bob: -1.2 * s, aft: 0.4, strike: Math.floor(t * 1.5) } },
    hover(t) { return { ...still, fore: 1.45 + 0.1 * wave(t, 0.2), aft: 0.2, bob: 0.5 * wave(t, 0.2) } },
    // Line by line down the code strip, then back to the top.
    read(t) { const s = (t % 3) / 3; return { ...still, fore: 1.5 - 0.5 * s, lean: 0.1, head: 0.06, aft: 0.2 } },
    watch(t) { return { ...still, fore: 1.0, aft: 0.3, lean: 0.05, bob: 0.6 * wave(t, 0.25), head: 0.08 * wave(t, 0.12) } },
    measure(t) { return { ...still, fore: 1.3, aft: 0.6, lean: 0.08, work: 0.5 + 0.5 * wave(t, 0.4) } },
    rattle(t) { return { ...still, fore: 1.25 + 0.1 * wave(t, 2.6), aft: 0.3, work: wave(t, 2.6) } },
    // One hand out to listen, a finger to where lips would be: shh.
    listen(t) { return { ...still, fore: 1.3, aft: 2.75, lean: 0.14, head: -0.08, bob: 0.3 * wave(t, 0.15) } },
    weigh(t) { return { ...still, fore: 1.05 + 0.05 * wave(t, 0.3), aft: 0.9 + 0.3 * Math.max(0, wave(t, 0.5)), lean: 0.04 } },
    doze(t) { return { ...still, lean: 0.2, head: 0.3 + 0.05 * wave(t, 0.12), bob: 0.8 * wave(t, 0.12), fore: 0.1, aft: -0.05, asleep: true } },
    break(t, phase) { const s = wave(t + phase * 9, 0.09); return { ...still, bob: 0.5 * wave(t + phase * 5, 0.2), fore: s > 0.7 ? 1.9 : 0.35, aft: 0.1, lean: 0.03 * s } },
    walk(t) { const s = wave(t, 1.9); return { ...still, fore: 0.6 * s, aft: -0.6 * s, bob: -Math.abs(s) * 1.2, step: s } },
    salute() { return { ...still, fore: 2.8, aft: 0, lean: -0.03 } },
    cheer(t, phase) { const s = wave(t + phase, 1.5); return { ...still, fore: 2.7 + 0.25 * s, aft: 2.7 - 0.25 * s, bob: -Math.abs(s) * 3.2 } },
    // Something just went wrong across the floor: stop, straighten up and look.
    freeze() { return { ...still, fore: 0.9, aft: 0.7, lean: -0.08, head: -0.12, bob: -1.5 } },
    // Loading a product onto the rescue cart.
    lift(t) { const s = 0.5 + 0.5 * wave(t, 0.8); return { ...still, fore: 1.2 + 0.5 * s, aft: 1.2 + 0.5 * s, lean: 0.16, bob: 1.2 - 2.4 * s } },
    stand() { return { ...still } },
  }
  const pose = (motion, t, phase) => (MOTIONS[motion] || MOTIONS.stand)(t, phase || 0)

  // ---- A robot --------------------------------------------------------------------

  // How a prop turns in the hand. The hammer's handle carries on along the forearm, head at the far end.
  const grip = (prop, angle) => prop === 'hammer' ? Math.PI : angle * 0.55 + Math.PI

  function arm(g, x, y, angle, color, prop, p) {
    g.save()
    g.translate(x, y)
    g.rotate(-angle)
    g.beginPath(); rr(g, -2.1, -1, 4.2, 12, 2.1); g.fillStyle = color; g.fill()
    g.beginPath(); g.arc(0, 11.5, 2.7, 0, Math.PI * 2); g.fill()
    if (prop && PROPS[prop]) {
      g.translate(0, 11.5)
      g.rotate(grip(prop, angle))
      PROPS[prop](g, p)
    }
    g.restore()
  }

  function antenna(g, kind, tint, lamp) {
    g.strokeStyle = tint; g.lineWidth = 1.6; g.lineCap = 'round'
    if (kind === 0) { g.beginPath(); g.moveTo(0, -42); g.lineTo(0, -47); g.stroke(); g.fillStyle = lamp; g.beginPath(); g.arc(0, -48.5, 2.2, 0, Math.PI * 2); g.fill() }
    if (kind === 1) for (const s of [-1, 1]) { g.beginPath(); g.moveTo(3.5 * s, -42); g.lineTo(5.5 * s, -47); g.stroke(); g.fillStyle = lamp; g.beginPath(); g.arc(5.8 * s, -48, 1.6, 0, Math.PI * 2); g.fill() }
    if (kind === 2) for (const s of [-1, 1]) { g.fillStyle = lamp; g.beginPath(); rr(g, s * 8.2 - 1.6, -38.5, 3.2, 6, 1.5); g.fill() }
    if (kind === 3) { g.fillStyle = tint; g.beginPath(); g.arc(0, -42, 5, Math.PI, 0); g.fill(); g.fillStyle = lamp; g.beginPath(); g.arc(0, -45.5, 1.6, 0, Math.PI * 2); g.fill() }
    if (kind === 4) { g.beginPath(); g.moveTo(-2, -42); g.lineTo(-2, -45); g.stroke(); g.fillStyle = tint; g.beginPath(); g.ellipse(-2, -46.5, 5, 2, -0.3, 0, Math.PI * 2); g.fill() }
    if (kind === 5) { g.fillStyle = tint; g.beginPath(); g.moveTo(-5, -42); g.lineTo(-7, -48); g.lineTo(1, -42); g.fill() }
  }

  // o: { recipe, prop, tier, advisory, pose, glyph, light (0..1), t }
  function robot(g, o) {
    const p = o.pose
    const [w, h, r, hips] = BODIES[o.recipe.body]
    // In an unlit district a robot is a silhouette with a rim of light.
    const lit = (hex) => mix(hex, mix(C.charcoal, C.black, 0.3), 0.72 * (1 - o.light))
    const tint = lit(TINTS[o.recipe.tint])
    const dark = lit(mix(TINTS[o.recipe.tint], C.black, 0.4))
    const rim = mix(TINTS[o.recipe.tint], o.light > 0.5 ? C.white : C.cyan, 0.5)

    g.fillStyle = alpha(C.black, 0.4)
    g.beginPath(); g.ellipse(0, 0.5, 11, 4.2, 0, 0, Math.PI * 2); g.fill()
    if (o.advisory) {
      // On trial: a dashed ring on the floor, as the board's dashed chips.
      g.save(); g.strokeStyle = alpha(C.cyan, 0.7); g.lineWidth = 1.2; g.setLineDash([3, 3])
      g.beginPath(); g.ellipse(0, 0.5, 15, 6, 0, 0, Math.PI * 2); g.stroke(); g.restore()
    }
    // Legs.
    for (const s of [-1, 1]) {
      const lift = p.step === null ? 0 : Math.max(0, p.step * s) * 3
      const fwd = p.step === null ? 0 : p.step * s * 2.2
      g.beginPath(); rr(g, s * 4.4 - 2.6 + fwd, -9 - lift, 5.2, 9, 2.4); g.fillStyle = dark; g.fill()
    }
    g.save()
    g.translate(0, p.bob)
    g.rotate(p.lean)
    arm(g, -w / 2 + 2.5, -25, p.aft, dark, null, p)
    // Body, with a rim of light down the side the light comes from.
    const torso = () => {
      g.beginPath()
      if (hips) { g.moveTo(-w / 2 + r, -8 - h); g.lineTo(w / 2 - r, -8 - h); g.quadraticCurveTo(w / 2, -8 - h, w / 2 + 1, -8 - h + r); g.lineTo(w / 2 + hips / 2, -11); g.quadraticCurveTo(w / 2 + hips / 2, -8, w / 2 + hips / 2 - 3, -8); g.lineTo(-w / 2 - hips / 2 + 3, -8); g.quadraticCurveTo(-w / 2 - hips / 2, -8, -w / 2 - hips / 2, -11); g.lineTo(-w / 2 - 1, -8 - h + r); g.quadraticCurveTo(-w / 2, -8 - h, -w / 2 + r, -8 - h); g.closePath() } else rr(g, -w / 2, -8 - h, w, h, r)
    }
    torso(); g.fillStyle = rim; g.fill()
    g.save(); torso(); g.clip(); g.translate(2.4, 0.6); torso(); g.fillStyle = tint; g.fill(); g.restore()
    // Model tier, on the chest. A reviewer on trial wears a trainee badge beside it.
    if (o.tier !== null && o.tier !== undefined) {
      const ink = lit(C.text)
      if (o.tier === 0) { g.fillStyle = ink; g.beginPath(); g.arc(2.5, -21, 1.6, 0, Math.PI * 2); g.fill() }
      for (let i = 0; i < o.tier; i++) { g.save(); g.translate(2.5 + (i - (o.tier - 1) / 2) * 5, -21); icon(g, 'star', 5.2, ink); g.restore() }
    }
    if (o.advisory) {
      g.save(); g.strokeStyle = lit(C.text); g.lineWidth = 0.9; g.setLineDash([1.6, 1.3])
      g.beginPath(); rr(g, -1.5, -16.5, 8, 5.5, 1.2); g.stroke(); g.restore()
    }
    // Head: a visor strip instead of a face, with a tiny glyph for how it is doing.
    g.save()
    g.translate(0, -30)
    g.rotate(p.head)
    g.translate(0, 30)
    antenna(g, o.recipe.head, dark, o.light > 0.3 ? mix(C.cyan, C.white, 0.3) : mix(C.cyan, C.charcoal, 0.4))
    const head = () => { g.beginPath(); rr(g, -8.5, -42.5, 17, 13, 5.5) }
    head(); g.fillStyle = rim; g.fill()
    g.save(); head(); g.clip(); g.translate(2.2, 0.5); head(); g.fillStyle = tint; g.fill(); g.restore()
    g.beginPath(); rr(g, -4.5, -39.5, 12.5, 6, 3); g.fillStyle = mix(C.charcoal, C.black, 0.3); g.fill()
    g.save()
    g.translate(2.2, -36.5)
    const glyph = p.asleep ? null : o.glyph || 'dot'
    if (glyph) icon(g, glyph, 6.4, glyph === 'check' ? C.pass : glyph === 'wrench' ? C.amber : glyph === 'bang' ? C.magenta : C.cyan)
    else { g.strokeStyle = alpha(C.cyan, 0.7); g.lineWidth = 1.1; g.beginPath(); g.moveTo(-3, 0.5); g.lineTo(3, 0.5); g.stroke() }
    g.restore()
    g.restore()
    arm(g, w / 2 - 2.5, -25, p.fore, tint, o.prop, p)
    g.restore()
    if (p.asleep) {
      // Off duty and dozing.
      g.fillStyle = alpha(C.text, 0.7); g.textAlign = 'center'; g.textBaseline = 'middle'
      for (let i = 0; i < 3; i++) {
        const f = ((o.t * 0.28 + i / 3) % 1)
        g.globalAlpha = (1 - f) * 0.8
        g.font = `700 ${5 + f * 4}px sans-serif`
        g.fillText('z', 9 + f * 7, -47 - f * 15)
      }
      g.globalAlpha = 1
    }
  }

  // ---- A person --------------------------------------------------------------------

  // o: { who, seed, t, light, waving, half, prop, walking, arm, thumb, hold }.
  // half: only from the waist up (at a window, in a cab). walking: a stride in
  // time with t. arm: where the near arm is, as an angle up from hanging, in
  // place of a wave. thumb: a thumbs-up at the end of it. hold: what the far
  // hand carries.
  function person(g, o) {
    const rand = A.seeded(A.hash(o.seed || o.who))
    const skin = SKIN[Math.floor(rand() * SKIN.length)]
    const hair = HAIR[Math.floor(rand() * HAIR.length)]
    const style = Math.floor(rand() * 4)
    const lit = (hex) => mix(hex, C.charcoal, 0.6 * (1 - o.light))
    const clothes = lit(CLOTHES[o.who] || CLOTHES.operator)
    const t = o.t
    const stride = o.walking ? Math.sin(t * 1.9 * Math.PI * 2) : 0
    const up = o.arm !== undefined && o.arm !== null ? o.arm : o.waving ? 2.6 + 0.35 * Math.sin(t * 6) : 0.2 + 0.4 * stride
    if (!o.half) {
      g.fillStyle = alpha(C.black, 0.4)
      g.beginPath(); g.ellipse(0, 0.5, 10, 4, 0, 0, Math.PI * 2); g.fill()
      for (const s of [-1, 1]) { g.beginPath(); rr(g, s * 3.6 - 2.5 + stride * s * 2.2, -14 - Math.max(0, stride * s) * 2.6, 5, 14, 2.2); g.fillStyle = lit(mix(C.lifted, C.charcoal, 0.3)); g.fill() }
    }
    if (o.walking) g.translate(0, -Math.abs(stride) * 1.1)
    // The far arm, the body, the near arm (which waves).
    g.save(); g.translate(-6.5, -30); g.rotate(-0.12 + (o.hold ? -0.5 : 0.4 * stride)); g.beginPath(); rr(g, -2, 0, 4, 13, 2); g.fillStyle = mix(clothes, C.black, 0.25); g.fill()
    if (o.hold && PROPS[o.hold]) { g.translate(0, 13); g.rotate(Math.PI + 0.5); PROPS[o.hold](g, {}) }
    g.restore()
    g.beginPath(); g.moveTo(-7, -32); g.quadraticCurveTo(0, -35, 7, -32); g.lineTo(8.5, -13); g.quadraticCurveTo(0, -10.5, -8.5, -13); g.closePath()
    g.fillStyle = clothes; g.fill()
    g.save(); g.translate(6.5, -30); g.rotate(-up)
    g.beginPath(); rr(g, -2, 0, 4, 13, 2); g.fillStyle = clothes; g.fill()
    g.beginPath(); g.arc(0, 13.5, 2.5, 0, Math.PI * 2); g.fillStyle = lit(skin); g.fill()
    if (o.thumb) { g.beginPath(); rr(g, -1.2, 13.5, 2.4, 6, 1.2); g.fill() } else if (o.prop && PROPS[o.prop]) { g.translate(0, 13.5); g.rotate(up * 0.55 + Math.PI); PROPS[o.prop](g, {}) }
    g.restore()
    // Head, and tall hair.
    g.fillStyle = lit(skin); g.beginPath(); g.arc(0, -39.5, 6.6, 0, Math.PI * 2); g.fill()
    g.fillStyle = lit(hair)
    g.beginPath()
    if (style === 0) rr(g, -7, -54, 14, 13, 6.5)
    else if (style === 1) { g.arc(0, -42, 7.2, Math.PI * 1.02, Math.PI * 1.98); g.arc(0, -50, 4.6, 0, Math.PI * 2) } else if (style === 2) rr(g, -7.4, -51, 14.8, 9, 3)
    else { g.moveTo(-7.2, -40); g.quadraticCurveTo(-9, -55, 3, -53); g.quadraticCurveTo(9, -51, 7.2, -42); g.quadraticCurveTo(0, -47, -7.2, -40) }
    g.fill()
    if (o.who === 'courier' || o.who === 'driver') {
      // A cap.
      g.fillStyle = clothes; g.beginPath(); g.arc(0, -42.5, 7.2, Math.PI, 0); g.fill(); g.beginPath(); rr(g, 2, -44, 9, 2.4, 1.2); g.fill()
    }
    if (o.who === 'operator') {
      // A headset, for the radio.
      g.strokeStyle = lit(C.text); g.lineWidth = 1.4
      g.beginPath(); g.arc(0, -40, 7.8, Math.PI * 1.1, Math.PI * 1.9); g.stroke()
      g.fillStyle = lit(C.text); g.beginPath(); rr(g, 5.6, -41.5, 3, 5, 1.4); g.fill()
    }
  }

  OW.cast = { recipe, robot, person, pose, grip, PROPS, MOTIONS, TINTS, SKIN, BODIES, HEADS }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
