"""Loads the Children's Registry (Region, City, Household, Child) into Azure SQL Database.

The steps, as "Downstream Load Requirements" in GenerateDemoData.md describes:
  1. Runs sql/01-CreateTables.sql, which creates the tables as heaps and etl.LoadProgress if they don't exist.
  2. Loads each part file in one transaction. The same transaction writes the part's row to etl.LoadProgress, so
     a part is either loaded and recorded, or not loaded at all. A rerun skips the recorded parts.
  3. Checks the row count of each table against the manifest.
  4. Runs sql/02-AddKeysAndIndexes.sql.

The tables load in foreign key order (Region, City, Household, Child), so step 4 finds every reference.

The record of what is loaded is etl.LoadProgress in the database, not the local progress file, because the rows
and the record must commit together. A part recorded with a different SHA-256 means the database holds another
generator run. The loader stops then, because a heap can't tell the two runs apart. --reset drops the registry
tables and loads everything again.

Sign-in uses DefaultAzureCredential (your `az login`) for an Entra access token. Sign in as the server's Entra admin
(entraAdminLogin in infra/main.bicepparam), or as a member of it when it is a group. Needs the Microsoft ODBC Driver
18 for SQL Server.
"""

from __future__ import annotations

import argparse
import csv
import re
import struct
import time
from pathlib import Path
from typing import Any, Iterator

from .common import DATA_ROOT, LoaderError, RateLog, Stage, log
from .context import LoaderContext
from .manifest import Manifest, ManifestFile, verify_hash

NAME = "sql"
DESCRIPTION = "Children's Registry: Region, City, Household and Child, into Azure SQL Database."
DESTINATION = "sql"
TABLES = ("Region", "City", "Household", "Child")  # Foreign key order.
SCRIPTS_DIRECTORY = DATA_ROOT / "sql"
CREATE_TABLES_SCRIPT = SCRIPTS_DIRECTORY / "01-CreateTables.sql"
ADD_KEYS_SCRIPT = SCRIPTS_DIRECTORY / "02-AddKeysAndIndexes.sql"

DEFAULT_BATCH_SIZE = 20_000
ODBC_DRIVER = "ODBC Driver 18 for SQL Server"
TOKEN_SCOPE = "https://database.windows.net/.default"
SQL_COPT_SS_ACCESS_TOKEN = 1256
PARAMETER_LENGTH = 400            # Longer than any registry column. Every value is sent as nvarchar.
CONNECT_ATTEMPTS = 6              # A paused serverless database takes up to about a minute to resume.
CONNECT_RETRY_SECONDS = 20
PART_ATTEMPTS = 3
# Errors that a new connection can fix: the database is paused, resuming, moving, or busy, or the network dropped.
TRANSIENT_ERRORS = ("40613", "40197", "40501", "49918", "49919", "49920", "10928", "10929", "4060", "08S01",
                    "HYT00", "10053", "10054")
GO_LINE = re.compile(r"^\s*GO\s*$", re.IGNORECASE | re.MULTILINE)


def add_arguments(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--batch-size", type=int, default=DEFAULT_BATCH_SIZE,
                        help=f"Rows sent to SQL in one round trip (default {DEFAULT_BATCH_SIZE:,}). A part file "
                             "still loads in one transaction.")
    parser.add_argument("--reset", action="store_true",
                        help="Drop the registry tables and their etl.LoadProgress rows, then load everything again. "
                             "Use it to load a new generator run. Then reset bronze and silver, as data/README.md "
                             "describes.")
    parser.add_argument("--dry-run", action="store_true",
                        help="Check the hashes and read every file, but don't connect to Azure.")


def run(context: LoaderContext, args: argparse.Namespace) -> int:
    files = _files_by_table(context.manifest)
    if args.dry_run:
        return _dry_run(context.manifest, files)
    return _load(context, files, args.batch_size, args.reset)


