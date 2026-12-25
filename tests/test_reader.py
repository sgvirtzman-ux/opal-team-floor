"""The reader (reader/teamfloor/): Jira in, one redacted team snapshot out.

Run against tests/fake_jira.py and in-memory or temp-file stores. Standard
library only, no network beyond 127.0.0.1, no Azure.

    python3 -m unittest discover -s tests -p "test_reader.py" -v
"""

import asyncio
import io
import json
import logging
import os
import sys
import tempfile
import unittest
from datetime import datetime, timedelta, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parents[1]
sys.dont_write_bytecode = True
sys.path.insert(0, str(REPO / "reader"))
sys.path.insert(0, str(REPO / "tests"))

from fake_jira import SENTINEL, FakeJira  # noqa: E402
from teamfloor import snapshot as S  # noqa: E402
from teamfloor.__main__ import main as cli  # noqa: E402
from teamfloor.coalesce import Coalescer  # noqa: E402
from teamfloor.config import ConfigError, load  # noqa: E402
from teamfloor.jira import Jira, JiraError, jql  # noqa: E402
from teamfloor.run import rebuild  # noqa: E402
from teamfloor.store import FileStore, MemoryStore  # noqa: E402

TOKEN = "SENTINEL-JIRA-TOKEN"
NOW = datetime(2026, 12, 20, 18, 0, 0, tzinfo=timezone.utc)


def prop(factory="sam", job="001-add-a-thing", stage="build", **extra):
    base = {"format": 1, "factory": factory, "updated": "2026-12-20T17:59:00Z", "job": job, "repo": None, "kind": "code",
            "stage": stage, "round": 1, "round_limit": 3, "risk": "low", "surfaces": [], "gate": None, "reviews": {},
            "cause": None, "cost_usd": 0.5, "started": "2026-12-20T17:00:00Z", "ended": None, "pr_url": None}
    base.update(extra)
    return base


class ReaderCase(unittest.TestCase):
    def setUp(self):
        self.jira = FakeJira(token=TOKEN)
        self.addCleanup(self.jira.close)
        self.sleeps = []
        self.logs = io.StringIO()
        handler = logging.StreamHandler(self.logs)
        root = logging.getLogger()
        root.addHandler(handler)
        old_level = root.level
        root.setLevel(logging.DEBUG)
        self.addCleanup(lambda: (root.removeHandler(handler), root.setLevel(old_level)))

    def env(self, **over):
        env = {"JIRA_SITE": self.jira.site, "JIRA_EMAIL": "reader@example.com", "JIRA_TOKEN": TOKEN,
               "JIRA_PROJECTS": "PROJ,OPS", "JIRA_STAGE_FIELD": "Factory stage"}
        env.update(over)
        return env

    def config(self, **over):
        return load(self.env(**over))

    def client(self, config=None):
        return Jira(config or self.config(), sleep=self.sleeps.append)

    def run_once(self, store, now=NOW, config=None):
        config = config or self.config()
        return rebuild(config, self.client(config), store, now=now)

    def stored(self, store):
        return json.loads(store.data)


