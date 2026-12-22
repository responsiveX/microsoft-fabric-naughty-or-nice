"""Records which part files a loader has finished, so a rerun skips them.

The record lives in <output>/.loader/progress.json. The generator only deletes its own folders, so the record
survives a new generator run. Entries are keyed by path and SHA-256, so a regenerated file with new content no
longer matches its old entry and loads again.
"""

from __future__ import annotations

import json
import os
from pathlib import Path
from typing import Any

from .common import utc_now
from .manifest import ManifestFile

PROGRESS_FILE = Path(".loader") / "progress.json"


class ProgressStore:
    def __init__(self, output_directory: Path, target: str):
        """``target`` names the destination instance, for example the Cosmos DB endpoint and container, so
        progress against one environment never counts for another."""
        self.path = output_directory / PROGRESS_FILE
        self.target = target
        self._data = self._read()

    def _read(self) -> dict[str, Any]:
        if not self.path.is_file():
            return {}
        with open(self.path, encoding="utf-8") as handle:
            return json.load(handle)

    def _entries(self) -> dict[str, Any]:
        return self._data.setdefault(self.target, {})

    def is_loaded(self, file: ManifestFile) -> bool:
        entry = self._entries().get(file.path)
        return entry is not None and entry["sha256"] == file.sha256

    def mark_loaded(self, file: ManifestFile, items: int) -> None:
        self._entries()[file.path] = {"sha256": file.sha256, "rows": file.rows, "items": items,
                                      "loadedAtUtc": utc_now()}
        self._write()

    def clear(self, files: list[ManifestFile]) -> None:
        entries = self._entries()
        for file in files:
            entries.pop(file.path, None)
        self._write()

    def _write(self) -> None:
        """Writes to a temporary file, then replaces the record, so a stop mid-write never corrupts it. It reads the
        record again first and replaces only this target's entries, so loaders that run at the same time, such as
        cosmos and coal, keep each other's progress."""
        self.path.parent.mkdir(parents=True, exist_ok=True)
        current = self._read()
        current[self.target] = self._entries()
        self._data = current
        temporary = self.path.with_name(f"{self.path.stem}.{os.getpid()}.tmp")
        with open(temporary, "w", encoding="utf-8", newline="\n") as handle:
            json.dump(self._data, handle, indent=2)
            handle.write("\n")
        os.replace(temporary, self.path)
