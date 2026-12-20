"""Shared helpers for this repo's test suites (trimmed from opal's tests/support.py)."""

import os
import sys
from pathlib import Path

TESTS = Path(__file__).resolve().parent
REPO = TESTS.parent

sys.dont_write_bytecode = True
BASE_ENV = dict(os.environ, PYTHONDONTWRITEBYTECODE="1")


class Checks:
    """Collects named checks and exits non-zero if any failed."""

    def __init__(self):
        self.failures = []

    def __call__(self, name, cond, detail=""):
        print(("PASS " if cond else "FAIL ") + name + (f"  [{detail}]" if not cond and detail else ""))
        if not cond:
            self.failures.append(name)

    def finish(self):
        print(f"\n{len(self.failures)} failure(s)" if self.failures else "\nall passed")
        sys.exit(1 if self.failures else 0)