class TheSnapshot(ReaderCase):
    def test_several_factories_in_the_documented_shape(self):
        self.jira.add("PROJ-2", "Second thing", prop("sam", "002-second", "review", gate="PASS", reviews={"code": "pending"}))
        self.jira.add("PROJ-1", "First   thing\n", prop("sam", "001-first", "merged", ended="2026-12-20T17:30:00Z"), status="Done")
        self.jira.add("OPS-9", "Alex's job", prop("alex", "001-first", "needs-human", cause="rounds-exhausted", repo="web"))
        store = MemoryStore()
        self.assertEqual(self.run_once(store), "written")
        snap = self.stored(store)
        self.assertEqual(set(snap), {"format", "generated_at", "reader_error", "factories", "jobs", "skipped"})
        self.assertEqual((snap["format"], snap["generated_at"], snap["reader_error"]), (1, "2026-12-20T18:00:00Z", None))
        self.assertEqual(snap["factories"], {n: {"last_seen": None, "online": None, "color": None, "stopped": False} for n in ("alex", "sam")})
        self.assertEqual([(j["factory"], j["key"]) for j in snap["jobs"]], [("alex", "OPS-9"), ("sam", "PROJ-1"), ("sam", "PROJ-2")])
        first = snap["jobs"][1]
        self.assertEqual((first["summary"], first["status"], first["url"]), ("First thing", "Done", self.jira.site + "/browse/PROJ-1"))
        self.assertEqual(set(first["job"]), set(S.JOB_FIELDS))
        self.assertEqual(snap["jobs"][0]["job"]["cause"], "rounds-exhausted")
        self.assertEqual(snap["skipped"], {"unknown_format": 0, "no_property": 0, "invalid": 0})

    def test_two_factories_with_the_same_job_id_both_appear(self):
        self.jira.add("PROJ-1", "a", prop("sam", "001-x"))
        self.jira.add("PROJ-2", "b", prop("alex", "001-x"))
        store = MemoryStore()
        self.run_once(store)
        self.assertEqual(len(self.stored(store)["jobs"]), 2)

    def test_unknown_formats_missing_and_broken_properties_are_skipped_and_counted(self):
        self.jira.add("PROJ-1", "fine", prop())
        self.jira.add("PROJ-2", "from the future", prop(format=2))
        self.jira.add("PROJ-3", "format true is not format 1", prop(format=True))
        self.jira.add("PROJ-4", "no property at all")
        self.jira.add("PROJ-5", "a property that is a string", "just text")
        self.jira.add("PROJ-6", "no stage", prop(stage=None))
        self.jira.add("PROJ-7", "a factory name that is markup", prop(factory="<b>sam</b>"))
        store = MemoryStore()
        self.run_once(store)
        snap = self.stored(store)
        self.assertEqual([j["key"] for j in snap["jobs"]], ["PROJ-1"])
        self.assertEqual(snap["skipped"], {"unknown_format": 2, "no_property": 2, "invalid": 2})

    def test_the_sample_fixture_is_what_the_reader_writes(self):
        fixture = json.loads((REPO / "fixtures" / "team-snapshot.json").read_text(encoding="utf-8"))
        issues = [{"key": j["key"], "summary": j["summary"], "status": j["status"], "property": j["job"]} for j in fixture["jobs"]]
        built = S.build(issues, "https://example.atlassian.net", fixture["generated_at"])
        self.assertEqual(built, fixture)


class NothingElseGetsOut(ReaderCase):
    def test_only_two_fields_and_one_property_are_asked_for(self):
        self.jira.add("PROJ-1", "a", prop())
        self.run_once(MemoryStore())
        body = self.jira.requests[0]
        self.assertEqual((body["fields"], body["properties"]), (["summary", "status"], ["opal.factory.job"]))

    def test_ticket_text_and_unlisted_or_misshapen_property_values_never_reach_the_snapshot(self):
        nasty = prop(
            stage="build",
            spec=f"{SENTINEL} spec", decision_text=f"{SENTINEL} decision", worktree=f"/home/{SENTINEL}/repo",   # unlisted keys
            cause=f"{SENTINEL} free text cause", repo=f"{SENTINEL} repo with spaces", kind=f"{SENTINEL}",          # wrong shapes
            risk=f"{SENTINEL}", gate=f"{SENTINEL}", updated=f"{SENTINEL}", started=f"<{SENTINEL}>",
            reviews={"code": f"{SENTINEL} review body", f"{SENTINEL} key": "PASS", "ux": "PASS"},
            surfaces=["ui", f"{SENTINEL} surface"], pr_url=f"javascript:alert('{SENTINEL}')", round=f"{SENTINEL}", cost_usd=f"{SENTINEL}")
        self.jira.add("PROJ-1", "a summary", nasty)
        store = MemoryStore()
        self.run_once(store)
        self.assertNotIn(SENTINEL.encode(), store.data)
        job = self.stored(store)["jobs"][0]["job"]
        self.assertEqual((job["reviews"], job["surfaces"], job["pr_url"], job["cause"], job["round"]), ({"ux": "PASS"}, ["ui"], None, None, None))

    def test_a_pr_link_must_be_https(self):
        for url, ok in (("https://github.com/o/r/pull/1", True), ("http://github.com/o/r/pull/1", False),
                        ("https://x/\"onmouseover=", False), ("data:text/html,x", False)):
            self.assertEqual(S.JOB_FIELDS["pr_url"](url), url if ok else None, url)

    def test_a_long_summary_is_cut_and_its_whitespace_collapsed(self):
        self.jira.add("PROJ-1", "x" * 1000 + "\n\ttail", prop())
        store = MemoryStore()
        self.run_once(store)
        self.assertEqual(len(self.stored(store)["jobs"][0]["summary"]), 300)


