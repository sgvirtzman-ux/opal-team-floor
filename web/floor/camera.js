/* Opal Works: the free camera's arithmetic.

   A view is { f, cx, cy }: how far in the camera is (1 is the whole island),
   and which point of the overview, in CSS px, sits mid-screen. `size` is the
   canvas, { w, h } in CSS px. A view never leaves the overview's frame, so at
   f = 1 there is only one: the centre.

   render.js moves the camera with these, for the hand (wheel, pinch, drag,
   double-click, keys) and for the Tour and Follow cameras' own clamp.

   Pure: no DOM, no clock. Every function returns a new view. */
(function (OW) {
  const between = (v, lo, hi) => Math.min(Math.max(v, lo), hi)

  // The nearest view inside the overview's frame, no further in than maxZoom.
  function clamp(view, size, maxZoom) {
    const f = between(view.f, 1, maxZoom)
    const [hw, hh] = [size.w / (2 * f), size.h / (2 * f)]
    return { f, cx: between(view.cx, hw, size.w - hw), cy: between(view.cy, hh, size.h - hh) }
  }

  // Zoom to `f` about a point of the screen: what is under the point stays under it, as far as the frame allows.
  function zoomAt(view, point, f, size, maxZoom) {
    const to = between(f, 1, maxZoom)
    const [dx, dy] = [point.x - size.w / 2, point.y - size.h / 2]
    return clamp({ f: to, cx: view.cx + dx / view.f - dx / to, cy: view.cy + dy / view.f - dy / to }, size, maxZoom)
  }

  // Move what is drawn by (dx, dy) screen px, as a drag does: the view goes the other way.
  function pan(view, dx, dy, size, maxZoom) {
    return clamp({ f: view.f, cx: view.cx - dx / view.f, cy: view.cy - dy / view.f }, size, maxZoom)
  }

  // As close as the camera goes, on a point of the overview.
  function focus(point, size, maxZoom) {
    return clamp({ f: maxZoom, cx: point.x, cy: point.y }, size, maxZoom)
  }

  // A press that has moved more than `threshold` px from where it began is a drag, not a click.
  function dragged(from, to, threshold) {
    return Math.hypot(to.x - from.x, to.y - from.y) > threshold
  }

  OW.camera = { clamp, zoomAt, pan, focus, dragged }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