def status(context: LoaderContext) -> None:
    files = [f for table in TABLES for f in context.manifest.files_for(DESTINATION, table)]
    if not files:
        return
    try:
        server, database = _server_and_database(context)
        connection = _connect(server, database)
    except LoaderError as error:
        log(f"  {NAME}: couldn't read etl.LoadProgress. {error}")
        return
    try:
        recorded = _recorded_parts(connection)
        keys = _keys_exist(connection)
    finally:
        connection.close()
    loaded = [f for f in files if recorded.get(f.path) == f.sha256]
    log(f"  {NAME}: {len(loaded)} of {len(files)} parts loaded into {database} on {server}. "
        f"Keys and indexes: {'added' if keys else 'not yet'}")
    for file in files:
        state = {None: "pending", file.sha256: "loaded "}.get(recorded.get(file.path), "OTHER RUN")
        log(f"    {state}  {file.path}")


def check(context: LoaderContext, args: argparse.Namespace) -> str:
    """Connects, and checks that the sign-in can create tables. Writes nothing."""
    server, database = _server_and_database(context)
    connection = _connect(server, database)
    try:
        cursor = connection.cursor()
        user = cursor.execute("SELECT USER_NAME()").fetchval()
        can_create = cursor.execute(
            "SELECT HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'CREATE TABLE')").fetchval()
        loaded = len(_recorded_parts(connection))
        keys = _keys_exist(connection)
    finally:
        connection.close()
    if not can_create:
        raise LoaderError(f"Signed in to {database} as {user}, but without permission to create tables. Sign in "
                          "as the server's Entra admin, or as a member of it when it is a group.")
    return (f"signed in to {database} as {user}, can create tables; {loaded} part(s) in etl.LoadProgress, keys "
            f"{'added' if keys else 'not added'}")


def _files_by_table(manifest: Manifest) -> dict[str, list[ManifestFile]]:
    files = {table: manifest.files_for(DESTINATION, table) for table in TABLES}
    missing = [table for table, table_files in files.items() if not table_files]
    if missing:
        raise LoaderError(f"The manifest lists no files for {', '.join(missing)}.")
    return files


def _read_rows(path: Path) -> tuple[list[str], Iterator[list[str | None]]]:
    """The CSV header and the data rows. An empty field is NULL: the generator writes NULL as an empty field."""
    handle = open(path, encoding="utf-8", newline="")
    reader = csv.reader(handle)
    header = next(reader)

    def rows() -> Iterator[list[str | None]]:
        with handle:
            for row in reader:
                yield [value if value != "" else None for value in row]

    return header, rows()


def _dry_run(manifest: Manifest, files: dict[str, list[ManifestFile]]) -> int:
    failed = False
    with Stage("Children's Registry (dry run, nothing is written)"):
        for table, table_files in files.items():
            total = 0
            for file in table_files:
                verify_hash(manifest, file)
                header, rows = _read_rows(manifest.full_path(file))
                count = sum(1 for _ in rows)
                if count != file.rows:
                    log(f"  FAILED: {file.path} has {count:,} rows, but the manifest says {file.rows:,}.")
                    failed = True
                total += count
            log(f"  {table}: {len(table_files)} file(s), {total:,} rows, columns {', '.join(header)}")
            failed |= not _total_matches(manifest, table, total)
    return 1 if failed else 0


def _total_matches(manifest: Manifest, table: str, count: int) -> bool:
    expected = manifest.totals.get(table)
    if expected is None:
        log(f"  FAILED: the manifest has no total for {table}.")
        return False
    if expected != count:
        log(f"  FAILED: {table} has {count:,} rows, but the manifest expects {expected:,}.")
        return False
    return True


def _server_and_database(context: LoaderContext) -> tuple[str, str]:
    outputs = context.outputs
    return outputs.require("sqlServerFqdn"), outputs.require("sqlDatabaseName")


def _access_token() -> bytes:
    """An Entra access token for Azure SQL, packed the way the ODBC driver expects (SQL_COPT_SS_ACCESS_TOKEN)."""
    from azure.identity import DefaultAzureCredential

    credential = DefaultAzureCredential()
    try:
        token = credential.get_token(TOKEN_SCOPE).token.encode("utf-16-le")
    finally:
        credential.close()
    return struct.pack(f"<I{len(token)}s", len(token), token)


