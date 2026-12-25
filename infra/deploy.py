#!/usr/bin/env python3
"""Deploy the team floor onto what infra/main.bicep created.

  infra/deploy.py pages -g <resource group>   turn on the static website and upload web/ under the secret path
  infra/deploy.py app   -g <resource group>   build the C# reader and deploy it
  infra/deploy.py key   -g <resource group> <factory>   issue that factory's heartbeat key (--revoke takes it away)

All read the deployment's outputs (named `teamfloor` unless -n says otherwise), use your own `az login`, and
need no storage key. `pages` takes the secret path from the FLOOR_TOKEN environment variable. With
--remove-old it then deletes everything in the site that isn't under that path: the end of rotating the link.

Standard library only; needs `az`, and `dotnet` for `app`. Works on Windows, macOS and Linux.
"""
import argparse, json, os, re, secrets, shutil, subprocess, sys, time, urllib.request, zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
WEB, OUT = REPO / "web", REPO / "infra" / "out"
PROJECT = REPO / "reader" / "src" / "NNA.Engineering.TeamFloor.Api"

# In upload order: the page last, so it never loads before what it needs. A type is spelled out, because
# az guesses it from the OS, and Windows can say text/plain for a script.
TYPES = [
    (".ico", "image/x-icon"), (".svg", "image/svg+xml"), (".woff2", "font/woff2"), (".txt", "text/plain; charset=utf-8"),
    (".js", "text/javascript; charset=utf-8"), (".html", "text/html; charset=utf-8"),
]
LOCAL_ONLY = {"snapshot.json"}  # a local run's snapshot: the reader writes the real one


def die(message):
    sys.exit(f"deploy: {message}")


def run(tool, *args, capture=False):
    # The full path: on Windows az is az.cmd, which subprocess doesn't find by its bare name.
    exe = shutil.which(tool) or die(f"{tool} isn't on PATH")
    r = subprocess.run([exe, *args], stdout=subprocess.PIPE if capture else None, text=True, encoding="utf-8")
    if r.returncode:
        die(f"`{tool} {' '.join(args[:3])} …` failed (exit {r.returncode}); its own message is above")
    return r.stdout


def az(*args):
    return run("az", *args, "--only-show-errors", "-o", "none")


def az_json(*args):
    return json.loads(run("az", *args, "--only-show-errors", "-o", "json", capture=True) or "null")


def outputs(a):
    found = az_json("deployment", "group", "show", "-g", a.resource_group, "-n", a.name, "--query", "properties.outputs")
    if not found:
        die(f"deployment {a.name} has no outputs: did it succeed?")
    return {k: v["value"] for k, v in found.items()}


# ---- pages ---------------------------------------------------------------------


def web_files():
    files = [p for p in WEB.rglob("*") if p.is_file() and p.relative_to(WEB).as_posix() not in LOCAL_ONLY]
    known = {ext for ext, _ in TYPES}
    odd = sorted(p.relative_to(REPO).as_posix() for p in files if p.suffix not in known)
    if odd:
        die(f"no content type for {', '.join(odd)}: add it to TYPES, or take it out of web/")
    return files


def old_paths(names, token):
    """(folders, files) in the site that aren't this link's: everything but <token>/… and robots.txt."""
    others = [n for n in names if n != "robots.txt" and not n.startswith(f"{token}/")]
    return sorted({n.split("/")[0] for n in others if "/" in n}), sorted(n for n in others if "/" not in n)


def pages(a):
    token = os.environ.get("FLOOR_TOKEN", "")
    if not re.fullmatch(r"[A-Za-z0-9]{24,64}", token):
        die("set FLOOR_TOKEN to the secret path the deployment used: 24 to 64 letters and digits")
    files = web_files()
    out = outputs(a)
    where = ["--account-name", out["storageAccount"], "--auth-mode", "login"]
    print("Turning on the static website")
    az("storage", "blob", "service-properties", "update", *where, "--static-website", "true")
    print("Uploading robots.txt")
    az("storage", "blob", "upload", *where, "-c", "$web", "-n", "robots.txt", "-f", str(REPO / "infra" / "robots.txt"),
       "--content-type", "text/plain; charset=utf-8", "--overwrite", "true")
    for ext, kind in TYPES:
        n = sum(p.suffix == ext for p in files)
        if n:
            print(f"Uploading {n} {ext}")
            az("storage", "blob", "upload-batch", *where, "-d", "$web", "--destination-path", token, "-s", str(WEB),
               "--pattern", f"*{ext}", "--content-type", kind, "--content-cache-control", "no-cache", "--overwrite", "true")
    names = az_json("storage", "blob", "list", *where, "-c", "$web", "--num-results", "*", "--query", "[].name") or []
    folders, loose = old_paths(names, token)
    if folders or loose:
        if a.remove_old:
            for folder in folders:
                print("Deleting an old path")
                az("storage", "blob", "delete-batch", *where, "-s", "$web", "--pattern", f"{folder}/*")
            for name in loose:
                print(f"Deleting {name}")
                az("storage", "blob", "delete", *where, "-c", "$web", "-n", name)
        else:
            print(f"The site also holds {len(folders)} other path(s) and {len(loose)} loose file(s); --remove-old deletes them.")
    print(f"\nThe floor: {out['siteUrl']}{token}/floor.html\nAnyone with that link can see it.")


