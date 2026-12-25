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

- **The floor** reads the team snapshot and shows every factory
  ([#5](https://github.com/sgvirtzman-ux/opal-team-floor/issues/5)). It has run on sample data only.
- **The reader** is ported from Python to C# ([#10](https://github.com/sgvirtzman-ux/opal-team-floor/issues/10)).
  The C# reader (`reader/src/`) is the one going forward; the Python reader (`reader/teamfloor/`)
  stays as the reference until it is retired. Both are tested against a fake Jira only: neither has
  run in Azure or against a real Jira.
- **The infrastructure** ([#4](https://github.com/sgvirtzman-ux/opal-team-floor/issues/4)) is written
  and compiles, but has not been deployed yet. See [infra/README.md](infra/README.md).
- **Opal's side** is done: a factory can report its stage and job to its Jira ticket
  ([opal#171](https://github.com/sgvirtzman-ux/opal/issues/171)). It is off until a factory's config
  turns it on (`tracker.team_dashboard`).
- **The heartbeat** ([#6](https://github.com/sgvirtzman-ux/opal-team-floor/issues/6)) is in the reader
  and on the floor: a factory that stops shows as stopped or offline, and only its jobs dim. Like the
  rest, it is tested here and has not run in Azure. Opal's side of it, sending the heartbeat, is not
  built yet.
- **Next:** the first real deployment, with the Jira setup it needs (#4). After that, optionally,
  instant refresh ([#7](https://github.com/sgvirtzman-ux/opal-team-floor/issues/7)).

## Layout

```
web/                 the floor: floor.html, floor/*.js, assets/ (forked from Opal's factory/)
reader/              the reader, which turns Jira into snapshot.json: the C# solution (src/, see reader/README.md)
                     and the Python reference (teamfloor/, function_app.py)
infra/               Bicep for storage, the reader's App Service app and Key Vault, and deploy.py (see infra/README.md)
fixtures/            sample data; team-snapshot.json is the team snapshot, format 1 (#1, §5)
tests/               test_floor.py and the Opal contract it checks against; test_reader.py and its fake Jira;
                     test_infra.py
tools/               opal-contract.py, which pins that contract from an Opal checkout
```

## Forked from

Forked from Opal's `factory/floor.html`, `factory/floor/` and `factory/assets/` at commit
`c32c7f898e3c45829878efd5b5958fc970e7fdad`, and last synced to
`d9b9b5f0ebbd4408cd633f41731b6d0d7a98ea30` (the `parked` stage).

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

Any static server will do. From the repo's root, with Python:

```bash
python3 -m http.server 8100
```

Then open one of these:

- <http://127.0.0.1:8100/web/floor.html?source=fixture>: the sample team snapshot
  (`fixtures/team-snapshot.json`), with no Azure and no Jira. Its clock stands still at the moment
  the sample was made, so it is never stale.
- <http://127.0.0.1:8100/web/floor.html?demo=1>: the scripted demo, which needs no data.
- <http://127.0.0.1:8100/web/floor.html>: the real thing. It reads `web/snapshot.json`, which the
  reader writes ([below](#the-reader)), every 10 seconds.

### What the floor shows

- **A job's number is its Jira key,** and its tag, pennant and dock are its factory's. Hints name
  the factory whose person has to act.
- **Bays** follow the jobs at work across every factory, from 3 to 8. Past that, jobs wait on the
  rack. The harbor has room for four factories' docks; with more, the docks are plain.
- **The power goes out** when the snapshot is more than 3 minutes old by the server's clock (the
  response's `Date` less its `Last-Modified`): the reader has stopped. So a snapshot written once
  with `--once` goes dark after 3 minutes, still showing what it last saw.
- **A small note** says so when the reader can't read Jira (`reader_error`). The power stays on.
- **A factory that isn't running** has its own jobs dimmed, tagged "<name> stopped at 10:42" after
  a clean stop, or "<name> offline since 10:42" when its heartbeat has been missing for 3 minutes.
  Everyone else's jobs go on. A factory that has never sent a heartbeat is never dimmed.

The URL sets how the page opens, as in Opal:

| Parameter | What it does |
| --- | --- |
| `?source=fixture` | The sample snapshot instead of the real one, with a SAMPLE tag. Needs the repo's root served, not `web/`. |
| `?demo=1` | A scripted demo instead of real jobs, with a DEMO tag. `&seed=<n>` repeats a run, `&speed=<x>` runs it faster, `&at=<seconds>` starts it there, `&freeze=<seconds>` holds one moment still. |
| `?kiosk=1` | A wall display: no status line, links or menu, the camera in Tour, the pointer and controls hidden after three idle seconds, fullscreen on the first click. |
| `?camera=overview\|tour\|follow` | The camera to start with. |
| `?sound=1` | Sound on (still silent until the first click or key). |
| `?quality=auto\|high\|low` | How much the page draws: `auto` gives things up when frames come slowly. |
| `?debug=1` | A panel to force a demo job to any stage or cause, add demo jobs, play any event or sound, cut the power and show the frame rate. |

For a wall TV: `floor.html?kiosk=1`, or `floor.html?kiosk=1&sound=1` to hear the siren. Click the page
once after it loads, to go fullscreen and let the browser play sound.

## The reader

The reader searches Jira for every ticket a factory has reported on, builds one team snapshot, and
writes it to Blob Storage for the floor to read. **The C# reader** (`reader/src/`, an ASP.NET Core
app running Wolverine, for App Service) is the one going forward; [reader/README.md](reader/README.md)
covers its layout, settings, running it locally and debugging. **The Python reader**
(`reader/teamfloor/`, an Azure Function) is the reference it was ported from, and stays until it is
retired. Both follow the same rules:

- **What it reads:** each ticket's key, summary and status, and the one issue property Opal
  writes (`opal.factory.job`). Nothing else is asked for.
- **What gets out** is decided in one file, the allowlist (`SnapshotBuilder.cs`; `snapshot.py` in
  Python): the property's listed fields, each checked for type and shape. Anything else in a
  property is dropped. A property with a `format` the reader doesn't know, or with no factory, job
  or stage, is skipped and counted.
- **When it runs:** on a doorbell (`POST /doorbell` with an `x-api-key` header, rung by a Jira
  Automation rule) and on a tick each minute. A burst of doorbells makes one rebuild, and rebuilds
  never overlap. That bookkeeping lives in the process, so the reader runs as a single instance (#4).
- **When it writes:** when the snapshot changed, or when the stored one is older than 50 seconds.
  That second rule is a heartbeat: it lets the floor tell a quiet team from a dead reader by the
  snapshot's age. The C# reader's writes are conditional on the blob's ETag, so it never
  overwrites a newer snapshot.
- **Who is online:** a factory may send `POST /heartbeat` each minute, with a key of its own. The
  reader marks it offline 3 minutes after the last one, or at once when it says it is stopping. It
  keeps what it heard in memory and in the snapshot, nowhere else. (The C# reader only.)
- **When Jira fails:** the last snapshot stays up, with `reader_error` saying what kind of failure
  and since when. Rate limits and gateway errors (429, 502, 503, 504) are retried, waiting as long
  as Jira asks, up to 30 seconds; anything else waits for the next tick.
- **Secrets:** the Jira token, the doorbell key and the factories' keys are never logged or put in an error. Blob
  Storage is written with the app's managed identity, so there is no storage key or SAS.

To run the C# reader once from a terminal, with no Azure, writing the snapshot to a file (settings
in user secrets, see [reader/README.md](reader/README.md)):

```bash
cd reader/src/NNA.Engineering.TeamFloor.Api
dotnet run -- --once --out ../../../web/snapshot.json
```

The Python reader's settings are environment variables (`reader/local.settings.example.json` lists
them); to run it once:

```bash
cd reader
JIRA_SITE=... JIRA_EMAIL=... JIRA_TOKEN=... JIRA_PROJECTS=PROJ JIRA_STAGE_FIELD="Factory stage" \
  python3 -m teamfloor --out ../web/snapshot.json
```

## Deploying it

[infra/README.md](infra/README.md): one `az deployment group create`, then `infra/deploy.py` for the reader
and the pages. It also has the Jira admin's list, how to rotate the link, and the rough cost.

## Tests

```bash
python3 tests/test_floor.py
python3 tests/test_infra.py
python3 -m unittest discover -s tests -p "test_reader.py"
cd reader && dotnet test
```

The C# reader's tests (`reader/src/Tests/`) port every test group in `test_reader.py`, including
the check that the builder reproduces `fixtures/team-snapshot.json`, and add tests that run the
whole app (Wolverine included) in process. They need the .NET 10 SDK (or newer) and nothing else.

`test_reader.py` runs the reader against `tests/fake_jira.py`. It needs nothing installed; with
the reader's packages (`pip install -r reader/requirements.txt`) it also loads the Function app
and checks the Blob store, which are skipped otherwise.

`test_floor.py` is standard library only. With `node` on PATH it also runs the page's logic (data, world state, crew,
motion, demo, alarm, sound, settings) with no browser; without `node`, those checks are skipped and
the suite says so. CI (`.github/workflows/tests.yml`) runs it with `node` on every push to `main`
and every pull request, and fails if the logic checks were skipped. CI also builds the C# reader
(warnings are errors) and runs its tests, the Python reader's and the infrastructure's.

## License

GPLv3, as Opal is. Using it inside the company is fine. If it is ever distributed outside the
company, it has to stay GPLv3 and come with its source.
