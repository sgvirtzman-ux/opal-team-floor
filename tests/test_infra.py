"""The infrastructure (infra/): what the Bicep would create, and what deploy.py asks az to do.

The template checks compile infra/main.bicep with `bicep` (or $BICEP) and read the result; without it they are
skipped, and say so. deploy.py runs for real against a stand-in `az` and `dotnet` that only write down what they
were asked. Nothing here talks to Azure, so nothing here proves that Azure accepts any of it."""
import contextlib, importlib.util, io, json, os, re, shutil, subprocess, sys, tempfile
from pathlib import Path
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from support import BASE_ENV, REPO, Checks

check = Checks()
INFRA = REPO / "infra"
TOKEN = "a1" * 16

# ---- The template ---------------------------------------------------------------
bicep = os.environ.get("BICEP") or shutil.which("bicep")
if bicep:
    r = subprocess.run([bicep, "build", str(INFRA / "main.bicep"), "--stdout"], capture_output=True, text=True)
    check("main.bicep compiles with no warnings", r.returncode == 0 and not r.stderr.strip(), r.stderr[-1500:])
    env = dict(BASE_ENV, FLOOR_TOKEN=TOKEN)
    p = subprocess.run([bicep, "build-params", str(INFRA / "main.example.bicepparam"), "--stdout"], capture_output=True, text=True, env=env)
    check("the example parameters fit it", p.returncode == 0 and not p.stderr.strip(), p.stderr[-1500:])
    top = json.loads(r.stdout)
    listed = lambda t: list(t["resources"].values()) if isinstance(t["resources"], dict) else t["resources"]
    module = next(x for x in listed(top) if x["type"] == "Microsoft.Resources/deployments")
    inner = module["properties"]["template"]
    made = [x for x in listed(inner) if not x.get("existing")]
    of = lambda kind: [x for x in made if x["type"] == kind]
    check("it creates no App Service plan", not any("serverfarms" in x["type"] for x in made) and not any("serverfarms" in x["type"] and not x.get("existing") for x in listed(top)))
    given = module["properties"]["parameters"]
    check("the app's region and OS come from the plan", re.search(r"reference\('plan'.*\.location", given["location"]["value"]) and re.search(r"reference\('plan'\).*'reserved'", given["linux"]["value"])
      and [x["type"] for x in listed(top) if x.get("existing")] == ["Microsoft.Web/serverfarms"], given)
    storage = of("Microsoft.Storage/storageAccounts")[0]["properties"]
    check("storage takes no keys, no anonymous blob access, and HTTPS only",
          storage["allowSharedKeyAccess"] is False and storage["allowBlobPublicAccess"] is False and storage["supportsHttpsTrafficOnly"] is True)
    check("$web is private: it can't be listed", of("Microsoft.Storage/storageAccounts/blobServices/containers")[0]["properties"]["publicAccess"] == "None")
    site = of("Microsoft.Web/sites")[0]
    config = site["properties"]["siteConfig"]
    check("the reader is HTTPS only, always on, one instance, with its own identity",
          site["properties"]["httpsOnly"] is True and "'alwaysOn', true()" in config and "'numberOfWorkers', 1" in config and site["identity"] == {"type": "SystemAssigned"}, config)
    check("it runs .NET 10 on either OS", "DOTNETCORE|10.0" in config and "v10.0" in config and "'use32BitWorkerProcess', false()" in config, config)
    check("publishing passwords are off, for the code and for FTP",
          sorted(x["name"].split("'")[-2] for x in of("Microsoft.Web/sites/basicPublishingCredentialsPolicies")) == ["ftp", "scm"]
          and all(x["properties"]["allow"] is False for x in of("Microsoft.Web/sites/basicPublishingCredentialsPolicies")))
    settings = of("Microsoft.Web/sites/config")[0]["properties"]
    check("both secrets are Key Vault references, and nothing else comes from a secret but the path",
          all("@Microsoft.KeyVault(" in settings[k] for k in ("Jira__Token", "Doorbell__Key"))
          and {k for k, v in settings.items() if re.search(r"parameters\('(token|jiraToken|doorbellKey)'\)", v)} == {"Blob__Prefix"}, settings)
    check("no storage key or SAS in the settings", not re.search(r"(?i)listkeys|sharedaccess|accountkey", json.dumps(settings)))
    options = (REPO / "reader/src/NNA.Engineering.TeamFloor.Infrastructure/Options")
    known = "".join(f.read_text(encoding="utf-8") for f in [*options.glob("*.cs"), *(REPO / "reader/src/NNA.Engineering.TeamFloor.Application/Common/Options").glob("*.cs")])
    check("every reader setting it writes is one the reader has",
          all(re.search(rf"\b{k.split('__')[1]} {{ get;", known) for k in settings if "__" in k), [k for k in settings if "__" in k])
    grants = {k: x for k, x in inner["resources"].items() if x["type"] == "Microsoft.Authorization/roleAssignments"}
    role = lambda x: re.search(r"variables\('roles'\)\.(\w+)", x["properties"]["roleDefinitionId"]).group(1)
    place = lambda x: "$web" if "blobServices/containers" in x["scope"] else "vault" if x["scope"].startswith("[resourceId('Microsoft.KeyVault/vaults',") else x["scope"]
    whose = lambda x: "reader" if "reference('reader'" in x["properties"]["principalId"] else "uploader"
    check("the reader may write $web and read the vault's secrets, the uploader may write $web, and there is no other role: none on the storage account, none that writes a secret",
          sorted((whose(x), role(x), place(x)) for x in grants.values()) == [("reader", "blobDataContributor", "$web"), ("reader", "keyVaultSecretsUser", "vault"), ("uploader", "blobDataContributor", "$web")]
          and inner["variables"]["roles"]["keyVaultSecretsUser"] == "4633458b-17de-408a-b874-0445c86b69e6", [(k, x["scope"]) for k, x in grants.items()])
    check("the settings wait for both secrets and both roles", {"doorbellKeySecret", "jiraTokenSecret", "readerReadsVault", "readerWritesWeb"} <= set(of("Microsoft.Web/sites/config")[0]["dependsOn"]), of("Microsoft.Web/sites/config")[0]["dependsOn"])
    check("the reader is told which vault holds the factories' keys, and the deployment says where heartbeats go", "vaultUri" in settings["Factories__KeyVaultUrl"]
          and top["outputs"]["heartbeatUrl"]["value"] and top["outputs"]["keyVault"]["value"] and "/heartbeat" in inner["outputs"]["heartbeatUrl"]["value"], settings.get("Factories__KeyVaultUrl"))
    secure = {k for k, v in top["parameters"].items() if v["type"] == "securestring"}
    check("the path, the Jira token and the doorbell key are secure parameters, and no output shows one", secure == {"token", "jiraToken", "doorbellKey"}
          and not re.search(r"parameters\('(token|jiraToken|doorbellKey)'\)", json.dumps([top["outputs"], inner["outputs"]])), secure)
    k = subprocess.run([bicep, "build", str(INFRA / "factory-key.bicep"), "--stdout"], capture_output=True, text=True)
    check("factory-key.bicep compiles with no warnings", k.returncode == 0 and not k.stderr.strip(), k.stderr[-1500:])
    key_env = dict(BASE_ENV, FACTORY_KEY_VAULT="vault", FACTORY_KEY_FACTORY="alex", FACTORY_KEY_SECRET="factory-key-616c6578", FACTORY_KEY="k" * 43, FACTORY_KEY_ENABLED="false")
    kp = subprocess.run([bicep, "build-params", str(INFRA / "factory-key.bicepparam"), "--stdout"], capture_output=True, text=True, env=key_env)
    sent = json.loads(json.loads(kp.stdout)["parametersJson"])["parameters"] if kp.returncode == 0 else {}
    check("its parameters come from the environment, the key and the off switch too", not kp.stderr.strip() and {n: v["value"] for n, v in sent.items()}
          == {"vaultName": "vault", "factory": "alex", "secretName": "factory-key-616c6578", "key": "k" * 43, "enabled": False}, kp.stderr[-1500:] or sent)
    one = json.loads(k.stdout)
    made_key = listed(one)
    check("it writes one secret and nothing else, and the key is a secure parameter that no output shows",
          [x["type"] for x in made_key if not x.get("existing")] == ["Microsoft.KeyVault/vaults/secrets"] and {n for n, v in one["parameters"].items() if v["type"] == "securestring"} == {"key"} and not one.get("outputs"))
