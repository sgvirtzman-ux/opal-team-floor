"""The reader as an Azure Function app (Python v2 model).

Two triggers, one job: rebuild the team snapshot from Jira.

- POST /api/doorbell  rung by a Jira Automation rule when a ticket's Factory
                      stage changes. Needs the function key. The body is ignored.
- a timer, each minute, which catches what the doorbell can't see (a property
                      that changed with no stage change, a dropped request) and
                      keeps the snapshot's age fresh, so the floor can tell a
                      quiet team from a dead reader.

The logic is in teamfloor/. Run with one instance (see infra/): the debounce
and the one-rebuild-at-a-time rule live in this process.
"""

import logging
import os

import azure.functions as func

from teamfloor.azure_store import BlobStore
from teamfloor.coalesce import Coalescer
from teamfloor.config import ConfigError, load
from teamfloor.jira import Jira
from teamfloor.run import rebuild
from teamfloor.store import StoreError

log = logging.getLogger("teamfloor")
app = func.FunctionApp(http_auth_level=func.AuthLevel.FUNCTION)

_coalescer = None


def _get_coalescer():
    """Built on first use, so a bad setting fails the call with a plain line, not the whole app's start."""
    global _coalescer
    if _coalescer is None:
        config = load(os.environ)
        jira, store = Jira(config), BlobStore(config)
        _coalescer = Coalescer(lambda: rebuild(config, jira, store), config.debounce_s)
    return _coalescer


async def _run(how):
    try:
        coalescer = _get_coalescer()
        return await (coalescer.ring() if how == "doorbell" else coalescer.tick())
    except (ConfigError, StoreError) as e:
        log.error("reader: %s", e)  # these messages name a setting or a failure kind, never a secret
        return "failed"


@app.route(route="doorbell", methods=["POST"])
async def doorbell(req: func.HttpRequest) -> func.HttpResponse:
    result = await _run("doorbell")
    status = {"coalesced": 202, "failed": 500, "error": 502}.get(result, 200)
    return func.HttpResponse(result + "\n", status_code=status, mimetype="text/plain")


@app.timer_trigger(schedule="0 * * * * *", arg_name="timer", run_on_startup=False, use_monitor=False)
async def tick(timer: func.TimerRequest) -> None:
    await _run("timer")
