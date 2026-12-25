"""Turn Jira tickets into the team snapshot (format 1; the epic's §5).

This file is the allowlist: the only things that reach a screen are a ticket's
key, summary, status and link, and the fields of the factory's property named
in JOB_FIELDS below, each checked for its type and shape. Anything else in a
property is dropped, never passed through.
"""

import json
import re

FORMAT = 1                    # the snapshot this reader writes
KNOWN_PROPERTY_FORMATS = {1}  # the opal property formats this reader understands

_NAME = re.compile(r"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,39}$")       # a factory's name
_JOB = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,119}$")        # a job id
_STAGE = re.compile(r"^[a-z][a-z-]{0,39}$")
_WORD = re.compile(r"^[A-Za-z][A-Za-z-]{0,29}$")                # a verdict, a reviewer, a cause, a surface
_TIME = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d{1,6})?(Z|[+-]\d{2}:\d{2})$")
_KEY = re.compile(r"^[A-Z][A-Z0-9_]{1,19}-\d{1,9}$")
_URL = re.compile(r"^https://[^\s<>\"'`\\]{1,500}$")


def _text(value, pattern):
    return value if isinstance(value, str) and pattern.match(value) else None


def _count(value, high=1000):
    return value if isinstance(value, int) and not isinstance(value, bool) and 0 <= value <= high else None


def _number(value, high):
    ok = isinstance(value, (int, float)) and not isinstance(value, bool) and 0 <= value <= high
    return value if ok else None


def _choice(*allowed):
    return lambda value: value if isinstance(value, str) and value in allowed else None


def _words(value):
    if not isinstance(value, list):
        return []
    return [w for w in value[:20] if _text(w, _WORD)]


def _reviews(value):
    if not isinstance(value, dict):
        return {}
    return {k: v for k, v in list(value.items())[:20] if _text(k, _WORD) and _text(v, _WORD)}


# field -> how to read it. A value of the wrong type or shape becomes None (or empty).
JOB_FIELDS = {
    "format": lambda v: v if v in KNOWN_PROPERTY_FORMATS else None,
    "factory": lambda v: _text(v, _NAME),
    "updated": lambda v: _text(v, _TIME),
    "job": lambda v: _text(v, _JOB),
    "repo": lambda v: _text(v, _JOB),
    "kind": _choice("code", "files", "both"),
    "stage": lambda v: _text(v, _STAGE),
    "round": _count,
    "round_limit": _count,
    "risk": _choice("low", "medium", "high"),
    "surfaces": _words,
    "gate": _choice("PASS", "FAIL"),
    "reviews": _reviews,
    "cause": lambda v: _text(v, _WORD),
    "cost_usd": lambda v: _number(v, 1_000_000),
    "tokens": lambda v: _number(v, 10 ** 13),
    "started": lambda v: _text(v, _TIME),
    "ended": lambda v: _text(v, _TIME),
    "pr_url": lambda v: _text(v, _URL),
}
REQUIRED = ("factory", "job", "stage")


def _clean_summary(value):
    if not isinstance(value, str):
        return ""
    return " ".join(value.split())[:300]


def build(issues, site, now_iso):
    """The team snapshot for these tickets (as Jira.search returns them)."""
    jobs, factories = [], {}
    skipped = {"unknown_format": 0, "no_property": 0, "invalid": 0}
    for issue in issues:
        key = _text(issue.get("key"), _KEY)
        prop = issue.get("property")
        if not isinstance(prop, dict):
            skipped["no_property"] += 1
            continue
        if prop.get("format") not in KNOWN_PROPERTY_FORMATS or isinstance(prop.get("format"), bool):
            skipped["unknown_format"] += 1
            continue
        job = {field: read(prop.get(field)) for field, read in JOB_FIELDS.items()}
        if key is None or any(job[f] is None for f in REQUIRED):
            skipped["invalid"] += 1
            continue
        factories.setdefault(job["factory"], {"last_seen": None, "online": None, "color": None, "stopped": False})
        status = issue.get("status")
        jobs.append({
            "factory": job["factory"], "key": key, "summary": _clean_summary(issue.get("summary")),
            "url": f"{site}/browse/{key}", "status": status[:60] if isinstance(status, str) else None, "job": job,
        })
    jobs.sort(key=lambda j: (j["factory"], j["key"]))
    return {
        "format": FORMAT, "generated_at": now_iso, "reader_error": None,
        "factories": dict(sorted(factories.items())), "jobs": jobs, "skipped": skipped,
    }


def empty(now_iso):
    return build([], "", now_iso)


def encode(snapshot):
    return (json.dumps(snapshot, ensure_ascii=False, separators=(",", ":"), sort_keys=True) + "\n").encode("utf-8")


def decode(data):
    """A stored snapshot, or None when it isn't one this reader wrote."""
    try:
        snapshot = json.loads(data.decode("utf-8"))
    except (ValueError, AttributeError):
        return None
    return snapshot if isinstance(snapshot, dict) and snapshot.get("format") == FORMAT else None


def same_content(a, b):
    """True when two snapshots differ in nothing but when they were made."""
    strip = lambda s: {k: v for k, v in s.items() if k != "generated_at"}
    return a is not None and b is not None and strip(a) == strip(b)