def _connect(server: str, database: str) -> Any:
    """Opens a connection with an Entra token. Waits while a paused serverless database resumes."""
    import pyodbc

    if ODBC_DRIVER not in pyodbc.drivers():
        raise LoaderError(f"The {ODBC_DRIVER} isn't installed. Install it with: "
                          "winget install Microsoft.msodbcsql.18")
    connection_string = (f"Driver={{{ODBC_DRIVER}}};Server=tcp:{server},1433;Database={database};"
                         "Encrypt=yes;TrustServerCertificate=no;Connection Timeout=60")
    for attempt in range(1, CONNECT_ATTEMPTS + 1):
        try:
            return pyodbc.connect(connection_string, attrs_before={SQL_COPT_SS_ACCESS_TOKEN: _access_token()},
                                  autocommit=True)
        except pyodbc.Error as error:
            message = str(error)
            if "40615" in message:
                raise LoaderError(f"The SQL server's firewall blocks this computer. Add your IP address to "
                                  f"sqlClientIpAddresses in the parameter file and deploy again.\n{message}") from error
            if not _is_transient(message) or attempt == CONNECT_ATTEMPTS:
                raise LoaderError(f"Couldn't connect to {database} on {server}:\n{message}") from error
            log(f"  The database isn't available yet (it may be resuming). Trying again in {CONNECT_RETRY_SECONDS}s.")
            time.sleep(CONNECT_RETRY_SECONDS)
    raise AssertionError("unreachable")


def _is_transient(message: str) -> bool:
    return any(code in message for code in TRANSIENT_ERRORS)


def _run_script(connection: Any, path: Path) -> None:
    """Runs a script that uses GO batch separators, as sqlcmd would."""
    cursor = connection.cursor()
    for batch in GO_LINE.split(path.read_text(encoding="utf-8")):
        if batch.strip():
            cursor.execute(batch)
            while cursor.nextset():
                pass
    cursor.close()


def _recorded_parts(connection: Any) -> dict[str, str]:
    """The SQL parts in etl.LoadProgress, as path -> SHA-256. Empty if the table doesn't exist yet."""
    cursor = connection.cursor()
    if cursor.execute("SELECT OBJECT_ID(N'etl.LoadProgress', N'U')").fetchval() is None:
        return {}
    rows = cursor.execute("SELECT FilePath, FileSha256 FROM etl.LoadProgress WHERE Destination = ?",
                          DESTINATION).fetchall()
    return {path: sha256 for path, sha256 in rows}


def _keys_exist(connection: Any) -> bool:
    cursor = connection.cursor()
    names = [f"dbo.PK_{table}" for table in TABLES]
    return any(cursor.execute("SELECT OBJECT_ID(?, N'PK')", name).fetchval() is not None for name in names)


def _reset(connection: Any) -> None:
    cursor = connection.cursor()
    for table in reversed(TABLES):  # Child first, so no foreign key blocks a drop.
        cursor.execute(f"DROP TABLE IF EXISTS dbo.[{table}]")
    if cursor.execute("SELECT OBJECT_ID(N'etl.LoadProgress', N'U')").fetchval() is not None:
        cursor.execute("DELETE FROM etl.LoadProgress WHERE Destination = ?", DESTINATION)
    log(f"  Dropped {', '.join(TABLES)} and cleared their etl.LoadProgress rows.")


def _load(context: LoaderContext, files: dict[str, list[ManifestFile]], batch_size: int, reset: bool) -> int:
    manifest = context.manifest
    server, database = _server_and_database(context)
    all_files = [f for table_files in files.values() for f in table_files]

    connection = _connect(server, database)
    try:
        with Stage(f"Prepare {database} on {server}"):
            if reset:
                _reset(connection)
            _run_script(connection, CREATE_TABLES_SCRIPT)
            recorded = _recorded_parts(connection)
            _check_same_run(recorded, all_files)
            pending = [f for f in all_files if f.path not in recorded]
            if pending and _keys_exist(connection):
                raise LoaderError("The keys and indexes already exist, but some parts aren't loaded. Run "
                                  "`sql --reset` to load the registry again.")
            log(f"  {len(all_files) - len(pending)} of {len(all_files)} parts already loaded. "
                f"{len(pending)} to load.")
    finally:
        connection.close()

    for file in pending:
        with Stage(f"{file.table} {file.path}"):
            verify_hash(manifest, file)
            _load_part_with_retries(server, database, manifest.full_path(file), file, batch_size)

    connection = _connect(server, database)
    try:
        with Stage("Check row counts"):
            if not _counts_match(connection, manifest, files):
                return 1
        with Stage(f"Keys and indexes ({ADD_KEYS_SCRIPT.name})"):
            _run_script(connection, ADD_KEYS_SCRIPT)
    finally:
        connection.close()
    return 0


