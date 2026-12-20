"""A read-only Jira Cloud client: one JQL search, with one issue property.

It asks for two fields (summary, status) and one entity property, and it reads
nothing else from what comes back. Errors carry a kind and an HTTP status,
never the token, the request or the response body.
"""

import base64
import json
import time
import urllib.error
import urllib.request

PAGE = 100
MAX_PAGES = 50          # 5,000 tickets: far more than a team's factories have open
MAX_RETRIES = 3
MAX_WAIT_S = 30


class JiraError(Exception):
    """Jira could not be read. `kind` is safe to show: it holds no secret and no ticket text."""

    def __init__(self, kind, status=None):
        super().__init__(f"jira: {kind}" + (f" (HTTP {status})" if status else ""))
        self.kind = kind
        self.status = status


def jql(config):
    """Every ticket a factory has reported on, less the ones finished long ago."""
    field = config.stage_field if config.stage_field.startswith("cf[") else '"' + config.stage_field.replace('"', '\\"') + '"'
    projects = ", ".join(config.projects)  # validated as bare project keys in config.load
    return (f"project in ({projects}) AND {field} is not EMPTY "
            f"AND (statusCategory != Done OR updated >= -{config.done_hide_days}d) ORDER BY key ASC")


class Jira:
    def __init__(self, config, opener=None, sleep=time.sleep):
        self.config = config
        self._open = (opener or urllib.request.build_opener()).open
        self._sleep = sleep
        raw = f"{config.jira_email}:{config.jira_token}".encode("utf-8")
        self._auth = "Basic " + base64.b64encode(raw).decode("ascii")

    def _post(self, path, body):
        req = urllib.request.Request(
            self.config.jira_site + path, data=json.dumps(body).encode("utf-8"), method="POST",
            headers={"Authorization": self._auth, "Content-Type": "application/json", "Accept": "application/json"})
        for attempt in range(MAX_RETRIES + 1):
            try:
                with self._open(req, timeout=30) as res:
                    return json.loads(res.read().decode("utf-8"))
            except urllib.error.HTTPError as e:
                e.close()
                if e.code in (429, 502, 503, 504) and attempt < MAX_RETRIES:
                    self._sleep(self._wait(e, attempt))
                    continue
                kind = {401: "not signed in (check the service account's token)", 403: "not allowed to read these projects",
                        400: "Jira rejected the search (check JIRA_PROJECTS and JIRA_STAGE_FIELD)",
                        429: "rate limited"}.get(e.code, "Jira answered with an error")
                raise JiraError(kind, e.code) from None
            except (urllib.error.URLError, TimeoutError, OSError):
                if attempt < MAX_RETRIES:
                    self._sleep(min(2 ** attempt, MAX_WAIT_S))
                    continue
                raise JiraError("Jira could not be reached") from None
            except ValueError:
                raise JiraError("Jira's answer was not JSON") from None

    @staticmethod
    def _wait(error, attempt):
        try:
            return max(0.0, min(float(error.headers.get("Retry-After", "")), MAX_WAIT_S))
        except (TypeError, ValueError):
            return min(2 ** attempt, MAX_WAIT_S)

    def search(self):
        """Every matching ticket as {key, summary, status, property}. Reads nothing else."""
        out, token = [], None
        for _ in range(MAX_PAGES):
            body = {"jql": jql(self.config), "maxResults": PAGE, "fields": ["summary", "status"],
                    "properties": [self.config.property_key]}
            if token:
                body["nextPageToken"] = token
            page = self._post("/rest/api/3/search/jql", body)
            if not isinstance(page, dict) or not isinstance(page.get("issues", []), list):
                raise JiraError("Jira's answer had an unexpected shape")
            for issue in page.get("issues", []):
                if not isinstance(issue, dict):
                    continue
                fields = issue.get("fields") if isinstance(issue.get("fields"), dict) else {}
                status = fields.get("status") if isinstance(fields.get("status"), dict) else {}
                props = issue.get("properties") if isinstance(issue.get("properties"), dict) else {}
                out.append({"key": issue.get("key"), "summary": fields.get("summary"), "status": status.get("name"),
                            "property": props.get(self.config.property_key)})
            token = page.get("nextPageToken")
            if not token or page.get("isLast") is True:
                return out
        raise JiraError("the search matched more tickets than the reader will read")
