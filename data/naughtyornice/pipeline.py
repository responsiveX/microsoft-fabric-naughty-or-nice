"""Runs every generation stage in order and writes the manifest."""

from __future__ import annotations

import datetime as dt
import json
import sys
import time
from importlib import metadata
from pathlib import Path
from typing import Any

from . import GENERATOR_VERSION
from .archive import current_snapshot, write_archive, write_current
from .coal import build_coal, write_coal
from .config import REFERENCE_DIR, REPO_ROOT, config_hash, to_jsonable
from .families import build_households
from .geography import build_geography
from .output import OutputWriter
from .people import build_registry
from .randomness import Randomness
from .reference import ReferenceData
from .scores import run_score_chain
from .sql import write_sql
from .validation import Validator, validate_children, validate_coal, validate_gifts, validate_scores, write_summary
from .workshop import build_workshop, write_workshop

PACKAGES = ["numpy", "pyarrow", "PyYAML"]


def log(message: str) -> None:
    print(message, file=sys.stderr, flush=True)


class Stage:
    def __init__(self, name: str):
        self.name = name

    def __enter__(self):
        self.started = time.perf_counter()
        log(f"[{self.name}]")
        return self

    def __exit__(self, *exc):
        if exc[0] is None:
            log(f"  done in {time.perf_counter() - self.started:.1f}s")


def output_root(config: dict[str, Any]) -> Path:
    path = Path(config["generation"]["outputDirectory"])
    return path if path.is_absolute() else REPO_ROOT / path


def run(config: dict[str, Any], skip_validation: bool = False) -> int:
    started = time.perf_counter()
    randomness = Randomness(config["generation"]["seed"])
    reference = ReferenceData.load(REFERENCE_DIR)
    writer = OutputWriter(output_root(config))
    writer.prepare()
    digest = config_hash(config)
    log(f"Output: {writer.root}")
    log(f"Config SHA-256: {digest}")

    with Stage("Region and City"):
        geography = build_geography(config, reference, randomness)
        log(f"  {len(geography.region_codes)} regions, {len(geography.city_names)} cities")
    with Stage("Households and families"):
        households = build_households(config, geography, randomness, log)
    with Stage("Names, addresses, and featured children"):
        registry = build_registry(config, geography, households, reference, randomness, log)
    with Stage("Children's Registry (Azure SQL)"):
        sql_counts = write_sql(config, geography, registry, writer, log)
    with Stage("Score chain"):
        history = run_score_chain(config, registry, randomness, log)
    with Stage("Great Scroll Archive (Cosmos DB)"):
        archive = write_archive(config, registry, history, randomness, writer, log)
    with Stage("Current Nice Score (Lakehouse)"):
        snapshot = current_snapshot(config, registry, history)
        write_current(config, registry, snapshot, writer, log)
    with Stage("Coal supply (Blob Storage)"):
        coal = build_coal(config, geography, registry, snapshot, randomness)
        write_coal(config, geography, coal, writer, randomness, log)
    with Stage("Workshop API"):
        workshop = build_workshop(config, snapshot, randomness)
        write_workshop(workshop, writer, log)

    totals = {"Region": len(geography.region_codes), "City": len(geography.city_names), **sql_counts,
              "GreatScrollArchive (rows)": archive["rows"], "GreatScrollArchive (documents)": archive["documents"],
              "CurrentNiceScore": len(registry.child_id), "Workbench": len(workshop.benches),
              "WorkshopApiRecords": len(workshop.raw_records)}

    validator = Validator()
    if not skip_validation:
        with Stage("Validation"):
            validate_children(validator, config, geography, registry)
            validate_scores(validator, config, registry, history, snapshot, writer, archive)
            validate_coal(validator, config, geography, coal, writer)
            validate_gifts(validator, config, workshop, snapshot)
            for check in validator.failed:
                log(f"  FAIL [{check.section}] {check.name}: {check.detail}")
            log(f"  {len(validator.checks) - len(validator.failed)} of {len(validator.checks)} checks passed")
    write_summary(validator, config, digest, totals, coal, workshop, writer)

    with Stage("Manifest"):
        write_manifest(config, digest, writer, totals)
    log(f"Finished in {time.perf_counter() - started:.1f}s")
    return 1 if validator.failed else 0


def write_manifest(config: dict[str, Any], digest: str, writer: OutputWriter, totals: dict[str, int]) -> None:
    table_rows: dict[str, int] = {}
    for record in writer.files:
        table_rows[record.table] = table_rows.get(record.table, 0) + record.rows
    manifest = {
        "generatorVersion": GENERATOR_VERSION,
        "generatedAtUtc": dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "pythonVersion": sys.version.split()[0],
        "packages": {name: metadata.version(name) for name in PACKAGES},
        "configSha256": digest,
        "config": to_jsonable(config),
        "totals": totals,
        "tableRowCounts": table_rows,
        "files": [{"destination": f.destination, "table": f.table, "path": f.path, "rows": f.rows,
                   "bytes": f.bytes, "sha256": f.sha256} for f in writer.files],
    }
    with open(writer.root / "manifest.json", "w", encoding="utf-8", newline="\n") as handle:
        json.dump(manifest, handle, indent=2)
        handle.write("\n")
    log(f"  {len(writer.files)} files, {sum(f.bytes for f in writer.files) / 1e9:.2f} GB")


def compare_manifests(first: Path, second: Path) -> int:
    """Compares two manifests, ignoring the run timestamp. Returns 0 when they match."""
    with open(first, encoding="utf-8") as handle:
        a = json.load(handle)
    with open(second, encoding="utf-8") as handle:
        b = json.load(handle)
    for manifest in (a, b):
        manifest.pop("generatedAtUtc", None)
        manifest.get("config", {}).get("generation", {}).pop("outputDirectory", None)
    if a == b:
        log("Manifests match: the output is identical.")
        return 0
    files_a = {f["path"]: f["sha256"] for f in a["files"]}
    files_b = {f["path"]: f["sha256"] for f in b["files"]}
    for path in sorted(set(files_a) | set(files_b)):
        if files_a.get(path) != files_b.get(path):
            log(f"  differs: {path}")
    if a.get("configSha256") != b.get("configSha256"):
        log("  the configs differ")
    return 1
