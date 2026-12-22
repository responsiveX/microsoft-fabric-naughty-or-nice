"""Loads the Current Nice Score snapshot into SilverLakehouse.dbo.CurrentNiceScore in Fabric.

CurrentNiceScore lives in silver: the loader writes the generator's lakehouse/CurrentNiceScore files directly to
silver, with no bronze table, and the real-time flow then updates the table in place. The table is live state that the
real-time flow changes, not raw data as it arrived.

The loader writes the Delta table straight to OneLake with delta-rs (the deltalake package), at the folder path
Tables/dbo/CurrentNiceScore, so the lakehouse registers the table with its mixed-case name ("Create silver tables
by path"). The columns are NOT NULL.

All the part files go into one overwrite commit, so the table changes all at once or not at all, and a stopped
run leaves the table as it was. There is no progress per part: a rerun writes the whole table again.

The commit records the SHA-256 of every part file. A rerun finds that record in the table history and skips the
load when the table already holds this generator run, because an overwrite would discard the real-time updates.
Use --force to overwrite anyway, for example to reset the demo. A table that something else wrote last, such as
the seed notebook, is overwritten.

Sign-in uses DefaultAzureCredential (your `az login`): a Fabric API token to find the workspace and lakehouse by
name, and a storage token for OneLake. You need the Contributor role (or higher) in the workspace.
"""

from __future__ import annotations

import argparse
import datetime as dt
import json
import re
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass
from typing import Any, Iterator

from .common import LoaderError, RateLog, Stage, log
from .context import LoaderContext
from .manifest import Manifest, ManifestFile, verify_hash

NAME = "lakehouse"
DESCRIPTION = "Current Nice Score: one row per child, into SilverLakehouse.dbo.CurrentNiceScore in Fabric."
DESTINATION = "lakehouse"
TABLE = "CurrentNiceScore"
TABLE_PATH = "Tables/dbo/CurrentNiceScore"
DEFAULT_WORKSPACE = "North Pole DataWorks"
DEFAULT_LAKEHOUSE = "SilverLakehouse"

FABRIC_API = "https://api.fabric.microsoft.com/v1"
FABRIC_SCOPE = "https://api.fabric.microsoft.com/.default"
STORAGE_SCOPE = "https://storage.azure.com/.default"
ONELAKE_HOST = "onelake.dfs.fabric.microsoft.com"
COMMIT_METADATA_KEY = "northpoleloader"
GUID = re.compile(r"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$")

# Name, Arrow type. Every column is NOT NULL. ScoreAsOf is a UTC timestamp, which Delta and Spark call TIMESTAMP.
COLUMNS: tuple[tuple[str, str], ...] = (
    ("ChildId", "string"),
    ("ScoringYear", "int32"),
    ("StartingScore", "decimal(5,2)"),
    ("CurrentScore", "decimal(5,2)"),
    ("ScoreDeltaYearToDate", "decimal(6,2)"),
    ("ListPlacement", "string"),
    ("ProjectedOutcome", "string"),
    ("CoalLumps", "int32"),
    ("IsOnTheBubble", "bool"),
    ("AgeAtChristmasEve", "int32"),
    ("ScoreAsOf", "timestamp"),
)


def add_arguments(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--workspace", default=DEFAULT_WORKSPACE,
                        help=f"Fabric workspace name or ID (default '{DEFAULT_WORKSPACE}').")
    parser.add_argument("--lakehouse", default=DEFAULT_LAKEHOUSE,
                        help=f"Lakehouse name or ID in that workspace (default {DEFAULT_LAKEHOUSE}).")
    parser.add_argument("--force", action="store_true",
                        help="Overwrite the table even if it already holds this generator run. This discards the "
                             "score changes that the real-time flow made since the load.")
    parser.add_argument("--dry-run", action="store_true",
                        help="Check the hashes and read every file with the table's types, but don't connect to Azure.")


@dataclass(frozen=True)
class Target:
    uri: str
    storage_options: dict[str, str]
    label: str


