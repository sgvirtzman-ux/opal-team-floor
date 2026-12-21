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
- **The reader** (C#, .NET 10, Wolverine) is written and tested against a stand-in Jira and Azurite.
  It has not yet run in Azure or against a real Jira: it needs the infrastructure
  ([#4](https://github.com/sgvirtzman-ux/opal-team-floor/issues/4)) and factories that report
  their state ([opal#171](https://github.com/sgvirtzman-ux/opal/issues/171)).

## Layout

```
web/                 the floor: floor.html, floor/*.js, assets/ (forked from Opal's factory/)
reader/              the reader: NNA.Engineering.TeamFloor.slnx, src/ and tests/ (see "The reader")
infra/               Bicep for storage, the reader's App Service app and Key Vault (#4)
fixtures/            sample data: team-snapshot.json (the team snapshot, format 1, #1 §5) and
                     reader-parity/ (what the original Python reader built, which the C# reader matches)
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

## The reader

`reader/` is an ASP.NET Core app, hosted as its own App Service app on an existing plan. It searches
Jira for every ticket a factory has reported on, builds one team snapshot, and writes it to Blob
Storage for the floor to read. The design is in [#11](https://github.com/sgvirtzman-ux/opal-team-floor/issues/11).

### How it's built

A Clean/Onion architecture with CQRS vertical slices, on Wolverine. Dependencies point inward only,
and `NNA.Engineering.TeamFloor.ArchitectureTests` fails the build's tests if they don't.

```
src/
  NNA.Engineering.TeamFloor.Domain          the snapshot model, the allowlist, the builder and the write
                                            policy. Pure; the BCL only.
  NNA.Engineering.TeamFloor.Application     the slices and the ports they need:
                                              Features/RebuildSnapshot  the command, its handler, its events
                                              Features/ReaderStatus     the query
  NNA.Engineering.TeamFloor.Infrastructure  the adapters: the Jira client, the Blob and file stores, the ledger
  NNA.Engineering.TeamFloor.Reader          the host: Wolverine, the endpoints (one folder per slice), the
                                            doorbell key, the ticker. Internal/Generated is Wolverine's code.
tests/                                      one test project per layer, plus the architecture tests
```

- **What it reads:** each ticket's key, summary and status, and the one issue property Opal
  writes (`opal.factory.job`). Nothing else is asked for.
- **What gets out** is decided in one place, `Domain/Snapshots/Allowlist/FactoryJobReader.cs`: the
  property's listed fields, each checked for type and shape. Anything else is dropped. A property
  with a `format` the reader doesn't know, or with no factory, job or stage, is skipped and counted.
  `fixtures/reader-parity/` holds what the original Python reader built from a set of awkward
  tickets, and a test requires the C# reader to build exactly the same.
- **When it runs:**
  - on a doorbell: `POST /doorbell`, rung by a Jira Automation rule, with the key in
    `X-Doorbell-Key`. It answers 202 at once, and the rebuild follows `Reader:SettleSeconds` later;
  - on a tick every minute, and once at start-up.

  Both put a `RebuildSnapshot` command on a local queue that handles one at a time, so rebuilds
  never overlap. A request made before the last Jira read started is skipped, because that read
  already covered it.
- **When it writes:** when the snapshot changed, or when the stored one is at least 50 seconds old.
  That second rule is a heartbeat: it lets the floor tell a quiet team from a stopped reader by the
  snapshot's age. Writes are conditional on the blob's ETag, so an older snapshot never replaces a
  newer one.
- **When Jira fails:** the last snapshot stays up, with `reader_error` saying what kind of failure
  and since when. Rate limits and gateway errors (429, 502, 503, 504) are retried, waiting as long
  as Jira asks, up to 30 seconds; anything else waits for the next tick.
- **Secrets:** the Jira token and the doorbell key are never logged, shown or put in an error.
  Blob Storage is written with the app's managed identity, so there is no storage key or SAS.
- **Other endpoints:** `GET /status` (with the key) says how the last rebuild went. `GET /health`
  is open, for App Service's health check. There are no others.

### Settings

App settings in Azure, with secrets as Key Vault references; environment variables or user
secrets locally (`Jira__Site`, and so on). They're checked at start-up, and the app refuses to start
with a message naming the bad setting.

| Setting | What it is |
| --- | --- |
| `Jira:Site` | `https://<name>.atlassian.net` |
| `Jira:Email`, `Jira:ApiToken` | The read-only service account and its API token (secret). |
| `Jira:Projects` | The project keys the factories work in, comma-separated (`PROJ,OPS`). |
| `Jira:StageField` | The "Factory stage" field as JQL names it: its name, or `cf[<id>]`. |
| `Jira:PropertyKey` | Default `opal.factory.job`. |
| `Doorbell:Key` | The key Jira Automation sends (secret, at least 32 characters). |
| `Reader:HeartbeatSeconds`, `TickSeconds`, `SettleSeconds`, `DoneHideDays` | Defaults 50, 60, 5 and 7. |
| `SnapshotStore:Kind` | `Blob` (default), or `File` in Development only. |
| `SnapshotStore:AccountUrl`, `Container`, `Prefix` | The storage account, `$web`, and the secret path the pages live under. |
| `SnapshotStore:FilePath` | Where `File` writes; Development sets `web/snapshot.json`. |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | When set, traces, metrics and logs go to Azure Monitor. |

### Running it locally

In Development the snapshot goes to `web/snapshot.json`, which is ignored by git, so the floor can
be served next to it:

```bash
cd reader/src/NNA.Engineering.TeamFloor.Reader
export Jira__Site=https://<name>.atlassian.net Jira__Email=... Jira__ApiToken=... \
       Jira__Projects=PROJ Jira__StageField="Factory stage" Doorbell__Key=<32+ characters>
dotnet run
```

### Wolverine's generated code

Wolverine's glue code for the handlers and endpoints is generated ahead of time into
`src/NNA.Engineering.TeamFloor.Reader/Internal/Generated` and committed. The app loads it in Static
mode, so nothing is compiled at runtime. After changing a handler, an endpoint or what one takes,
regenerate it:

```bash
cd reader/src/NNA.Engineering.TeamFloor.Reader
dotnet build && ASPNETCORE_ENVIRONMENT=Production dotnet run --no-build -- codegen write
```

CI fails when the committed code is out of date.

## Tests

```bash
python3 tests/test_floor.py                      # the floor

cd reader                                        # the reader
npx azurite-blob --skipApiVersionCheck --loose & # the Blob store's tests need Azurite
dotnet test --solution NNA.Engineering.TeamFloor.slnx
```

`test_floor.py` is standard library only. With `node` on PATH it also runs the page's logic (data,
world state, crew, motion, demo, alarm, sound, settings) with no browser; without `node`, those checks
are skipped and the suite says so.

The reader's tests use xUnit v3 and Shouldly, WireMock.Net standing in for Jira, Azurite for Blob
Storage, and Alba for the whole app through HTTP and Wolverine. The Blob store's tests fail, rather
than skip, when Azurite isn't running. `AZURITE_BLOB_CONNECTION_STRING` points them elsewhere.

CI (`.github/workflows/tests.yml`) runs both on every push to `main` and every pull request:
- the floor, with `node`;
- the reader: format, a Release build with warnings as errors, the generated-code check, and every
  test against Azurite.

## License

GPLv3, as Opal is. Using it inside the company is fine. If it is ever distributed outside the
company, it has to stay GPLv3 and come with its source.
