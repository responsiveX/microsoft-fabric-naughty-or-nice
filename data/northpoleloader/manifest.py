"""Reads the generator's manifest.json. The loader loads the files the manifest lists, never a folder listing."""

from __future__ import annotations

import hashlib
import json
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from .common import LoaderError

HASH_CHUNK_BYTES = 8 * 1024 * 1024


@dataclass(frozen=True)
class ManifestFile:
    destination: str
    table: str
    path: str
    rows: int
    sha256: str
    bytes: int


@dataclass(frozen=True)
class Manifest:
    root: Path
    generated_at_utc: str
    config_sha256: str
    config: dict[str, Any]
    totals: dict[str, int]
    files: tuple[ManifestFile, ...]

    @property
    def country_code(self) -> str:
        return str(self.config["generation"]["countryCode"])

    def files_for(self, destination: str, table: str) -> list[ManifestFile]:
        """The files of one table, in manifest order (the generator writes part files in order)."""
        return [f for f in self.files if f.destination == destination and f.table == table]

    def full_path(self, file: ManifestFile) -> Path:
        return self.root / file.path


def load_manifest(output_directory: Path) -> Manifest:
    path = output_directory / "manifest.json"
    if not path.is_file():
        raise LoaderError(f"No manifest at {path}. Run the generator first (python -m naughtyornice).")
    with open(path, encoding="utf-8") as handle:
        raw = json.load(handle)
    files = tuple(
        ManifestFile(f["destination"], f["table"], f["path"], int(f["rows"]), f["sha256"], int(f["bytes"]))
        for f in raw["files"]
    )
    return Manifest(output_directory, raw["generatedAtUtc"], raw["configSha256"], raw["config"],
                    {k: int(v) for k, v in raw["totals"].items()}, files)


def verify_hash(manifest: Manifest, file: ManifestFile) -> None:
    """Fails if the file on disk isn't the file the manifest describes, so output from two generator runs is
    never mixed."""
    path = manifest.full_path(file)
    if not path.is_file():
        raise LoaderError(f"{file.path} is in the manifest but not on disk.")
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        while chunk := handle.read(HASH_CHUNK_BYTES):
            digest.update(chunk)
    if digest.hexdigest() != file.sha256:
        raise LoaderError(f"{file.path} doesn't match its SHA-256 in the manifest. Run the generator again.")