class TheSearch(ReaderCase):
    def test_the_jql_names_the_projects_the_field_and_how_long_done_jobs_stay(self):
        q = jql(self.config(DONE_HIDE_DAYS="3"))
        self.assertEqual(q, 'project in (PROJ, OPS) AND "Factory stage" is not EMPTY '
                            'AND (statusCategory != Done OR updated >= -3d) ORDER BY key ASC')
        self.assertIn("AND cf[10042] is not EMPTY", jql(self.config(JIRA_STAGE_FIELD="cf[10042]")))

    def test_every_page_is_read(self):
        for n in range(1, 251):
            self.jira.add(f"PROJ-{n}", f"job {n}", prop(job=f"{n:03d}-job"))
        store = MemoryStore()
        self.run_once(store)
        self.assertEqual(len(self.stored(store)["jobs"]), 250)
        self.assertEqual([r.get("nextPageToken") for r in self.jira.requests], [None, "100", "200"])

    def test_a_rate_limit_is_waited_out_as_long_as_jira_says(self):
        self.jira.add("PROJ-1", "a", prop())
        self.jira.fail = [(429, {"Retry-After": "7"}), (503, {})]
        store = MemoryStore()
        self.assertEqual(self.run_once(store), "written")
        self.assertEqual(self.sleeps, [7.0, 2])

    def test_a_wait_jira_asks_for_is_capped(self):
        self.jira.fail = [(429, {"Retry-After": "86400"})]
        self.run_once(MemoryStore())
        self.assertEqual(self.sleeps, [30])


class WhenJiraFails(ReaderCase):
    def test_the_last_snapshot_stands_marked_with_what_went_wrong_and_since_when(self):
        self.jira.add("PROJ-1", "a", prop())
        store = MemoryStore()
        self.run_once(store)
        good = self.stored(store)
        self.jira.fail = [(500, {})] * 20
        self.assertEqual(self.run_once(store, now=NOW + timedelta(minutes=1)), "error")
        self.assertEqual(self.run_once(store, now=NOW + timedelta(minutes=2)), "error")
        bad = self.stored(store)
        self.assertEqual(bad["jobs"], good["jobs"])
        self.assertEqual(bad["reader_error"], {"at": "2026-12-20T18:01:00Z", "kind": "Jira answered with an error"})
        self.assertEqual(bad["generated_at"], "2026-12-20T18:02:00Z")  # still fresh: the reader is alive, Jira isn't

    def test_it_clears_when_jira_is_back(self):
        self.jira.add("PROJ-1", "a", prop())
        store = MemoryStore()
        self.jira.fail = [(500, {})]  # a plain 500 isn't retried: the next minute's tick tries again
        self.assertEqual(self.run_once(store), "error")
        self.assertEqual((len(self.jira.requests), self.sleeps), (1, []))
        self.assertEqual(self.stored(store)["jobs"], [])  # nothing to stand on yet: an empty floor that says why
        self.assertEqual(self.run_once(store, now=NOW + timedelta(minutes=1)), "written")
        self.assertIsNone(self.stored(store)["reader_error"])

    def test_bad_credentials_and_a_dead_site_say_so_plainly(self):
        store = MemoryStore()
        rebuild(self.config(JIRA_TOKEN="wrong"), Jira(self.config(JIRA_TOKEN="wrong"), sleep=self.sleeps.append), store, now=NOW)
        self.assertIn("not signed in", self.stored(store)["reader_error"]["kind"])
        self.jira.close()
        self.run_once(store)
        self.assertEqual(self.stored(store)["reader_error"]["kind"], "Jira could not be reached")

    def test_the_token_and_jiras_error_text_reach_no_log_error_or_snapshot(self):
        self.jira.add("PROJ-1", "a", prop())
        store = MemoryStore()
        self.jira.fail = [(500, {})]
        self.run_once(store)
        self.jira.fail = [(403, {})]
        self.run_once(store)
        try:
            self.jira.fail = [(400, {})]
            self.client().search()
        except JiraError as e:
            text = repr(e) + str(e) + repr(e.__cause__) + repr(e.__context__)
        text += self.logs.getvalue() + store.data.decode()
        self.assertTrue(self.logs.getvalue())
        for secret in (TOKEN, SENTINEL, "Basic "):
            self.assertNotIn(secret, text)


