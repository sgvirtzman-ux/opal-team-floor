"""A stand-in for Jira Cloud's JQL search, for the reader's tests.

It serves POST /rest/api/3/search/jql from a list of issues, a page at a time,
and records every request. `fail` is a queue of (status, headers) answers to
give before it behaves again. Every issue it returns also carries a description
and comments the reader never asked for, so a test can prove they go nowhere.
"""

import base64
import json
import threading
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

SENTINEL = "SENTINEL-TICKET-TEXT"


class FakeJira:
    def __init__(self, email="reader@example.com", token="tok"):
        self.issues = []
        self.requests = []     # every search body received
        self.fail = []         # [(status, {header: value})], used up one per request
        self.page_size = 100
        self._auth = "Basic " + base64.b64encode(f"{email}:{token}".encode()).decode()
        fake = self

        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *a):
                pass

            def _send(self, status, body, headers=None):
                data = json.dumps(body).encode()
                self.send_response(status)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(data)))
                for k, v in (headers or {}).items():
                    self.send_header(k, v)
                self.end_headers()
                self.wfile.write(data)

            def do_POST(self):
                body = json.loads(self.rfile.read(int(self.headers.get("Content-Length", 0))) or b"{}")
                if self.path != "/rest/api/3/search/jql":
                    return self._send(404, {"errorMessages": ["no such path"]})
                fake.requests.append(body)
                if fake.fail:
                    status, headers = fake.fail.pop(0)
                    return self._send(status, {"errorMessages": [f"{SENTINEL} in an error body"]}, headers)
                if self.headers.get("Authorization") != fake._auth:
                    return self._send(401, {"errorMessages": ["bad credentials"]})
                start = int(body.get("nextPageToken") or 0)
                size = min(int(body.get("maxResults", 50)), fake.page_size)
                chunk = fake.issues[start:start + size]
                last = start + size >= len(fake.issues)
                out = {"issues": [fake._shape(i, body) for i in chunk], "isLast": last}
                if not last:
                    out["nextPageToken"] = str(start + size)
                self._send(200, out)

        self._server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.site = f"http://127.0.0.1:{self._server.server_address[1]}"
        threading.Thread(target=self._server.serve_forever, kwargs={"poll_interval": 0.01}, daemon=True).start()

    @staticmethod
    def _shape(issue, body):
        fields = {"summary": issue.get("summary"), "status": {"name": issue.get("status", "In Progress")},
                  # Never asked for; a real Jira wouldn't send them. Sent here to prove they're not read.
                  "description": f"{SENTINEL} description", "comment": {"comments": [{"body": f"{SENTINEL} comment"}]}}
        props = {}
        for key in body.get("properties", []):
            if key in issue.get("properties", {}):
                props[key] = issue["properties"][key]
        return {"key": issue["key"], "fields": fields, "properties": props}

    def add(self, key, summary, prop=None, status="In Progress", property_key="opal.factory.job"):
        self.issues.append({"key": key, "summary": summary, "status": status,
                            "properties": {} if prop is None else {property_key: prop}})

    def close(self):
        self._server.shutdown()
        self._server.server_close()
