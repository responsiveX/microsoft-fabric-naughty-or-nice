"""Logging and small helpers shared by every loader."""

from __future__ import annotations

import datetime as dt
import sys
import time
from pathlib import Path

DATA_ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = DATA_ROOT.parent
DEFAULT_OUTPUT_DIRECTORY = DATA_ROOT / "output"


class LoaderError(Exception):
    """A failure the user can fix, such as a missing file or a hash mismatch. Printed without a traceback."""


def log(message: str) -> None:
    print(message, file=sys.stderr, flush=True)


def utc_now() -> str:
    return dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


class Stage:
    """Logs the start of a step and how long it took, in the same style as the generator."""

    def __init__(self, name: str):
        self.name = name

    def __enter__(self) -> Stage:
        self.started = time.perf_counter()
        log(f"[{self.name}]")
        return self

    def __exit__(self, *exc: object) -> None:
        if exc[0] is None:
            log(f"  done in {time.perf_counter() - self.started:.1f}s")


class RateLog:
    """Logs progress at most every ``interval`` seconds while a part loads."""

    def __init__(self, label: str, interval: float = 15.0):
        self.label = label
        self.interval = interval
        self.started = time.perf_counter()
        self.last = self.started

    def tick(self, done: int, total: int | None = None) -> None:
        now = time.perf_counter()
        if now - self.last >= self.interval:
            self.last = now
            self._write(done, total, now)

    def finish(self, done: int, total: int | None = None) -> None:
        self._write(done, total, time.perf_counter())

    def _write(self, done: int, total: int | None, now: float) -> None:
        elapsed = max(now - self.started, 1e-9)
        of_total = f"/{total:,}" if total is not None else ""
        log(f"    {self.label}: {done:,}{of_total} in {elapsed:.0f}s ({done / elapsed:,.0f}/s)")
