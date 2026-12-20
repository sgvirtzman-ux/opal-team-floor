"""The reader's settings, read from the environment (the Function's app settings)."""

import re
from dataclasses import dataclass

PROJECT_KEY = re.compile(r"^[A-Z][A-Z0-9_]{1,19}$")


class ConfigError(Exception):
    """A setting is missing or malformed. The message names it, never its value."""


@dataclass(frozen=True)
class Config:
    jira_site: str            # https://<name>.atlassian.net
    jira_email: str
    jira_token: str           # secret: never logged, never in an error
    projects: tuple           # Jira project keys the factories work in
    stage_field: str          # the "Factory stage" field as JQL names it: its name, or cf[12345]
    property_key: str = "opal.factory.job"
    done_hide_days: int = 7   # how long a finished job stays on the floor
    heartbeat_s: int = 50     # re-upload an unchanged snapshot once it is this old
    debounce_s: float = 5.0   # doorbells this close together make one rebuild
    blob_account_url: str = ""   # https://<account>.blob.core.windows.net
    blob_container: str = "$web"
    blob_prefix: str = ""        # the secret path the pages live under

    @property
    def blob_name(self):
        return f"{self.blob_prefix.strip('/')}/snapshot.json".lstrip("/")


def _int(env, name, default, low, high):
    raw = env.get(name, "")
    if raw == "":
        return default
    try:
        value = int(raw)
    except ValueError:
        raise ConfigError(f"{name} must be a whole number") from None
    if not low <= value <= high:
        raise ConfigError(f"{name} must be between {low} and {high}")
    return value


def load(env):
    """Build a Config from a mapping such as os.environ."""
    def need(name):
        value = (env.get(name) or "").strip()
        if not value:
            raise ConfigError(f"{name} is not set")
        return value

    site = need("JIRA_SITE").rstrip("/")
    if not re.match(r"^https://[A-Za-z0-9.-]+(:\d+)?$", site) and not re.match(r"^http://(127\.0\.0\.1|localhost)(:\d+)?$", site):
        raise ConfigError("JIRA_SITE must be an https:// address with no path")
    projects = tuple(p.strip() for p in need("JIRA_PROJECTS").split(",") if p.strip())
    bad = [p for p in projects if not PROJECT_KEY.match(p)]
    if bad or not projects:
        raise ConfigError("JIRA_PROJECTS must be Jira project keys, comma-separated (like PROJ,OPS)")
    stage_field = need("JIRA_STAGE_FIELD")
    if not re.match(r"^(cf\[\d+\]|[A-Za-z0-9 _.-]{1,80})$", stage_field):
        raise ConfigError("JIRA_STAGE_FIELD must be the field's name or cf[<id>]")
    property_key = (env.get("JIRA_PROPERTY_KEY") or "opal.factory.job").strip()
    if not re.match(r"^[A-Za-z0-9._-]{1,255}$", property_key):
        raise ConfigError("JIRA_PROPERTY_KEY has characters a property key can't have")
    try:
        debounce = float(env.get("DEBOUNCE_SECONDS") or 5)
    except ValueError:
        raise ConfigError("DEBOUNCE_SECONDS must be a number") from None
    if not 0 <= debounce <= 20:
        raise ConfigError("DEBOUNCE_SECONDS must be between 0 and 20")
    return Config(
        jira_site=site,
        jira_email=need("JIRA_EMAIL"),
        jira_token=need("JIRA_TOKEN"),
        projects=projects,
        stage_field=stage_field,
        property_key=property_key,
        done_hide_days=_int(env, "DONE_HIDE_DAYS", 7, 0, 365),
        heartbeat_s=_int(env, "HEARTBEAT_SECONDS", 50, 10, 3600),
        debounce_s=debounce,
        blob_account_url=(env.get("BLOB_ACCOUNT_URL") or "").strip().rstrip("/"),
        blob_container=(env.get("BLOB_CONTAINER") or "$web").strip(),
        blob_prefix=(env.get("BLOB_PREFIX") or "").strip(),
    )