# ---- app -----------------------------------------------------------------------


def references(app_id):
    """{setting: status} of the app's Key Vault references, or None if the answer isn't in a shape known here."""
    got = az_json("rest", "--method", "get", "--url", f"{app_id}/config/configreferences/appsettings?api-version=2022-03-01")
    try:
        return {v["name"]: v["properties"]["status"] for v in got["value"]}
    except (KeyError, TypeError):
        return None


def resolve_references(app_id, tries=12, wait=10):
    """Have App Service read the secrets again, and wait until it has: a new role takes minutes to count."""
    for n in range(tries):
        az("rest", "--method", "post", "--url", f"{app_id}/config/configreferences/appsettings/refresh?api-version=2022-03-01")
        found = references(app_id)
        if found is None:
            print("Couldn't tell whether the Key Vault references resolved; see the app's Environment variables page")
            return
        bad = {k: s for k, s in found.items() if s != "Resolved"}
        if found and not bad:
            print("The Key Vault references resolve")
            return
        if n < tries - 1:
            time.sleep(wait)
    die(f"Key Vault references that don't resolve: {bad or 'none found'}. Is each secret in the vault, and may the app read it?")


def zip_folder(folder, target):
    with zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as z:
        for p in sorted(folder.rglob("*")):
            if p.is_file():
                z.write(p, p.relative_to(folder).as_posix())


def healthy(url, tries=18, wait=10):
    for n in range(tries):
        try:
            with urllib.request.urlopen(url, timeout=20) as r:
                if r.status == 200:
                    return True
        except OSError:
            pass
        if n < tries - 1:
            time.sleep(wait)
    return False


def app(a):
    out = outputs(a)
    build, package = OUT / "app", OUT / "reader.zip"
    shutil.rmtree(build, ignore_errors=True)
    run("dotnet", "publish", str(PROJECT), "-c", "Release", "-o", str(build))
    zip_folder(build, package)
    app_id = az_json("webapp", "show", "-g", a.resource_group, "-n", out["readerApp"], "--query", "id")
    resolve_references(app_id)
    print("Deploying the reader")
    az("webapp", "deploy", "-g", a.resource_group, "-n", out["readerApp"], "--src-path", str(package), "--type", "zip")
    url = out["doorbellUrl"].rsplit("/", 1)[0] + "/health"
    if not healthy(url):
        die(f"the reader was deployed, but {url} doesn't answer 200: its log stream says why (infra/README.md)")
    print(f"The reader is up. Jira Automation rings {out['doorbellUrl']}")


# ---- key -----------------------------------------------------------------------

FACTORY_NAME = r"[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}"  # FactoryName.cs, in the reader


def secret_name(factory):
    """Where the reader looks for a factory's key (KeyVaultFactoryKeySource.cs): a secret's name takes only
    letters, digits and dashes and ignores case, so the factory's name goes in as hex."""
    return "factory-key-" + factory.encode("utf-8").hex()


def key(a):
    if not re.fullmatch(FACTORY_NAME, a.factory):
        die("a factory's name is 1 to 40 letters, digits, spaces, dots, dashes and underscores, starting with a letter or digit")
    out = outputs(a)
    if "keyVault" not in out or "heartbeatUrl" not in out:
        die(f"deployment {a.name} is from before heartbeats: run `az deployment group create` again (infra/README.md), then this")
    # A revoked key is a disabled secret. It is overwritten too, so the old key is in no current version.
    value = secrets.token_urlsafe(32)
    settings = dict(FACTORY_KEY_VAULT=out["keyVault"], FACTORY_KEY_FACTORY=a.factory, FACTORY_KEY_SECRET=secret_name(a.factory),
                    FACTORY_KEY=value, FACTORY_KEY_ENABLED="false" if a.revoke else "true")
    os.environ.update(settings)  # factory-key.bicepparam reads them: the key is in no file and on no command line
    try:
        az("deployment", "group", "create", "-g", a.resource_group, "-n", f"{a.name}-factory-key", "-p", str(REPO / "infra" / "factory-key.bicepparam"))
    finally:
        for name in settings:
            os.environ.pop(name, None)
    if a.revoke:
        print(f"{a.factory}'s key is revoked. The reader turns it away within two minutes; the other factories aren't affected.")
        return
    print(f"{a.factory}'s heartbeat key, shown this once (issuing another replaces it):\n\n  {value}\n\n"
          f"Its factory sends heartbeats to {out['heartbeatUrl']}\nwith that key in an x-api-key header. The reader takes it within two minutes.")


def main(argv):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(required=True)
    for name, fn in (("pages", pages), ("app", app), ("key", key)):
        p = sub.add_parser(name)
        p.set_defaults(fn=fn)
        p.add_argument("-g", "--resource-group", required=True)
        p.add_argument("-n", "--name", default="teamfloor", help="the deployment's name (default: teamfloor)")
        if name == "pages":
            p.add_argument("--remove-old", action="store_true", help="then delete everything that isn't under FLOOR_TOKEN")
        if name == "key":
            p.add_argument("factory", help="the factory's name, as its jobs give it")
            p.add_argument("--revoke", action="store_true", help="take the factory's key away instead of issuing one")
    a = parser.parse_args(argv)
    a.fn(a)


if __name__ == "__main__":
    main(sys.argv[1:])
