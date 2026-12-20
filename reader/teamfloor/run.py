"""One rebuild: read Jira, build the snapshot, store it if it should be stored."""

import logging
from datetime import datetime, timezone

from . import snapshot as S
from .jira import JiraError

log = logging.getLogger("teamfloor")


def _iso(when):
    return when.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _age_s(stored, now):
    try:
        made = datetime.strptime(stored["generated_at"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
    except (KeyError, TypeError, ValueError):
        return None
    return (now - made).total_seconds()


def rebuild(config, jira, store, now=None):
    """Returns what happened: "written", "unchanged" or "error" (Jira failed; the last snapshot stands).

    An unchanged snapshot is written again only once the stored one is older
    than config.heartbeat_s, so the floor can tell a quiet team from a dead
    reader by the snapshot's age.
    """
    now = now or datetime.now(timezone.utc)
    stored = S.decode(store.get() or b"")
    try:
        fresh = S.build(jira.search(), config.jira_site, _iso(now))
    except JiraError as e:
        # The last good snapshot stays up, marked with what went wrong and when.
        log.warning("%s; keeping the last snapshot", e)
        fresh = dict(stored or S.empty(_iso(now)))
        fresh["generated_at"] = _iso(now)
        prior = (stored or {}).get("reader_error")
        since = prior.get("at") if isinstance(prior, dict) else None  # when the trouble began, not the latest try
        fresh["reader_error"] = {"at": since or _iso(now), "kind": e.kind}
        store.put(S.encode(fresh))
        return "error"
    age = _age_s(stored, now) if stored else None
    if S.same_content(stored, fresh) and age is not None and 0 <= age < config.heartbeat_s:
        return "unchanged"
    store.put(S.encode(fresh))
    log.info("snapshot written: %d jobs, %d factories, skipped %s", len(fresh["jobs"]), len(fresh["factories"]), fresh["skipped"])
    return "written"