@dataclass(frozen=True)
class LoadRecord:
    """What the table history says about the newest full write of the table."""
    version: int | None           # The version of that write, or None if the table doesn't exist.
    by_loader: bool               # True if the loader wrote it, False if something else did.
    parts: dict[str, str]         # Path -> SHA-256 of the parts the loader wrote. Empty if not by the loader.
    loaded_at_utc: str
    later_commits: int            # Commits after that write, such as real-time updates.


def run(context: LoaderContext, args: argparse.Namespace) -> int:
    files = _files(context.manifest)
    if args.dry_run:
        return _dry_run(context.manifest, files)
    return _load(context.manifest, files, resolve_target(args.workspace, args.lakehouse), args.force)


def status(context: LoaderContext) -> None:
    files = context.manifest.files_for(DESTINATION, TABLE)
    if not files:
        return
    defaults = argparse.Namespace(workspace=DEFAULT_WORKSPACE, lakehouse=DEFAULT_LAKEHOUSE)
    try:
        target = resolve_target(defaults.workspace, defaults.lakehouse)
        record = read_load_record(target)
    except LoaderError as error:
        log(f"  {NAME}: couldn't read the table. {error}")
        return
    log(f"  {NAME}: {_describe(record, files)} ({target.label})")


def check(context: LoaderContext, args: argparse.Namespace) -> str:
    """Finds the lakehouse and reads the table folder in OneLake. Writes nothing."""
    import deltalake  # noqa: F401 (the load needs it)

    target = resolve_target(getattr(args, "workspace", DEFAULT_WORKSPACE),
                            getattr(args, "lakehouse", DEFAULT_LAKEHOUSE))
    try:
        record = read_load_record(target)
    except Exception as error:
        raise LoaderError(f"Couldn't read {TABLE_PATH} in OneLake. Check your role in the workspace.\n{error}") \
            from error
    state = "no table yet" if record.version is None else (
        f"table at version {record.version}, " + ("loaded by the loader" if record.by_loader
                                                  else "written by something else, such as the seed notebook"))
    return f"found {target.label}; {state}"


def _files(manifest: Manifest) -> list[ManifestFile]:
    files = manifest.files_for(DESTINATION, TABLE)
    if not files:
        raise LoaderError(f"The manifest lists no {TABLE} files.")
    return files


def arrow_schema() -> Any:
    import pyarrow as pa

    types = {"string": pa.string(), "int32": pa.int32(), "decimal(5,2)": pa.decimal128(5, 2),
             "decimal(6,2)": pa.decimal128(6, 2), "bool": pa.bool_(), "timestamp": pa.timestamp("us", tz="UTC")}
    return pa.schema([pa.field(name, types[kind], nullable=False) for name, kind in COLUMNS])


def read_part(path: Any, schema: Any) -> Iterator[Any]:
    """Reads one part file as record batches with the table's types. Fails on a missing column, a value that
    doesn't parse, or an empty value, so nothing wrong reaches the table."""
    import pyarrow as pa
    from pyarrow import csv

    convert = csv.ConvertOptions(column_types={f.name: f.type for f in schema}, include_columns=schema.names,
                                 strings_can_be_null=False, quoted_strings_can_be_null=False,
                                 true_values=["true"], false_values=["false"])
    try:
        reader = csv.open_csv(path, convert_options=convert)
        for batch in reader:
            for name in schema.names:
                if batch.column(name).null_count:
                    raise LoaderError(f"{path.name}: {name} has an empty value.")
            yield pa.RecordBatch.from_arrays([batch.column(n) for n in schema.names], schema=schema)
    except pa.ArrowInvalid as error:
        raise LoaderError(f"{path.name} doesn't match the CurrentNiceScore columns: {error}") from error


