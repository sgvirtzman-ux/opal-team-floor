"""Where the snapshot is kept. A store has two calls: get() and put(data).

MemoryStore is for tests, FileStore for working on the floor locally. The one
used in Azure, BlobStore, is in azure_store.py so that nothing here needs the
Azure packages.
"""

import os
import tempfile
from pathlib import Path


class StoreError(Exception):
    """The snapshot could not be read or written. The message holds no secret."""


class MemoryStore:
    def __init__(self, data=None):
        self.data = data
        self.puts = []

    def get(self):
        return self.data

    def put(self, data):
        self.data = data
        self.puts.append(data)


class FileStore:
    """Writes a temp file, then renames it, so a static server never serves half a snapshot."""

    def __init__(self, path):
        self.path = Path(path)

    def get(self):
        try:
            return self.path.read_bytes()
        except FileNotFoundError:
            return None
        except OSError as e:
            raise StoreError(f"can't read the snapshot file ({e.strerror})") from None

    def put(self, data):
        try:
            self.path.parent.mkdir(parents=True, exist_ok=True)
            fd, tmp = tempfile.mkstemp(dir=self.path.parent, prefix=".snapshot-", suffix=".tmp")
            with os.fdopen(fd, "wb") as f:
                f.write(data)
            os.replace(tmp, self.path)
        except OSError as e:
            raise StoreError(f"can't write the snapshot file ({e.strerror})") from None
