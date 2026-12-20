#!/usr/bin/env python3
"""Pin the parts of Opal the forked floor must agree with, into tests/opal-contract.json.

Usage: tools/opal-contract.py <path to an opal checkout>

The floor in web/ is a fork of Opal's factory/floor. Some of Opal's floor tests
compare the floor with other parts of Opal: the stages and transitions in
factory/bin/job, the board's columns, chip labels, repo colors, color tokens and
cost functions in factory/dashboard.html, and the reviewers config.json routes.
Those files don't live here, so this script reads them from an Opal checkout and
writes the facts to tests/opal-contract.json, with the commit they came from.
tests/test_floor.py checks the floor against that file.

Run it when you port a change from Opal (see "Porting from Opal" in the README),
then make the floor agree, and commit the floor and the contract together.
"""
import ast
import json
import re
import subprocess
import sys
from pathlib import Path

OUT = Path(__file__).resolve().parents[1] / "tests" / "opal-contract.json"


def function_source(text, name):
    """A function `name` from its keyword to its closing brace, whitespace collapsed."""
    start = text.find(f"function {name}(")
    if start < 0:
        sys.exit(f"opal-contract: no function {name} in dashboard.html")
    depth = 0
    for i in range(text.index("{", start), len(text)):
        depth += {"{": 1, "}": -1}.get(text[i], 0)
        if depth == 0:
            return " ".join(text[start:i + 1].split())


def main(argv):
    if len(argv) != 1:
        sys.exit(__doc__.strip())
    opal = Path(argv[0]).resolve()
    factory = opal / "factory"
    read = lambda p: p.read_text(encoding="utf-8")
    try:
        job = read(factory / "bin" / "job")
        board = read(factory / "dashboard.html")
        config = json.loads(read(factory / "config.json"))
    except OSError as e:
        sys.exit(f"opal-contract: {opal} doesn't look like an opal checkout ({e})")

    commit = subprocess.run(["git", "-C", str(opal), "rev-parse", "HEAD"], capture_output=True, text=True,
                            encoding="utf-8").stdout.strip() or None
    transitions = ast.literal_eval(re.search(r"(?ms)^TRANSITIONS = (\{.*?^\})", job).group(1))
    terminal = ast.literal_eval(re.search(r"(?m)^TERMINAL = (\{.*\})$", job).group(1))
    columns = {}
    for label, listed in re.findall(r"\{ label: '([^']+)',[^}]*?stages: \[([^\]]*)\]", board):
        for stage in re.findall(r"'([^']+)'", listed):
            columns[stage] = label
    short = {k: v for _, k, v in re.findall(r"""('?)([\w-]+)\1: '([^']+)'""",
                                            re.search(r"const SHORT = \{([^}]*)\}", board).group(1))}
    repo_colors = re.findall(r"'([^']+)'", re.search(r"const REPO_COLORS = \[([^\]]*)\]", board).group(1))
    tokens = sorted(set(re.findall(r"#[0-9a-f]{6}", re.search(r":root \{(.*?)\n  \}", board, re.S).group(1).lower())))
    routed = sorted({r for table in (config["review_routing"], config["surface_reviewers"])
                     for m in table.values() for r in m})

    contract = {
        "opal_commit": commit,
        "transitions": {k: sorted(v) for k, v in sorted(transitions.items())},
        "terminal": sorted(terminal),
        "board": {
            "columns": dict(sorted(columns.items())),
            "short": dict(sorted(short.items())),
            "repo_colors": repo_colors,
            "tokens": tokens,
            "functions": {name: function_source(board, name) for name in ("shortTokens", "spend")},
        },
        "routed_reviewers": routed,
    }
    OUT.write_text(json.dumps(contract, indent=2) + "\n", encoding="utf-8")
    print(f"opal-contract: wrote {OUT.relative_to(OUT.parents[1])} from {commit or 'an unknown commit'}")


if __name__ == "__main__":
    main(sys.argv[1:])