else:
    print("SKIP the template checks: no bicep on PATH")

# ---- deploy.py, against a stand-in az --------------------------------------------
spec = importlib.util.spec_from_file_location("deploy", INFRA / "deploy.py")
deploy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(deploy)

FAKE = r"""
import json, os, sys
a = sys.argv[1:]
with open(os.environ["FAKE_LOG"], "a") as f: f.write(json.dumps(a) + "\n")
has = lambda *w: a[:len(w)] == list(w)
if has("deployment", "group", "show"): print(json.dumps({k: {"value": v} for k, v in dict(storageAccount="acct", siteUrl="https://acct.z1.web.core.windows.net/", readerApp="app", doorbellUrl="https://app.example/doorbell", **({} if os.environ.get("FAKE_OLD") else dict(heartbeatUrl="https://app.example/heartbeat", keyVault="vault"))).items()}))
elif has("deployment", "group", "create"):
    with open(os.environ["FAKE_LOG"] + ".env", "w") as f: json.dump({k: v for k, v in os.environ.items() if k.startswith("FACTORY_KEY")}, f)
elif has("storage", "blob", "list"): print(os.environ.get("FAKE_BLOBS", "[]"))
elif has("webapp", "show"): print('"/subscriptions/s/app"')
elif has("rest", "--method", "get"): print(json.dumps({"value": [{"name": "Jira__Token", "properties": {"status": os.environ.get("FAKE_STATUS", "Resolved")}}]}))
elif has("publish"):
    out = a[a.index("-o") + 1]; os.makedirs(out + "/sub"); open(out + "/web.config", "w").write("x"); open(out + "/sub/a.dll", "w").write("x")
"""