class WhenItWrites(ReaderCase):
    def test_an_unchanged_snapshot_is_not_written_again_until_the_heartbeat(self):
        self.jira.add("PROJ-1", "a", prop())
        store = MemoryStore()
        self.assertEqual(self.run_once(store), "written")
        self.assertEqual(self.run_once(store, now=NOW + timedelta(seconds=20)), "unchanged")
        self.assertEqual(self.run_once(store, now=NOW + timedelta(seconds=49)), "unchanged")
        self.assertEqual(len(store.puts), 1)
        self.assertEqual(self.run_once(store, now=NOW + timedelta(seconds=60)), "written")  # the heartbeat
        self.assertEqual(self.stored(store)["generated_at"], "2026-12-20T18:01:00Z")

    def test_a_change_is_written_at_once(self):
        self.jira.add("PROJ-1", "a", prop(stage="build"))
        store = MemoryStore()
        self.run_once(store)
        self.jira.issues[0]["properties"]["opal.factory.job"]["stage"] = "gate"
        self.assertEqual(self.run_once(store, now=NOW + timedelta(seconds=3)), "written")
        self.assertEqual(self.stored(store)["jobs"][0]["job"]["stage"], "gate")

    def test_something_in_the_store_that_is_not_a_snapshot_is_replaced(self):
        self.jira.add("PROJ-1", "a", prop())
        for junk in (b"<html>not json</html>", b'{"format": 99}', b"[]"):
            store = MemoryStore(junk)
            self.assertEqual(self.run_once(store), "written")

    def test_the_file_store_writes_whole_files_and_the_cli_runs_once(self):
        self.jira.add("PROJ-1", "a", prop())
        with tempfile.TemporaryDirectory() as tmp:
            out = Path(tmp) / "web" / "snapshot.json"
            old = dict(os.environ)
            os.environ.update(self.env())
            try:
                self.assertEqual(cli(["--out", str(out)]), 0)
            finally:
                os.environ.clear()
                os.environ.update(old)
            self.assertEqual(json.loads(out.read_text(encoding="utf-8"))["jobs"][0]["key"], "PROJ-1")
            self.assertEqual([p.name for p in out.parent.iterdir()], ["snapshot.json"])  # no temp file left behind
            self.assertEqual(FileStore(out).get(), out.read_bytes())
            self.assertIsNone(FileStore(Path(tmp) / "nope.json").get())


class Settings(unittest.TestCase):
    GOOD = {"JIRA_SITE": "https://team.atlassian.net/", "JIRA_EMAIL": "r@example.com", "JIRA_TOKEN": TOKEN,
            "JIRA_PROJECTS": "PROJ, OPS", "JIRA_STAGE_FIELD": "Factory stage", "BLOB_PREFIX": "/abc/"}

    def test_defaults(self):
        c = load(self.GOOD)
        self.assertEqual((c.jira_site, c.projects, c.property_key, c.done_hide_days, c.heartbeat_s, c.debounce_s, c.blob_container, c.blob_name),
                         ("https://team.atlassian.net", ("PROJ", "OPS"), "opal.factory.job", 7, 50, 5.0, "$web", "abc/snapshot.json"))

    def test_a_missing_or_malformed_setting_is_named_and_the_token_never_is(self):
        cases = {"JIRA_TOKEN": "", "JIRA_SITE": "team.atlassian.net", "JIRA_PROJECTS": "PROJ) OR project is not EMPTY --",
                 "JIRA_STAGE_FIELD": 'x" OR "y', "DONE_HIDE_DAYS": "soon", "HEARTBEAT_SECONDS": "1", "DEBOUNCE_SECONDS": "60",
                 "JIRA_PROPERTY_KEY": "a b"}
        for name, value in cases.items():
            with self.assertRaises(ConfigError, msg=name) as caught:
                load({**self.GOOD, name: value})
            self.assertIn(name, str(caught.exception))
            self.assertNotIn(TOKEN, str(caught.exception))


