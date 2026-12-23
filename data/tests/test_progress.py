"""Loaders that run at the same time keep each other's progress."""

from __future__ import annotations

from pathlib import Path

from northpoleloader.manifest import ManifestFile
from northpoleloader.progress import ProgressStore


def part(path: str) -> ManifestFile:
    return ManifestFile(destination="x", table="t", path=path, rows=1, bytes=1, sha256="abc")


def test_two_loaders_at_once_keep_both_records(tmp_path: Path) -> None:
    cosmos = ProgressStore(tmp_path, "cosmos:target")
    coal = ProgressStore(tmp_path, "blob:target")  # Both read the record before either writes.
    coal.mark_loaded(part("blob/a.csv"), 1)
    cosmos.mark_loaded(part("cosmos/part-1.csv"), 1)
    again = ProgressStore(tmp_path, "blob:target")
    assert again.is_loaded(part("blob/a.csv"))
    assert ProgressStore(tmp_path, "cosmos:target").is_loaded(part("cosmos/part-1.csv"))
