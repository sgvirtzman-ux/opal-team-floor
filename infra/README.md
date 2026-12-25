# Infrastructure

`main.bicep` creates everything the team floor needs in Azure, except the App Service plan: the
reader goes on one you already have. **None of this has been deployed yet.** The template compiles
and `deploy.py` is tested against a stand-in for `az`; the first real deployment is still to come.

| What | Why |
| --- | --- |
| Storage account | The static website: the pages and `snapshot.json`. It takes no keys and no SAS, and its container can't be listed. |
| App Service app | The reader, on your plan, with an identity of its own. |
| Key Vault | The Jira token, the doorbell key and, once issued, each factory's heartbeat key. The reader may read its secrets and change none. |
| Application Insights and its workspace | The reader's logs, 30 days, capped at about 5 GB a month. |

The reader's identity can write to the `$web` container and nowhere else, and read the vault's secrets. The push for
[#7](https://github.com/sgvirtzman-ux/opal-team-floor/issues/7) (Web PubSub) isn't here: it comes with
the code that uses it.

## Picking the plan

- **Windows or Linux:** either. The template reads the plan's OS and region and follows them.
- **Tier:** Basic or higher. Free and Shared have no Always On, and the reader's minute tick needs it.
- **Subscription:** the plan has to be in the one you deploy to. Its resource group can be another.
- **Instances:** the reader is meant to run as one. The deployment prints `planInstances`. If that is
  more than 1, the reader runs on each: safe, because it never writes over a newer snapshot, but it asks
  Jira that many times as often. Per-app scaling on the plan would pin it to one. **Don't turn that on
  for a shared plan without checking its other apps first:** it changes how many instances they get too.

## What you need

- `az` (signed in), Python 3, and the .NET 10 SDK. `az` fetches Bicep by itself.
- Rights to create resources **and role assignments** in the resource group: Owner, or Contributor plus
  Role Based Access Control Administrator. Contributor alone fails at the role assignments.
- Rights to put an app on the plan (`Microsoft.Web/serverfarms/join/action`), if it's in another group.

## Deploying

1. Copy `main.example.bicepparam` to `main.bicepparam` (git-ignored) and fill it in.

2. Set the secrets. Keep `FLOOR_TOKEN` somewhere safe: it is the link. Make the two random ones with
   `python3 -c "import secrets; print(secrets.token_hex(16))"`.

   ```bash
   export FLOOR_TOKEN=...  JIRA_TOKEN=...  DOORBELL_KEY=...
   ```

   In PowerShell: `$env:FLOOR_TOKEN = '...'`, and so on.

3. Create everything:

   ```bash
   az group create -n <group> -l <region>
   az deployment group create -g <group> -n teamfloor -p infra/main.bicepparam
   ```

4. Deploy the reader, then the pages. The second prints the link.

   ```bash
   python3 infra/deploy.py app -g <group>
   python3 infra/deploy.py pages -g <group>
   ```

Run step 3 again to change a setting. `FLOOR_TOKEN` is needed every time; leave `JIRA_TOKEN` and
`DOORBELL_KEY` unset to keep the ones in Key Vault. Run step 4 again after a change to the code or the
pages.

## Factory heartbeats

A factory that sends heartbeats shows on the floor as stopped or offline when it stops running, instead
of as a set of stuck jobs ([#6](https://github.com/sgvirtzman-ux/opal-team-floor/issues/6)). Each factory
has a key of its own, so one can be taken away without touching the others. To issue one:

```bash
python3 infra/deploy.py key -g <group> <factory>
```

`<factory>` is the factory's name as its jobs give it (quote it if it has a space). The command prints
the key once, and the address heartbeats go to. Give both to the factory's owner, somewhere private:
the factory sends the key in an `x-api-key` header. Running it again for the same factory replaces the
key. To take one away:

```bash
python3 infra/deploy.py key -g <group> <factory> --revoke
```

Either takes effect within two minutes, with no restart. Each key is a Key Vault secret named
`factory-key-<the name in hex>`, tagged with the factory's name; disabling one in the portal revokes it
just the same. The command needs the rights the deployment needed, and nothing in Key Vault's own roles.

A factory with no key simply has no heartbeat: its jobs show as before, never dimmed.

## For the Jira admin

1. **The "Factory stage" field,** as Opal's INSTALL.md describes under `team_dashboard`.
2. **A read-only service account** with Browse Projects on the factory projects, and an API token for it.
3. **An Automation rule,** once the reader is up: when *Factory stage* changes, send a web request. `POST`
   to the `doorbellUrl` the deployment printed, with the header `x-api-key: <the doorbell key>` and an
   empty body. Mark the header hidden. Without the rule the floor still works, up to a minute behind.

## Rotating the link

Set `FLOOR_TOKEN` to a new value, then:

```bash
az deployment group create -g <group> -n teamfloor -p infra/main.bicepparam
python3 infra/deploy.py pages -g <group> --remove-old
```

The first moves the reader to the new path. The second uploads the pages there, then **deletes everything
in the site that isn't under the new path**, except `robots.txt`. Share the new link; the old one is a 404.

If the reader was still finishing a write when it moved, one `snapshot.json` can land on the old path
afterwards. `pages` says so when it finds one: run it again with `--remove-old`.

## Rough cost

About a dollar or two a month, as an estimate from list prices and not a quote: storage is a write or two
a minute plus a read every 10 seconds per screen, Key Vault is a read every two minutes while factories
are sending heartbeats (a few cents a month), and the logs stay
inside Application Insights' free allowance. The reader adds no compute charge, since the plan is already
paid for, but it does use some of the plan's memory and CPU.

## When it doesn't work

- **The reader doesn't start.** `az webapp log tail -g <group> -n <readerApp>`. A bad setting is named
  there. "A Key Vault reference that App Service couldn't resolve" means the secret is missing or the role
  hasn't taken effect yet: wait a few minutes and run `deploy.py app` again, which has them read afresh.
- **`pages` is refused by storage.** Set `uploaderObjectId`, run step 3 again, and give the role a few
  minutes.
- **The floor says "The team reader has stopped".** The reader is down or can't write; see
  [reader/README.md](../reader/README.md#debugging).
- **A factory's heartbeat gets a 401.** The key isn't that factory's: it was mistyped, replaced or revoked,
  or the name in the heartbeat isn't the name the key was issued for, letter for letter. A key issued less
  than two minutes ago may not count yet.
- **A factory's heartbeat gets a 503,** and the reader's log says `Factory keys not read`. The reader can't
  read the vault: the log names the status. A role assigned minutes ago may not have taken effect yet.
- **A policy refuses the deployment.** Some organizations require private endpoints, purge protection or
  tags. `tags` is a parameter; the others need a change here.
