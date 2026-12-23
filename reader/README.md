# The reader (C#)

`NNA.Engineering.TeamFloor` turns Jira into the team snapshot (`snapshot.json`, format 1) and
writes it to the Blob static website the team floor reads. It is an ASP.NET Core app on .NET 10,
for its own App Service app on an existing plan, running [Wolverine](https://wolverinefx.net/) for
its one message. It has no database and no durable messaging.

It is the port of the Python reader in `teamfloor/` (#10), which stays as the reference for now.
The rules are the same; [the repo's README](../README.md#the-reader) lists them.

## Layout

Clean/Onion, with CQRS vertical slices, as in the team's other services. Dependencies point inward
only: Api → Infrastructure → Application → Domain.

```
NNA.Engineering.TeamFloor.sln
src/
  NNA.Engineering.TeamFloor.Domain/          Snapshots/: the snapshot's records. No dependencies.
  NNA.Engineering.TeamFloor.Application/     the slice, the allowlist, interfaces for Jira and the store,
                                             options read by the slice, endpoint discovery, middleware
  NNA.Engineering.TeamFloor.Infrastructure/  the Jira client, the Blob and file stores, options and their
                                             validation, DI
  NNA.Engineering.TeamFloor.Api/             the host: Program.cs, Wolverine, /app-info, /health, --once
  Tests/NNA.Engineering.TeamFloor.Tests/     xUnit, folders mirroring src/
```

## Entry points

| Entry point | What it does |
| --- | --- |
| `POST /doorbell` | Rung by a Jira Automation rule when a factory ticket changes. Needs the doorbell key in an `x-api-key` header (401 without it). Schedules a rebuild `Doorbell:DelaySeconds` ahead and answers 202, and does nothing else. |
| The tick | `RebuildSnapshotJob` publishes a rebuild every `Snapshot:TickSeconds`. It catches whatever a lost doorbell missed, and keeps the heartbeat going. |
| `GET /health`, `GET /app-info` | Liveness, and which build is running. |
| `dotnet run -- --once` | One rebuild, then exit. For laptops. |

## The slice: `Application/Snapshots/RebuildSnapshot/`

| File | Role |
| --- | --- |
| `RebuildSnapshot.cs` | The message (`RequestedAt`, `Trigger`), plus `RebuildTrigger` and `RebuildOutcome`. |
| `RebuildSnapshotHandler.cs` | The Wolverine handler, and the only place with side effects: read the stored snapshot, search Jira, build, write. |
| `RebuildSnapshotEndpoint.cs` | `POST /doorbell`. |
| `RebuildSnapshotJob.cs` | The tick. |
| `RebuildTracker.cs` | When the last Jira read started. |
| `DoorbellKey.cs` | The key check: constant time, and it doesn't leak the key's length. |

**Coalescing.** The `snapshot-rebuild` local queue is in memory and handles one message at a time,
so rebuilds never overlap. The handler skips a message requested before the last Jira read
started, because that read already covered it. The doorbell's delay gathers a burst of rings into
one rebuild, and a ring that arrives during a rebuild gets one more. A message lost in a restart
costs nothing: the next tick catches up.

**Failures.** A failed rebuild is logged and discarded, never retried, because the next tick is the
retry. Jira failures keep the last snapshot up with `reader_error`. A `412` on the write means
someone else wrote a newer snapshot since the read, so this one is dropped.

## The services

- **`SnapshotBuilder`** (Application) is **the allowlist**, and the security-relevant file: only a
  ticket's key, summary, status and link, plus the property's listed fields, each checked for type
  and shape, reach a screen.
- **`JiraClient`** (Infrastructure) makes one search, `POST /rest/api/3/search/jql`, asking for
  `summary`, `status` and the property only, and pages with `nextPageToken`. Errors carry a kind
  and a status, never the token or Jira's response.
- **`BlobSnapshotStore`** writes `<Blob:Prefix>/snapshot.json` in `$web` with the app's managed
  identity (`DefaultAzureCredential`: your own sign-in on a laptop), as `application/json` with
  `Cache-Control: no-cache`, conditional on the ETag it read. **`FileSnapshotStore`** is used
  instead when `Snapshot:OutFile` is set.

## Configuration

Settings come from `appsettings.json`, then user secrets (in Development), then environment
variables (`Jira__Token`, and so on), then the command line. In Azure they are app settings, with
Key Vault references for the secrets. Every setting is validated at startup, and a bad one stops
the app with a message that names the setting but never its value.

| Setting | Default | What it is |
| --- | --- | --- |
| `Jira:Site` | | `https://<name>.atlassian.net`, no path |
| `Jira:Email` | | The read-only service account |
| `Jira:Token` | | Its API token. **Secret** (Key Vault). |
| `Jira:Projects` | | The project keys the factories work in: a list, or one comma-separated value (`PROJ,OPS`) |
| `Jira:StageField` | `Factory stage` | The "Factory stage" field as JQL names it: its name, or `cf[<id>]` |
| `Jira:PropertyKey` | `opal.factory.job` | The issue property the factories write |
| `Snapshot:DoneHideDays` | 7 | How long a finished job stays on the floor (0–365) |
| `Snapshot:HeartbeatSeconds` | 50 | An unchanged snapshot is rewritten once it is this old (10–3600) |
| `Snapshot:TickSeconds` | 60 | How often to rebuild without a doorbell (1–3600) |
| `Snapshot:OutFile` | | Write to this file instead of Blob Storage (local runs) |
| `Doorbell:DelaySeconds` | 2 | How long a ring waits, gathering a burst into one rebuild (0–20) |
| `Doorbell:Key` | | The key a ring must carry, at least 16 characters. **Secret** (Key Vault). |
| `Blob:AccountUrl` | | `https://<account>.blob.core.windows.net` (not needed with `Snapshot:OutFile`) |
| `Blob:Container` | `$web` | The static website's container |
| `Blob:Prefix` | | The secret path the floor's pages live under |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | | When set, logs, traces and metrics go to Application Insights |

## Running it locally

Put the settings in user secrets once:

```bash
cd src/NNA.Engineering.TeamFloor.Api
dotnet user-secrets set Jira:Site https://<name>.atlassian.net
dotnet user-secrets set Jira:Email <service account email>
dotnet user-secrets set Jira:Token <API token>
dotnet user-secrets set Jira:Projects PROJ,OPS
dotnet user-secrets set Doorbell:Key <any 16+ characters>
```

Then rebuild the snapshot once, into the floor's folder, and look at it with the floor
(`python3 -m http.server 8100` from the repo root, then `/web/floor.html`; it goes dark once the
snapshot is 3 minutes old):

```bash
dotnet run -- --once --out ../../../web/snapshot.json
```

The exit code is 0 when it wrote (or nothing changed), 1 when Jira failed, and 2 for anything else,
such as a bad setting. Running it without `--once` (`dotnet run`, with `Snapshot:OutFile` set, or
the `Blob` settings and an `az login`) starts the app, with the tick and the doorbell:

```bash
curl -X POST -H "x-api-key: <your doorbell key>" http://localhost:5046/doorbell
```

## Tests

```bash
dotnet test
```

They port every test group of the Python reader's `tests/test_reader.py`, including the check that
the builder reproduces `fixtures/team-snapshot.json` (read from the repo root). The Api tests start
the whole app in process, Wolverine included, with a fake Jira and an in-memory store, and one of
them uses the app's own Jira client against a fake Jira on a local port.

## Debugging

- **`reader_error` on the floor.** `kind` says what failed. *not signed in*: the token is wrong or
  expired. *not allowed to read these projects*: the service account lacks access. *Jira rejected
  the search*: check `Jira:Projects` and `Jira:StageField`. *rate limited* and *could not be
  reached* usually clear on their own. `at` is when the trouble began.
- **The snapshot isn't updating.** Look for `Snapshot store failed` in the logs: it names the
  storage status and error code. `can't sign in to storage` means the managed identity (or your
  `az login`) has no token. `AuthorizationPermissionMismatch` means it needs Storage Blob Data
  Contributor on the container. An unchanged snapshot is rewritten only every
  `Snapshot:HeartbeatSeconds`, so a quiet team's snapshot ages up to that long.
- **`The snapshot changed since it was read` in the logs.** Another writer won a conditional write,
  usually a second instance. One now and then is harmless; a steady stream means the app is
  scaled out, and it should run as a single instance.
- **`Long running message`.** A rebuild took over a second. Jira's retries (up to 30 seconds per
  wait) and Azure sign-in on a laptop are the usual causes.
