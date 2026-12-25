# The reader (C#)

`NNA.Engineering.TeamFloor` turns Jira into the team snapshot (`snapshot.json`, format 1) and
writes it to the Blob static website the team floor reads. It is an ASP.NET Core app on .NET 10,
for its own App Service app on an existing plan, running [Wolverine](https://wolverinefx.net/) for
its messages. It has no database and no durable messaging.

It is the port of the Python reader in `teamfloor/` (#10), which stays as the reference for now.
The rules are the same; [the repo's README](../README.md#the-reader) lists them.

## Layout

Clean/Onion, with CQRS vertical slices, as in the team's other services. Dependencies point inward
only: Api → Infrastructure → Application → Domain.

```
NNA.Engineering.TeamFloor.sln
src/
  NNA.Engineering.TeamFloor.Domain/          Snapshots/: the snapshot's records. No dependencies.
  NNA.Engineering.TeamFloor.Application/     the two slices, the allowlist, interfaces for Jira, the store
                                             and the factory keys, options read by the slices, endpoint
                                             discovery, middleware
  NNA.Engineering.TeamFloor.Infrastructure/  the Jira client, the Blob and file stores, the factory keys in
                                             Key Vault, options and their validation, DI
  NNA.Engineering.TeamFloor.Api/             the host: Program.cs, Wolverine, /app-info, /health, --once
  Tests/NNA.Engineering.TeamFloor.Tests/     xUnit, folders mirroring src/
```

## Entry points

| Entry point | What it does |
| --- | --- |
| `POST /doorbell` | Rung by a Jira Automation rule when a factory ticket changes. Needs the doorbell key in an `x-api-key` header (401 without it). Schedules a rebuild `Doorbell:DelaySeconds` ahead and answers 202, and does nothing else. |
| `POST /heartbeat` | Sent by a running factory every minute or so, and once more when it stops cleanly. Needs that factory's own key in an `x-api-key` header (401 without it). Answers 204. See [below](#the-slice-applicationfactoriesrecordheartbeat). |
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

**Coalescing.** The `snapshot-rebuild` local queue is in memory and handles one message at a time,
so rebuilds never overlap. The handler skips a message requested before the last Jira read
started, because that read already covered it. The doorbell's delay gathers a burst of rings into
one rebuild, and a ring that arrives during a rebuild gets one more. A message lost in a restart
costs nothing: the next tick catches up.

**Failures.** A failed rebuild is logged and discarded, never retried, because the next tick is the
retry. Jira failures keep the last snapshot up with `reader_error`. A `412` on the write means
someone else wrote a newer snapshot since the read, so this one is dropped.

## The slice: `Application/Factories/RecordHeartbeat/`

Without a heartbeat, a factory that has crashed looks like a set of stuck jobs. Jira can't carry one
(a write to every ticket every minute), so a factory tells the reader directly (#6).

```
POST /heartbeat
x-api-key: <that factory's key>

{"factory": "alex", "format": 1, "at": "2026-12-20T18:00:00Z", "stopped": false}
```

`factory` is the name the factory's jobs carry, and `format` is 1. `at` is optional and only checked
for shape: the reader's own clock says when a heartbeat arrived, so a factory's clock can't make it
look alive or dead. `stopped: true` is a clean stop. Anything else in the body is ignored. Answers:
204; 400 for a body that isn't a heartbeat; 401 for a missing, wrong or revoked key, or a factory
with no key; 503 while the reader has never been able to read the keys.

| File | Role |
| --- | --- |
| `RecordHeartbeat.cs` | The message (`Factory`, `Stopped`, `ReceivedAt`). |
| `RecordHeartbeatEndpoint.cs` | `POST /heartbeat`: reads the body, checks the key, sends the message. |
| `RecordHeartbeatHandler.cs` | The Wolverine handler: notes the heartbeat, and publishes a rebuild when it is news. |
| `../FactoryRegistry.cs` | When each factory was last heard from, in memory. |
| `../FactoryKeys.cs` | The key check, and when the keys are read again. |
| `../FactoryName.cs` | What a factory's name may be. The allowlist uses it too. |

**What the snapshot says.** Each rebuild works out every factory's `online` afresh from its last
heartbeat: `true` within `Snapshot:OfflineAfterSeconds` (3 minutes), `false` after that, and `null` for
a factory never heard from, which the floor shows as before. A clean stop is `online: false` with
`stopped: true` at once. `last_seen` is the last heartbeat, or the stop. This happens when Jira is
down too, so a factory that dies during a Jira outage still goes offline.

**When it shows.** A steady heartbeat only updates memory, and the next tick writes it out. A
heartbeat that is news (a first one, a stop, a start after a stop, a return after being offline)
asks for a rebuild at once.

**Where it is kept.** In memory, and in the snapshot: the reader has no other store, and its identity
can write nowhere else. A reader that has just started learns `last_seen` and `stopped` back from the
stored snapshot. A restart can lose at most the last minute's heartbeats, and the next one from each
factory puts that right. Rotating the link starts a new snapshot, so until each factory's next
heartbeat nobody is marked offline.

**Keys.** One per factory, so one leaked key can be revoked alone. In Azure each is a Key Vault secret
(`infra/deploy.py key` issues and revokes them, see [infra/README.md](../infra/README.md#factory-heartbeats)),
read with the app's managed identity. The reader lists them at most once every
`Factories:KeyRefreshSeconds`, however many calls come in, and fetches a key again only when its secret
has changed; a failed read keeps the keys read last. A wrong key, a revoked key and an unknown factory
all get the same 401. A key is never logged: a refused heartbeat logs the factory's name only.

## The services

- **`SnapshotBuilder`** (Application) is **the allowlist**, and the security-relevant file: only a
  ticket's key, summary, status and link, plus the property's listed fields, each checked for type
  and shape, reach a screen.
- **`JiraClient`** (Infrastructure) makes one search, `POST /rest/api/3/search/jql`, asking for
  `summary`, `status` and the property only, and pages with `nextPageToken`. Errors carry a kind
  and a status, never the token or Jira's response.
- **`KeyVaultFactoryKeySource`** (Infrastructure) reads the factories' keys: the enabled secrets named
  `factory-key-<name in hex>`, and no other secret. **`ConfiguredFactoryKeySource`** is used instead
  when `Factories:KeyVaultUrl` isn't set, and takes them from `Factories:Keys`.
- **`ApiKey`** (Application) is the key comparison for both endpoints: constant time, and it doesn't
  leak the key's length.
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
| `Snapshot:OfflineAfterSeconds` | 180 | A factory whose last heartbeat is older than this is shown offline (30–86400) |
| `Snapshot:OutFile` | | Write to this file instead of Blob Storage (local runs) |
| `Doorbell:DelaySeconds` | 2 | How long a ring waits, gathering a burst into one rebuild (0–20) |
| `Doorbell:Key` | | The key a ring must carry, at least 16 characters. **Secret** (Key Vault). |
| `Factories:KeyVaultUrl` | | The Key Vault holding each factory's heartbeat key, `https://<name>.vault.azure.net/`. Empty to use `Factories:Keys`. |
| `Factories:KeyRefreshSeconds` | 120 | How long the keys are kept before they are read again; a new or revoked key counts within this (10–3600) |
| `Factories:Keys:<factory>` | | For local runs: that factory's key, at least 16 characters. **Secret** (user secrets). |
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

To try a heartbeat, give a factory a key (`dotnet user-secrets set Factories:Keys:alex <any 16+ characters>`),
start the app, and send one. `alex`'s jobs dim on the floor three minutes after the last one, or at
once with `"stopped": true`:

```bash
curl -i -X POST -H "x-api-key: <alex's key>" -H "content-type: application/json" \
  -d '{"factory": "alex", "format": 1}' http://localhost:5046/heartbeat
```

## Tests

```bash
dotnet test
```

They port every test group of the Python reader's `tests/test_reader.py`, including the check that
the builder reproduces `fixtures/team-snapshot.json` (read from the repo root). The heartbeat's tests
have no Python counterpart: the Python reader has no heartbeat, and writes every factory as unknown.
The Key Vault source is tested against a stub HTTP transport, not a vault. The Api tests start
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
- **A running factory shows offline, or never shows as anything.** Its heartbeats aren't arriving, or
  are refused: `Heartbeat refused for <name>` in the logs is a wrong or revoked key, or a name that
  isn't the one the key was issued for. `Factory keys not read` means the reader can't read the vault.
  A factory that has never sent a heartbeat stays `online: null`, and its jobs are never dimmed.
- **`The snapshot changed since it was read` in the logs.** Another writer won a conditional write,
  usually a second instance. One now and then is harmless; a steady stream means the app is
  scaled out, and it should run as a single instance.
- **`Long running message`.** A rebuild took over a second. Jira's retries (up to 30 seconds per
  wait) and Azure sign-in on a laptop are the usual causes.