class Doorbells(unittest.IsolatedAsyncioTestCase):
    def setUp(self):
        self.running = 0
        self.most = 0
        self.builds = 0

    def build(self):
        import time
        self.running += 1
        self.most = max(self.most, self.running)
        time.sleep(0.05)
        self.builds += 1
        self.running -= 1
        return "written"

    async def test_ten_rings_close_together_make_one_rebuild(self):
        c = Coalescer(self.build, 0.05)
        results = await asyncio.gather(*(c.ring() for _ in range(10)))
        self.assertEqual((self.builds, sorted(results)), (1, ["coalesced"] * 9 + ["written"]))

    async def test_a_ring_during_a_rebuild_makes_another_and_they_never_overlap(self):
        c = Coalescer(self.build, 0.01)
        first = asyncio.create_task(c.ring())
        await asyncio.sleep(0.03)             # the first rebuild is reading Jira now
        self.assertEqual(self.running, 1)
        late = await asyncio.gather(c.ring(), c.ring(), c.tick())
        await first
        self.assertEqual((self.builds, self.most), (3, 1))  # first ring, the late rings' one, the timer's
        self.assertEqual(sorted(late), ["coalesced", "written", "written"])

    async def test_a_rebuild_that_throws_does_not_jam_the_doorbell(self):
        def boom():
            raise RuntimeError("store down")
        c = Coalescer(boom, 0)
        with self.assertRaises(RuntimeError):
            await c.ring()
        c._build = self.build
        self.assertEqual(await c.ring(), "written")


class TheFunctionApp(unittest.TestCase):
    def test_it_loads_and_has_a_keyed_doorbell_and_a_minute_timer(self):
        try:
            import azure.functions  # noqa: F401
            import azure.storage.blob  # noqa: F401
            import azure.identity  # noqa: F401
        except ImportError:
            self.skipTest("the Azure packages aren't installed (pip install -r reader/requirements.txt)")
        import function_app
        self.assertEqual(function_app.app.auth_level.name, "FUNCTION")
        names = sorted(f.get_function_name() for f in function_app.app.get_functions())
        self.assertEqual(names, ["doorbell", "tick"])


class TheBlobStore(unittest.TestCase):
    def setUp(self):
        try:
            import azure.storage.blob  # noqa: F401
            import azure.identity  # noqa: F401
        except ImportError:
            self.skipTest("the Azure packages aren't installed (pip install -r reader/requirements.txt)")

    def store(self, **env):
        from unittest import mock
        from teamfloor import azure_store
        config = load({**Settings.GOOD, "BLOB_ACCOUNT_URL": "https://acct.blob.core.windows.net", **env})
        with mock.patch.object(azure_store, "BlobClient") as client:
            return azure_store.BlobStore(config, credential=object()), client

    def test_it_writes_one_blob_under_the_secret_path_as_json_that_is_revalidated(self):
        store, client = self.store()
        self.assertEqual(client.call_args.kwargs["account_url"], "https://acct.blob.core.windows.net")
        self.assertEqual((client.call_args.kwargs["container_name"], client.call_args.kwargs["blob_name"]), ("$web", "abc/snapshot.json"))
        store.put(b"{}")
        args, kwargs = client.return_value.upload_blob.call_args
        settings = kwargs["content_settings"]
        self.assertEqual((args, kwargs["overwrite"], settings.content_type, settings.cache_control), ((b"{}",), True, "application/json", "no-cache"))

    def test_no_blob_yet_is_none_and_a_failure_names_no_secret(self):
        from azure.core.exceptions import HttpResponseError, ResourceNotFoundError
        from teamfloor.store import StoreError
        store, client = self.store()
        client.return_value.download_blob.side_effect = ResourceNotFoundError("gone")
        self.assertIsNone(store.get())
        client.return_value.upload_blob.side_effect = HttpResponseError(f"{SENTINEL} sig=abc")
        with self.assertRaises(StoreError) as caught:
            store.put(b"{}")
        self.assertNotIn(SENTINEL, str(caught.exception) + repr(caught.exception.__cause__))

    def test_it_refuses_to_start_without_an_account_or_a_secret_path(self):
        from teamfloor.store import StoreError
        for missing in ("BLOB_ACCOUNT_URL", "BLOB_PREFIX"):
            with self.assertRaises(StoreError) as caught:
                self.store(**{missing: ""})
            self.assertIn(missing, str(caught.exception))


if __name__ == "__main__":
    unittest.main()