with tempfile.TemporaryDirectory() as tmp:
    tmp = Path(tmp)
    (tmp / "fake.py").write_text(FAKE)
    log = tmp / "log"
    real_run, real_which = deploy.subprocess.run, deploy.shutil.which

    class Shim:
        """subprocess, with every tool replaced by the stand-in."""
        PIPE = subprocess.PIPE
        @staticmethod
        def run(cmd, **kw):
            # As the real one would: the stand-in sees what deploy.py put in the environment for it.
            passed = {k: v for k, v in os.environ.items() if k.startswith("FACTORY_KEY")}
            return real_run([sys.executable, str(tmp / "fake.py"), *cmd[1:]], env=dict(BASE_ENV, FAKE_LOG=str(log), **passed, **extra), **kw)

    class Which:
        which = staticmethod(lambda tool: tool)
        rmtree = staticmethod(shutil.rmtree)

    deploy.subprocess, deploy.shutil, deploy.OUT = Shim, Which, tmp / "out"
    extra = {}
    said = io.StringIO()  # what the last run printed

    def go(*argv, token=TOKEN, **env):
        """(exit message or None, the calls made)"""
        extra.clear(); extra.update(env)
        log.write_text("")
        os.environ["FLOOR_TOKEN"] = token
        said.seek(0); said.truncate()
        try:
            with contextlib.redirect_stdout(said): deploy.main(list(argv))
            end = None
        except SystemExit as e:
            end = str(e)
        return end, [json.loads(l) for l in log.read_text().splitlines()]

    arg = lambda call, name: call[call.index(name) + 1]
    end, calls = go("pages", "-g", "rg")
    batches = [c for c in calls if c[:3] == ["storage", "blob", "upload-batch"]]
    check("pages: turns the static website on, then uploads", end is None and calls[1][:4] == ["storage", "blob", "service-properties", "update"], (end, calls[:2]))
    check("pages: signs in as you for every storage call, with no key", all(arg(c, "--auth-mode") == "login" and not any("key" in x or "sas" in x for x in c) for c in calls if c[0] == "storage"))
    check("pages: everything goes under the secret path, revalidated on each load", batches and all(arg(c, "--destination-path") == TOKEN and arg(c, "--content-cache-control") == "no-cache" for c in batches))
    check("pages: scripts are JavaScript whatever the OS thinks, and the page goes last",
          {arg(c, "--pattern"): arg(c, "--content-type") for c in batches}["*.js"].startswith("text/javascript") and arg(batches[-1], "--pattern") == "*.html")
    sent = {p for p in (REPO / "web").rglob("*") if p.is_file() and any(p.match(arg(c, "--pattern")) for c in batches)}
    check("pages: every file in web/ is sent but a local snapshot", {p.name for p in (REPO / "web").rglob("*") if p.is_file() and p not in sent} <= {"snapshot.json"})
    check("pages: only robots.txt goes to the site's root", [arg(c, "-n") for c in calls if c[:3] == ["storage", "blob", "upload"]] == ["robots.txt"])
    check("robots.txt turns every crawler away", (INFRA / "robots.txt").read_text() == "User-agent: *\nDisallow: /\n")

    blobs = json.dumps(["robots.txt", f"{TOKEN}/floor.html", f"{TOKEN}/snapshot.json", "old1/floor.html", "old1/floor/x.js", "stray.html"])
    removed = lambda calls: [arg(c, "--pattern") if "--pattern" in c else arg(c, "-n") for c in calls if c[2] in ("delete", "delete-batch")]
    check("pages: an old path is left alone unless asked", removed(go("pages", "-g", "rg", FAKE_BLOBS=blobs)[1]) == [])
    check("pages --remove-old: deletes every other path, and never this one or robots.txt", removed(go("pages", "-g", "rg", "--remove-old", FAKE_BLOBS=blobs)[1]) == ["old1/*", "stray.html"])
    for bad in ("", "short", "../" + TOKEN, TOKEN + "/x"):
        end, calls = go("pages", "-g", "rg", token=bad)
        check(f"pages: refuses {bad or 'no'} path before touching Azure", "FLOOR_TOKEN" in (end or "") and not calls, (end, calls))

    deploy.healthy = lambda url, **k: url == "https://app.example/health"
    end, calls = go("app", "-g", "rg")
    order = [c[0] + " " + c[1] for c in calls]
    names = deploy.zipfile.ZipFile(tmp / "out" / "reader.zip").namelist()
    check("app: builds, has the secrets resolved, then deploys the zip", end is None and order.index("rest --method") < order.index("webapp deploy") and arg(calls[-1], "--type") == "zip", (end, order))
    check("app: the zip has the app at its root, with forward slashes", sorted(names) == ["sub/a.dll", "web.config"], names)
    deploy.time = type("T", (), {"sleep": staticmethod(lambda s: None)})
    end, calls = go("app", "-g", "rg", FAKE_STATUS="AccessToKeyVaultDenied")
    check("app: a secret that won't resolve stops it before the deploy, and says which", "Jira__Token" in (end or "") and not any(c[:2] == ["webapp", "deploy"] for c in calls), end)
    deploy.healthy = lambda url, **k: False
    check("app: a reader that doesn't come up is a failure", "/health" in (go("app", "-g", "rg")[0] or ""))

    # ---- key: one factory's heartbeat key (#6)
    env_seen = lambda: json.loads(Path(str(log) + ".env").read_text())
    end, calls = go("key", "-g", "rg", "alex")
    issued = re.search(r"^  (\S{40,})$", said.getvalue(), re.M)
    create = [c for c in calls if c[:3] == ["deployment", "group", "create"]]
    check("key: writes one secret, by a deployment of its own that isn't the main one's name", end is None and len(create) == 1 and arg(create[0], "-n") == "teamfloor-factory-key"
          and arg(create[0], "-p").endswith("factory-key.bicepparam") and not any(c[0] in ("keyvault", "storage", "webapp") for c in calls), (end, calls))
    seen = env_seen()
    check("key: the secret is where the reader looks, in the deployment's vault, switched on", (seen["FACTORY_KEY_VAULT"], seen["FACTORY_KEY_SECRET"], seen["FACTORY_KEY_FACTORY"], seen["FACTORY_KEY_ENABLED"])
          == ("vault", "factory-key-" + b"alex".hex(), "alex", "true"), seen)
    check("key: shows the key once with where heartbeats go, and it is on no command line", issued and issued.group(1) == seen["FACTORY_KEY"] and "https://app.example/heartbeat" in said.getvalue()
          and not any(seen["FACTORY_KEY"] in x for c in calls for x in c), said.getvalue())
    check("key: nothing of it stays in this process's environment", not any(k.startswith("FACTORY_KEY") for k in os.environ))
    first = seen["FACTORY_KEY"]
    go("key", "-g", "rg", "alex")
    check("key: each one issued is new, and long", env_seen()["FACTORY_KEY"] != first and len(first) >= 40)
    end, calls = go("key", "-g", "rg", "Team A.1", "--revoke")
    seen = env_seen()
    check("key --revoke: switches that factory's secret off, overwrites the key, and shows none", end is None and seen["FACTORY_KEY_ENABLED"] == "false" and seen["FACTORY_KEY_SECRET"] == "factory-key-" + b"Team A.1".hex()
          and seen["FACTORY_KEY"] not in said.getvalue() and seen["FACTORY_KEY"] != first and "revoked" in said.getvalue(), said.getvalue())
    cs = (REPO / "reader/src/NNA.Engineering.TeamFloor.Infrastructure/Factories/KeyVaultFactoryKeySource.cs").read_text(encoding="utf-8")
    name_cs = (REPO / "reader/src/NNA.Engineering.TeamFloor.Application/Factories/FactoryName.cs").read_text(encoding="utf-8")
    check("key: the secret's name and the factory's name are spelled as the reader spells them", 'Prefix = "factory-key-"' in cs and "ToHexStringLower" in cs
          and '@"^' + deploy.FACTORY_NAME + '\\z"' in name_cs, deploy.FACTORY_NAME)
    for bad in ("", "../alex", "al/ex", "x" * 41, " alex"):
        end, calls = go("key", "-g", "rg", bad)
        check(f"key: refuses {bad!r} as a factory's name before touching Azure", "factory's name" in (end or "") and not calls, (end, calls))
    end, calls = go("key", "-g", "rg", "alex", FAKE_OLD="1")
    check("key: a deployment from before heartbeats is told to deploy again, and nothing is written", "az deployment group create" in (end or "") and not any(c[:3] == ["deployment", "group", "create"] for c in calls), end)

docs = (INFRA / "README.md").read_text(encoding="utf-8")
check("README: issuing and revoking a factory's key", "deploy.py key" in docs and "--revoke" in docs and "x-api-key" in docs)
check("README: the deploy command, both scripts, the Jira admin's list, rotating the link and the cost",
      all(x in docs for x in ("az deployment group create", "deploy.py pages", "deploy.py app", "For the Jira admin", "Rotating the link", "--remove-old", "cost")))
ignored = subprocess.run(["git", "-C", str(REPO), "check-ignore", "infra/main.bicepparam", "infra/out/x", "infra/main.example.bicepparam", "infra/factory-key.bicepparam"], capture_output=True, text=True).stdout.split()
check("the real parameters and the build are git-ignored; the example and the factory key's parameters (which hold no value) aren't", ignored == ["infra/main.bicepparam", "infra/out/x"], ignored)
check.finish()
