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

- **The floor** is forked and runs on its own (demo mode). It doesn't read team data yet; that is
  [#5](https://github.com/sgvirtzman-ux/opal-team-floor/issues/5).
- **The reader** is written and tested against a fake Jira. It has not yet run in Azure or against
  a real Jira: it needs the infrastructure
  ([#4](https://github.com/sgvirtzman-ux/opal-team-floor/issues/4)) and factories that report
  their state ([opal#171](https://github.com/sgvirtzman-ux/opal/issues/171)).

## Layout

```
web/                 the floor: floor.html, floor/*.js, assets/ (forked from Opal's factory/)
reader/              the Azure Function that turns Jira into snapshot.json; its logic is in reader/teamfloor/
infra/               Bicep for storage, the Function app and Key Vault (#4)
fixtures/            sample data; team-snapshot.json is the team snapshot, format 1 (#1, §5)
tests/               test_floor.py and the Opal contract it checks against; test_reader.py and its fake Jira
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

## The reader

`reader/` is an Azure Function app (Python). It searches Jira for every ticket a factory has
reported on, builds one team snapshot, and writes it to Blob Storage for the floor to read.

- **What it reads:** each ticket's key, summary and status, and the one issue property Opal
  writes (`opal.factory.job`). Nothing else is asked for.
- **What gets out** is decided in one file, `reader/teamfloor/snapshot.py`: the property's listed
  fields, each checked for type and shape. Anything else in a property is dropped. A property with
  a `format` the reader doesn't know, or with no factory, job or stage, is skipped and counted.
- **When it runs:** on a doorbell (`POST /api/doorbell`, rung by a Jira Automation rule, needs the
  function key) and on a timer each minute. Doorbells within 5 seconds of each other make one
  rebuild, and rebuilds never overlap. That bookkeeping lives in the process, so the Function app
  must run as a single instance (#4 sets this).
- **When it writes:** when the snapshot changed, or when the stored one is older than 50 seconds.
  That second rule is a heartbeat: it lets the floor tell a quiet team from a dead reader by the
  snapshot's age.
- **When Jira fails:** the last snapshot stays up, with `reader_error` saying what kind of failure
  and since when. Rate limits and gateway errors (429, 502, 503, 504) are retried, waiting as long
  as Jira asks, up to 30 seconds; anything else waits for the next minute's tick.
- **Secrets:** the Jira token is never logged or put in an error. Blob Storage is written with the
  Function's managed identity, so there is no storage key or SAS.

Settings (app settings in Azure; `reader/local.settings.example.json` lists them):

| Setting | What it is |
| --- | --- |
| `JIRA_SITE` | `https://<name>.atlassian.net` |
| `JIRA_EMAIL`, `JIRA_TOKEN` | The read-only service account and its API token (a Key Vault reference in Azure). |
| `JIRA_PROJECTS` | The project keys the factories work in, comma-separated. |
| `JIRA_STAGE_FIELD` | The "Factory stage" field as JQL names it: its name, or `cf[<id>]`. |
| `JIRA_PROPERTY_KEY` | Default `opal.factory.job`. |
| `DONE_HIDE_DAYS` | How long a finished job stays on the floor. Default 7. |
| `HEARTBEAT_SECONDS`, `DEBOUNCE_SECONDS` | Defaults 50 and 5. |
| `BLOB_ACCOUNT_URL`, `BLOB_CONTAINER`, `BLOB_PREFIX` | Where the snapshot goes: the storage account, `$web`, and the secret path. |

To run it once from a terminal, with no Azure, writing the snapshot to a file:

```bash
cd reader
JIRA_SITE=... JIRA_EMAIL=... JIRA_TOKEN=... JIRA_PROJECTS=PROJ JIRA_STAGE_FIELD="Factory stage" \
  python3 -m teamfloor --out ../web/snapshot.json
```

## Tests

```bash
python3 tests/test_floor.py
python3 -m unittest discover -s tests -p "test_reader.py"
```

`test_reader.py` runs the reader against `tests/fake_jira.py`. It needs nothing installed; with
the reader's packages (`pip install -r reader/requirements.txt`) it also loads the Function app
and checks the Blob store, which are skipped otherwise.

`test_floor.py` is standard library only. With `node` on PATH it also runs the page's logic (data, world state, crew,
motion, demo, alarm, sound, settings) with no browser; without `node`, those checks are skipped and
the suite says so. CI (`.github/workflows/tests.yml`) runs it with `node` on every push to `main`
and every pull request, and fails if the logic checks were skipped.

## License

GPLv3, as Opal is. Using it inside the company is fine. If it is ever distributed outside the
company, it has to stay GPLv3 and come with its source.
