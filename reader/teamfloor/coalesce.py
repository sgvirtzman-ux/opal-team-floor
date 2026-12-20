"""Doorbells that come close together make one rebuild, and rebuilds never overlap.

The first ring opens a window and waits it out; rings that arrive while the
window is open are told the coming rebuild covers them. A ring that arrives
while a rebuild is already reading Jira opens the next window, because its
change may have landed after that read.
"""

import asyncio


class Coalescer:
    def __init__(self, build, window_s, sleep=asyncio.sleep):
        self._build = build          # a blocking function; run in a thread
        self._window_s = window_s
        self._sleep = sleep
        self._waiting = False        # a window is open and its rebuild hasn't started
        self._lock = asyncio.Lock()  # one rebuild at a time

    async def ring(self):
        """The doorbell. Returns "coalesced", or what the rebuild returned."""
        if self._waiting:
            return "coalesced"
        self._waiting = True
        try:
            await self._sleep(self._window_s)
            await self._lock.acquire()
        finally:
            self._waiting = False    # from here on, a ring is news this rebuild may miss
        try:
            return await asyncio.to_thread(self._build)
        finally:
            self._lock.release()

    async def tick(self):
        """The timer: rebuild now, after any rebuild that is running."""
        async with self._lock:
            return await asyncio.to_thread(self._build)