def _check_same_run(recorded: dict[str, str], files: list[ManifestFile]) -> None:
    """Stops if etl.LoadProgress has parts from another generator run."""
    by_path = {f.path: f.sha256 for f in files}
    other = sorted(path for path, sha256 in recorded.items() if by_path.get(path) != sha256)
    if other:
        listed = "\n".join(f"    {path}" for path in other[:10])
        more = f"\n    and {len(other) - 10} more" if len(other) > 10 else ""
        raise LoaderError(f"The database has parts from another generator run:\n{listed}{more}\n"
                          "Run `sql --reset` to drop the registry tables and load this run.")


def _load_part_with_retries(server: str, database: str, path: Path, file: ManifestFile, batch_size: int) -> None:
    """A transient failure rolls the part back, so it is safe to load the part again on a new connection."""
    import pyodbc

    for attempt in range(1, PART_ATTEMPTS + 1):
        connection = _connect(server, database)
        try:
            _load_part(connection, path, file, batch_size)
            return
        except pyodbc.Error as error:
            if not _is_transient(str(error)) or attempt == PART_ATTEMPTS:
                raise LoaderError(f"{file.path} failed and was rolled back:\n{error}") from error
            log(f"  The connection failed, and the part was rolled back. Loading it again ({attempt + 1} of "
                f"{PART_ATTEMPTS}).")
        finally:
            connection.close()


def _load_part(connection: Any, path: Path, file: ManifestFile, batch_size: int) -> None:
    import pyodbc

    header, rows = _read_rows(path)
    columns = ", ".join(f"[{name}]" for name in header)
    placeholders = ", ".join("?" for _ in header)
    insert = f"INSERT INTO dbo.[{file.table}] ({columns}) VALUES ({placeholders})"

    rate = RateLog("rows")
    loaded = 0
    connection.autocommit = False
    cursor = connection.cursor()
    try:
        cursor.fast_executemany = True
        # Every value goes as nvarchar, and SQL Server converts it to the column type (uniqueidentifier, date,
        # decimal, tinyint). That keeps the CSV text exactly as written, with no conversion in Python.
        cursor.setinputsizes([(pyodbc.SQL_WVARCHAR, PARAMETER_LENGTH, 0)] * len(header))
        batch: list[list[str | None]] = []
        for row in rows:
            batch.append(row)
            if len(batch) >= batch_size:
                cursor.executemany(insert, batch)
                loaded += len(batch)
                batch.clear()
                rate.tick(loaded, file.rows)
        if batch:
            cursor.executemany(insert, batch)
            loaded += len(batch)
        if loaded != file.rows:
            raise LoaderError(f"{file.path} has {loaded:,} rows, but the manifest says {file.rows:,}.")
        connection.cursor().execute(
            "INSERT INTO etl.LoadProgress (FilePath, Destination, TableName, FileSha256, RowsLoaded) "
            "VALUES (?, ?, ?, ?, ?)", file.path, DESTINATION, file.table, file.sha256, loaded)
        connection.commit()
    except BaseException:
        connection.rollback()
        raise
    finally:
        cursor.close()
        connection.autocommit = True
    rate.finish(loaded, file.rows)


def _counts_match(connection: Any, manifest: Manifest, files: dict[str, list[ManifestFile]]) -> bool:
    cursor = connection.cursor()
    matched = True
    for table, table_files in files.items():
        count = cursor.execute(f"SELECT COUNT_BIG(*) FROM dbo.[{table}]").fetchval()
        if count != sum(f.rows for f in table_files) or not _total_matches(manifest, table, count):
            log(f"  FAILED: {table} has {count:,} rows. Keys and indexes not added. Run `sql --reset` to load "
                "the registry again.")
            matched = False
        else:
            log(f"  {table}: {count:,} rows, as the manifest expects.")
    return matched
