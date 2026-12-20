# opal-team-floor

A shared factory floor for the team: every teammate's [Opal](https://github.com/sgvirtzman-ux/opal)
factory on one Opal Works island, for a wall TV, a tablet or a laptop. Each teammate runs their own
factory against Jira; this repo reads what those factories report on their tickets and draws it all
on one floor. The plan and its decisions are in [#1](https://github.com/sgvirtzman-ux/opal-team-floor/issues/1).

What it is not:

- **Not Opal's local floor.** Opal's own board and floor stay in Opal, unchanged. This is a fork,
  and it is free to go its own way.
- **Not a place to manage work.** It is read-only, like Opal Works.
- **Not for GitHub-tracked factories.** It reads Jira only.

## Status

The floor is forked and runs on its own (demo mode). It doesn't read team data yet: the reader
([#3](https://github.com/sgvirtzman-ux/opal-team-floor/issues/3)), hosting
([#4](https://github.com/sgvirtzman-ux/opal-team-floor/issues/4)) and the team snapshot source
([#5](https://github.com/sgvirtzman-ux/opal-team-floor/issues/5)) come next.

## Layout

```
web/                 the floor: floor.html, floor/*.js, assets/ (forked from Opal's factory/)
reader/              the Azure Function that turns Jira into snapshot.json (#3)
infra/               Bicep for storage, the Function app and Key Vault (#4)
fixtures/            sample data; team-snapshot.json is the team snapshot, format 1 (#1, §5)
tests/               test_floor.py and the Opal contract it checks against
tools/               opal-contract.py, which pins that contract from an Opal checkout
```

## Forked from

Forked from Opal at commit `c32c7f898e3c45829878efd5b5958fc970e7fdad`: `factory/floor.html`,
`factory/floor/` and `factory/assets/`, copied unchanged into `web/`.

Some of the floor's tests check it against other parts of Opal: the stages and transitions in
`factory/bin/job`, the board's columns, chip labels, repo colors, color tokens and cost functions in
`factory/dashboard.html`, and the reviewers Opal's `config.json` routes. Those files don't live
here, so `tests/opal-contract.json` pins them, with the commit they came from.

## Porting from Opal

Changes come across by hand, when they're wanted, never automatically.

1. Copy the change (a commit, a file, a function) from Opal's `factory/floor*` into `web/`.
2. If Opal's stages, board or routing changed, re-pin the contract from an Opal checkout at the
   commit you ported from:

   ```bash
   tools/opal-contract.py ../opal
   ```

3. Update the commit under [Forked from](#forked-from) to the one the contract names. Write it as
   "last synced to" once you've ported anything, so it's clear the code is no longer the fork as-is.
4. Run the tests, make the floor agree, and commit the floor, the contract and this README together.

## Running it locally

Any static server will do. With Python:

```bash
python3 -m http.server 8100 --directory web
```

Then open <http://127.0.0.1:8100/floor.html?demo=1>: the scripted demo, which needs no data. Without
`?demo=1` the page looks for Opal's `jobs/` folder and, finding none, says so. Reading the team
snapshot (`fixtures/team-snapshot.json`) arrives with #5.

The URL sets how the page opens, as in Opal:

| Parameter | What it does |
| --- | --- |
| `?demo=1` | A scripted demo instead of real jobs, with a DEMO tag. `&seed=<n>` repeats a run, `&speed=<x>` runs it faster, `&at=<seconds>` starts it there, `&freeze=<seconds>` holds one moment still. |
| `?kiosk=1` | A wall display: no status line, links or menu, the camera in Tour, the pointer and controls hidden after three idle seconds, fullscreen on the first click. |
| `?camera=overview\|tour\|follow` | The camera to start with. |
| `?sound=1` | Sound on (still silent until the first click or key). |
| `?quality=auto\|high\|low` | How much the page draws: `auto` gives things up when frames come slowly. |
| `?debug=1` | A panel to force a demo job to any stage or cause, add demo jobs, play any event or sound, cut the power and show the frame rate. |

For a wall TV: `floor.html?kiosk=1`, or `floor.html?kiosk=1&sound=1` to hear the siren. Click the page
once after it loads, to go fullscreen and let the browser play sound.

## Tests

```bash
python3 tests/test_floor.py
```

Standard library only. With `node` on PATH it also runs the page's logic (data, world state, crew,
motion, demo, alarm, sound, settings) with no browser; without `node`, those checks are skipped and
the suite says so. CI (`.github/workflows/tests.yml`) runs it with `node` on every push to `main`
and every pull request, and fails if the logic checks were skipped.

## License

GPLv3, as Opal is. Using it inside the company is fine. If it is ever distributed outside the
company, it has to stay GPLv3 and come with its source.