def _dry_run(manifest: Manifest, files: list[ManifestFile]) -> int:
    schema = arrow_schema()
    total = 0
    with Stage(f"{TABLE} (dry run, nothing is written)"):
        for file in files:
            verify_hash(manifest, file)
            rows = sum(batch.num_rows for batch in read_part(manifest.full_path(file), schema))
            if rows != file.rows:
                log(f"  FAILED: {file.path} has {rows:,} rows, but the manifest says {file.rows:,}.")
                return 1
            log(f"  {file.path}: {rows:,} rows")
            total += rows
    return _check_total(manifest, total)


def _check_total(manifest: Manifest, rows: int) -> int:
    expected = manifest.totals.get(TABLE)
    if expected is not None and expected != rows:
        log(f"  FAILED: {rows:,} rows, but the manifest expects {expected:,}.")
        return 1
    log(f"  {rows:,} rows{', as the manifest expects' if expected is not None else ''}.")
    return 0


# --- Finding the table --------------------------------------------------------------------------------------------

def resolve_target(workspace: str, lakehouse: str) -> Target:
    """Finds the workspace and lakehouse IDs by name, unless IDs are given, and builds the OneLake URI."""
    from azure.identity import DefaultAzureCredential

    credential = DefaultAzureCredential()
    try:
        workspace_id = workspace if GUID.match(workspace) else _find_id(
            credential, "/workspaces", workspace, "workspace")
        lakehouse_id = lakehouse if GUID.match(lakehouse) else _find_id(
            credential, f"/workspaces/{workspace_id}/lakehouses", lakehouse, f"lakehouse in {workspace}")
        token = credential.get_token(STORAGE_SCOPE).token
    finally:
        credential.close()
    return Target(uri=f"abfss://{workspace_id}@{ONELAKE_HOST}/{lakehouse_id}/{TABLE_PATH}",
                  storage_options={"bearer_token": token, "use_fabric_endpoint": "true"},
                  label=f"{lakehouse}.dbo.{TABLE} in {workspace}")


# Each block of the Parquet upload is one request. The object store's default 30-second request timeout is too
# short for a block on a slow upload link, and the write then fails after its retries.
WRITE_REQUEST_TIMEOUT = "600s"


def _write_options(target: Target) -> dict[str, str]:
    if not target.storage_options:  # A local path, as in the tests.
        return {}
    return {**target.storage_options, "timeout": WRITE_REQUEST_TIMEOUT}


def _find_id(credential: Any, path: str, display_name: str, kind: str) -> str:
    token = credential.get_token(FABRIC_SCOPE).token
    url: str | None = FABRIC_API + path
    names: list[str] = []
    while url:
        request = urllib.request.Request(url, headers={"Authorization": f"Bearer {token}"})
        try:
            with urllib.request.urlopen(request, timeout=60) as response:
                page = json.load(response)
        except urllib.error.HTTPError as error:
            raise LoaderError(f"The Fabric API refused {path}: {error.code} {error.read().decode(errors='replace')}") \
                from error
        for item in page.get("value", []):
            names.append(item["displayName"])
            if item["displayName"].casefold() == display_name.casefold():
                return str(item["id"])
        token_value = page.get("continuationToken")
        url = f"{FABRIC_API}{path}?continuationToken={urllib.parse.quote(token_value)}" if token_value else None
    raise LoaderError(f"No {kind} named '{display_name}'. Found: {', '.join(sorted(names)) or 'none'}.")


# --- The load record in the table history ---------------------------------------------------------------------------

def read_load_record(target: Target) -> LoadRecord:
    from deltalake import DeltaTable

    if not DeltaTable.is_deltatable(target.uri, storage_options=target.storage_options):
        return LoadRecord(None, False, {}, "", 0)
    history = DeltaTable(target.uri, storage_options=target.storage_options).history()  # Newest first.
    for later, commit in enumerate(history):
        if COMMIT_METADATA_KEY in commit:
            record = json.loads(commit[COMMIT_METADATA_KEY])
            return LoadRecord(commit["version"], True, record["parts"], record["loadedAtUtc"], later)
        if _replaces_table(commit):
            return LoadRecord(commit["version"], False, {}, "", later)
    return LoadRecord(history[-1]["version"] if history else None, False, {}, "", len(history))


