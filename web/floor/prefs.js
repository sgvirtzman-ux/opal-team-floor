/* Opal Works: the settings a person can choose.

   The camera, sound, the conveyor hum, quality and motion, and whether the
   list of jobs waiting for a person is shown or folded away. Each has a default,
   a choice made in the Menu that is remembered in localStorage, and (for most)
   a URL parameter. The URL wins, so a link or a wall display's bookmark always
   opens the way it was written:

     ?camera=overview|tour|follow
     ?sound=1                      still silent until the first click or key
     ?quality=auto|high|low
     ?kiosk=1                      a wall display: less on screen, starts in
                                   Tour, hides the pointer when it is idle

   Nothing here is written to factory/config.json: that file is the factory's.
   localStorage can throw (a private window, storage blocked by policy), on
   reading the property as well as on using it, so every touch is wrapped.

   Pure but for the storage it is handed: no DOM. */
(function (OW) {
  const CAMERAS = ['overview', 'tour', 'follow']
  const QUALITIES = ['auto', 'high', 'low']
  const MOTIONS = ['auto', 'less']
  const ALERTS = ['open', 'collapsed']
  const OFF = ['0', 'false', 'off', 'no']
  const PREFIX = 'opalworks.'

  // A flag in the URL: true when it is there and not switched off, null when it isn't there.
  function flag(params, name) {
    if (!params.has(name)) return null
    return !OFF.includes(String(params.get(name)).toLowerCase())
  }

  const one = (value, allowed) => (allowed.includes(value) ? value : null)

  // storage(() => localStorage) -> { get, set } that never throw.
  function storage(open) {
    const box = () => { try { return open() } catch { return null } }
    return {
      get(key) { try { const s = box(); return s ? s.getItem(PREFIX + key) : null } catch { return null } },
      // -> whether it was remembered.
      set(key, value) { try { const s = box(); if (!s) return false; s.setItem(PREFIX + key, String(value)); return true } catch { return false } },
    }
  }

  // (the URL's parameters, the storage) -> the settings to start with.
  function resolve(params, stored) {
    const kiosk = flag(params, 'kiosk') === true
    const sound = flag(params, 'sound')
    return {
      kiosk,
      // A wall display starts in Tour, unless its link says otherwise.
      camera: one(params.get('camera'), CAMERAS) || (kiosk ? 'tour' : one(stored.get('camera'), CAMERAS) || 'overview'),
      sound: sound !== null ? sound : stored.get('sound') === 'on',
      hum: stored.get('hum') === 'on',
      quality: one(params.get('quality'), QUALITIES) || one(stored.get('quality'), QUALITIES) || 'auto',
      motion: one(stored.get('motion'), MOTIONS) || 'auto',
      // The list of who is waiting for a person, top left: shown, or folded down to its heading.
      alerts: one(stored.get('alerts'), ALERTS) || 'open',
    }
  }

  // Remember one choice, as the words resolve() reads back.
  function remember(stored, key, value) {
    return stored.set(key, typeof value === 'boolean' ? (value ? 'on' : 'off') : value)
  }

  OW.prefs = { resolve, remember, storage, flag, CAMERAS, QUALITIES, MOTIONS }
})(globalThis.OpalWorks = globalThis.OpalWorks || {})
