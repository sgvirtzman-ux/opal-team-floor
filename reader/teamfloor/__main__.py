"""Run the reader once from a terminal, writing the snapshot to a file.

    python -m teamfloor --out ../web/snapshot.json

Reads the same settings as the Function, from the environment. Handy for
working on the floor against real tickets with no Azure at all.
"""

import argparse
import logging
import os
import sys

from .config import ConfigError, load
from .jira import Jira
from .run import rebuild
from .store import FileStore, StoreError


def main(argv=None):
    parser = argparse.ArgumentParser(prog="python -m teamfloor", description=__doc__.split("\n\n")[0])
    parser.add_argument("--out", required=True, help="the snapshot file to write")
    args = parser.parse_args(argv)
    logging.basicConfig(level=logging.INFO, format="%(message)s")
    try:
        config = load(os.environ)
        result = rebuild(config, Jira(config), FileStore(args.out))
    except (ConfigError, StoreError) as e:
        print(f"teamfloor: {e}", file=sys.stderr)
        return 2
    print(f"teamfloor: {result}")
    return 1 if result == "error" else 0


if __name__ == "__main__":
    sys.exit(main())