def _replaces_table(commit: dict[str, Any]) -> bool:
    """A commit that writes the whole table: an overwrite, or a CREATE or REPLACE, from Spark or delta-rs."""
    operation = str(commit.get("operation", "")).upper()
    mode = str((commit.get("operationParameters") or {}).get("mode", "")).strip('"').upper()
    return (operation == "WRITE" and mode == "OVERWRITE") or "CREATE" in operation or "REPLACE" in operation \
        or operation == "TRUNCATE"


def _holds_run(record: LoadRecord, files: list[ManifestFile]) -> bool:
    return record.by_loader and record.parts == {f.path: f.sha256 for f in files}


def _describe(record: LoadRecord, files: list[ManifestFile]) -> str:
    if record.version is None:
        return "not loaded (the table doesn't exist)"
    if not record.by_loader:
        return f"not loaded (version {record.version} was written by something else, such as the seed notebook)"
    if not _holds_run(record, files):
        return f"holds another generator run (loaded {record.loaded_at_utc}, version {record.version})"
    updates = f", {record.later_commits} commit(s) since, such as real-time updates" if record.later_commits else ""
    return f"loaded {record.loaded_at_utc} (version {record.version}{updates})"


# --- The load -------------------------------------------------------------------------------------------------------

def _load(manifest: Manifest, files: list[ManifestFile], target: Target, force: bool) -> int:
    import pyarrow as pa
    from deltalake import CommitProperties, write_deltalake

    record = read_load_record(target)
    log(f"  {target.label}: {_describe(record, files)}")
    if _holds_run(record, files) and not force:
        log("  Nothing to load. Use --force to overwrite the table"
            + (" and discard the changes since the load." if record.later_commits else "."))
        return 0

    with Stage(f"Check {len(files)} part file(s)"):
        for file in files:
            verify_hash(manifest, file)
        if _check_total(manifest, sum(f.rows for f in files)) != 0:
            return 1

    schema = arrow_schema()
    rate = RateLog("rows")
    loaded = 0
    failure: list[LoaderError] = []  # delta-rs wraps an error from the batches; this keeps the original.

    def batches() -> Iterator[Any]:
        nonlocal loaded
        try:
            for file in files:
                part_rows = 0
                for batch in read_part(manifest.full_path(file), schema):
                    part_rows += batch.num_rows
                    loaded += batch.num_rows
                    rate.tick(loaded)
                    yield batch
                if part_rows != file.rows:
                    raise LoaderError(f"{file.path} has {part_rows:,} rows, but the manifest says {file.rows:,}.")
        except LoaderError as error:
            failure.append(error)
            raise

    loaded_at = dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    metadata = {"loadedAtUtc": loaded_at, "generatedAtUtc": manifest.generated_at_utc,
                "parts": {f.path: f.sha256 for f in files}}
    with Stage(f"Write {target.label} (one overwrite commit)"):
        try:
            write_deltalake(target.uri, pa.RecordBatchReader.from_batches(schema, batches()), mode="overwrite",
                            schema_mode="overwrite", storage_options=_write_options(target),
                            commit_properties=CommitProperties(
                                custom_metadata={COMMIT_METADATA_KEY: json.dumps(metadata)}))
        except LoaderError:
            raise
        except Exception as error:
            if failure:
                raise LoaderError(f"{failure[0]} Nothing was written; the table is unchanged.") from error
            message = str(error)
            if "feature" in message.lower() or "protocol" in message.lower():
                raise LoaderError(f"The existing table uses a Delta feature that the loader can't write. Delete "
                                  f"the table {TABLE} in the lakehouse, then run the loader again.\n{message}") from error
            raise LoaderError(f"The write failed, and the table is unchanged:\n{message}") from error
        rate.finish(loaded)
    return 0
