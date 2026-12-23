"""Loads the Great Scroll Archive into Azure Cosmos DB.

Each part file becomes one document per child, upserted with id = childId, so a rerun overwrites the same
documents instead of adding copies. A part counts as loaded only after every document in it is upserted. After
a stop or a failure, the next run skips the finished parts and loads the rest again.

--delete removes the documents of an output folder instead of loading them, for example after a small trial run,
because upserts never remove documents. --max-throughput raises the container's autoscale maximum for the run
and sets it back afterwards, even when the run fails or is stopped.

Sign-in uses DefaultAzureCredential (your `az login`). The Entra admin has Cosmos DB Built-in Data Contributor
on the account (infra/main.bicep). The throughput change goes through the Azure CLI, because the data plane can't
change throughput with Entra sign-in.
"""

from __future__ import annotations

import argparse
import asyncio
import random
from pathlib import Path
from typing import Any, Awaitable, Callable

from .common import LoaderError, RateLog, Stage, log
from .context import LoaderContext
from .greatscroll import read_documents
from .manifest import ManifestFile, verify_hash
from .progress import ProgressStore
from .targets import az

NAME = "cosmos"
DESCRIPTION = "Great Scroll Archive: one Cosmos DB document per child."
DESTINATION = "cosmos"
TABLE = "GreatScrollArchive"
DOCUMENT_TOTAL_KEY = "GreatScrollArchive (documents)"

DEFAULT_CONCURRENCY = 50
UPSERT_ATTEMPTS = 8               # On top of the SDK's own retries for throttling (429).
RETRYABLE_STATUS_CODES = {408, 429, 449, 503}
MAX_BACKOFF_SECONDS = 30.0


def add_arguments(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--concurrency", type=int, default=DEFAULT_CONCURRENCY,
                        help=f"Requests in flight at once (default {DEFAULT_CONCURRENCY}). The container's RU/s "
                             "limits the speed more than this does.")
    parser.add_argument("--max-throughput", type=int, default=None, metavar="RU",
                        help="Raise the container's autoscale maximum to this many RU/s for the run, then set it "
                             "back. For example 40000. Needs a control plane role, such as Contributor, on the "
                             "Cosmos DB account.")
    parser.add_argument("--force", action="store_true",
                        help="Load every part again, including the parts already recorded as loaded.")
    parser.add_argument("--delete", action="store_true",
                        help="Delete the documents of the children in this output folder, instead of loading them. "
                             "Use it with --output-directory to remove a trial run before the full load.")
    parser.add_argument("--dry-run", action="store_true",
                        help="Check the hashes and build every document, but don't connect to Azure.")


def run(context: LoaderContext, args: argparse.Namespace) -> int:
    manifest = context.manifest
    files = manifest.files_for(DESTINATION, TABLE)
    if not files:
        raise LoaderError(f"The manifest lists no {TABLE} files.")
    if args.dry_run:
        return _dry_run(context, files)
    operation = _delete if args.delete else _upsert
    if args.max_throughput is None:
        return asyncio.run(_run_parts(context, files, args.concurrency, args.force, operation))
    with RaisedThroughput(context, args.max_throughput):
        return asyncio.run(_run_parts(context, files, args.concurrency, args.force, operation))


def status(context: LoaderContext) -> None:
    files = context.manifest.files_for(DESTINATION, TABLE)
    if not files:
        return
    progress = ProgressStore(context.output_directory, _target(context))
    loaded = [f for f in files if progress.is_loaded(f)]
    log(f"  {NAME}: {len(loaded)} of {len(files)} parts loaded into {_target(context)}")
    for file in files:
        log(f"    {'loaded ' if progress.is_loaded(file) else 'pending'}  {file.path}")


def check(context: LoaderContext, args: argparse.Namespace) -> str:
    """Reads the container and its throughput. Writes nothing."""
    outputs = context.outputs

    async def read() -> None:
        from azure.cosmos.aio import CosmosClient
        from azure.identity.aio import DefaultAzureCredential

        async with DefaultAzureCredential() as credential:
            async with CosmosClient(outputs.require("cosmosAccountEndpoint"), credential=credential) as client:
                await (client.get_database_client(outputs.require("cosmosDatabaseName"))
                       .get_container_client(outputs.require("cosmosContainerName")).read())

    asyncio.run(read())
    maximum = _autoscale_maximum(context)
    return (f"read {outputs.require('cosmosDatabaseName')}/{outputs.require('cosmosContainerName')}; "
            f"autoscale maximum {maximum:,} RU/s")


def _target(context: LoaderContext) -> str:
    outputs = context.outputs
    return (f"cosmos:{outputs.require('cosmosAccountEndpoint')}"
            f"{outputs.require('cosmosDatabaseName')}/{outputs.require('cosmosContainerName')}")


def _dry_run(context: LoaderContext, files: list[ManifestFile]) -> int:
    manifest = context.manifest
    total = 0
    with Stage(f"{TABLE} (dry run, nothing is written)"):
        for file in files:
            verify_hash(manifest, file)
            documents = sum(1 for _ in read_documents(manifest.full_path(file), manifest.country_code))
            log(f"  {file.path}: {file.rows:,} rows, {documents:,} documents")
            total += documents
    return _check_total(manifest.totals.get(DOCUMENT_TOTAL_KEY), total)


def _check_total(expected: int | None, built: int) -> int:
    if expected is None:
        log(f"  {built:,} documents. The manifest has no '{DOCUMENT_TOTAL_KEY}' total to compare with.")
        return 0
    if expected != built:
        log(f"  FAILED: {built:,} documents, but the manifest expects {expected:,}.")
        return 1
    log(f"  {built:,} documents, as the manifest expects.")
    return 0


# --- Throughput ----------------------------------------------------------------------------------------------------

def _throughput_arguments(context: LoaderContext) -> list[str]:
    outputs = context.outputs
    return ["--resource-group", outputs.require_resource_group(), "--account-name", outputs.require("cosmosAccountName"),
            "--database-name", outputs.require("cosmosDatabaseName"), "--name", outputs.require("cosmosContainerName")]


def _autoscale_maximum(context: LoaderContext) -> int:
    value = az("cosmosdb", "sql", "container", "throughput", "show", *_throughput_arguments(context),
               "--query", "resource.autoscaleSettings.maxThroughput", what="read the container throughput")
    if not value:
        raise LoaderError("The container has no autoscale throughput. infra/main.bicep sets autoscale.")
    return int(value)


def _set_autoscale_maximum(context: LoaderContext, maximum: int) -> None:
    az("cosmosdb", "sql", "container", "throughput", "update", *_throughput_arguments(context),
       "--max-throughput", str(maximum), "--query", "resource.autoscaleSettings.maxThroughput",
       what=f"set the container's autoscale maximum to {maximum:,} RU/s")


class RaisedThroughput:
    """Raises the autoscale maximum on entry and sets the earlier value back on exit, whatever happens."""

    def __init__(self, context: LoaderContext, maximum: int):
        self.context = context
        self.maximum = maximum
        self.original: int | None = None

    def __enter__(self) -> RaisedThroughput:
        self.original = _autoscale_maximum(self.context)
        if self.original != self.maximum:
            log(f"  Raising the autoscale maximum from {self.original:,} to {self.maximum:,} RU/s.")
            _set_autoscale_maximum(self.context, self.maximum)
        return self

    def __exit__(self, *exc: object) -> None:
        if self.original is not None and self.original != self.maximum:
            log(f"  Setting the autoscale maximum back to {self.original:,} RU/s.")
            try:
                _set_autoscale_maximum(self.context, self.original)
            except LoaderError as error:
                log(f"  WARNING: {error}\n  Set it back yourself: az cosmosdb sql container throughput update "
                    f"{' '.join(_throughput_arguments(self.context))} --max-throughput {self.original}")


# --- Load and delete -----------------------------------------------------------------------------------------------

Operation = Callable[[Any, dict[str, Any]], Awaitable[None]]


async def _run_parts(context: LoaderContext, files: list[ManifestFile], concurrency: int, force: bool,
                     operation: Operation) -> int:
    # Imported here, so --dry-run and status work without the Azure packages.
    from azure.cosmos.aio import CosmosClient
    from azure.identity.aio import DefaultAzureCredential

    manifest = context.manifest
    outputs = context.outputs
    endpoint = outputs.require("cosmosAccountEndpoint")
    database_name = outputs.require("cosmosDatabaseName")
    container_name = outputs.require("cosmosContainerName")
    progress = ProgressStore(context.output_directory, _target(context))
    deleting = operation is _delete
    if force and not deleting:
        progress.clear(files)

    pending_files = files if deleting else [f for f in files if not progress.is_loaded(f)]
    verb = "delete from" if deleting else "load into"
    if not deleting:
        log(f"  {len(files) - len(pending_files)} of {len(files)} parts already loaded.")
    log(f"  {len(pending_files)} parts to {verb} {database_name}/{container_name} at {endpoint}")
    if not pending_files:
        return 0

    async with DefaultAzureCredential() as credential:
        async with CosmosClient(endpoint, credential=credential) as client:
            container = client.get_database_client(database_name).get_container_client(container_name)
            await container.read()  # Fails fast on a wrong name or missing access, before any writes.
            for file in pending_files:
                with Stage(f"{TABLE} {file.path}{' (delete)' if deleting else ''}"):
                    verify_hash(manifest, file)
                    documents = await _run_part(container, manifest.full_path(file), manifest.country_code,
                                                concurrency, operation)
                    if deleting:
                        progress.clear([file])
                    else:
                        progress.mark_loaded(file, documents)
    return 0


async def _run_part(container: Any, path: Path, country_code: str, concurrency: int, operation: Operation) -> int:
    rate = RateLog("documents")
    in_flight: set[asyncio.Task[None]] = set()
    completed = 0
    try:
        for document in read_documents(path, country_code):
            if len(in_flight) >= concurrency:
                done, in_flight = await asyncio.wait(in_flight, return_when=asyncio.FIRST_COMPLETED)
                for task in done:
                    task.result()  # Raises the first failure, which stops the part.
                completed += len(done)
                rate.tick(completed)
            in_flight.add(asyncio.create_task(_with_retries(operation, container, document)))
        if in_flight:
            done, in_flight = await asyncio.wait(in_flight)
            for task in done:
                task.result()
            completed += len(done)
    except BaseException:
        for task in in_flight:
            task.cancel()
        await asyncio.gather(*in_flight, return_exceptions=True)
        raise
    rate.finish(completed)
    return completed


async def _upsert(container: Any, document: dict[str, Any]) -> None:
    await container.upsert_item(document)


async def _delete(container: Any, document: dict[str, Any]) -> None:
    from azure.cosmos.exceptions import CosmosResourceNotFoundError

    try:
        await container.delete_item(item=document["id"], partition_key=document["childId"])
    except CosmosResourceNotFoundError:
        pass  # Already gone, for example after an earlier delete that stopped part-way.


async def _with_retries(operation: Operation, container: Any, document: dict[str, Any]) -> None:
    from azure.cosmos.exceptions import CosmosHttpResponseError

    for attempt in range(1, UPSERT_ATTEMPTS + 1):
        try:
            await operation(container, document)
            return
        except CosmosHttpResponseError as error:
            if error.status_code not in RETRYABLE_STATUS_CODES or attempt == UPSERT_ATTEMPTS:
                raise
            await asyncio.sleep(_backoff_seconds(error, attempt))


def _backoff_seconds(error: Any, attempt: int) -> float:
    """Waits as long as Cosmos DB asks (x-ms-retry-after-ms), or backs off exponentially with jitter."""
    headers = getattr(error, "headers", None) or {}
    retry_after_ms = headers.get("x-ms-retry-after-ms")
    if retry_after_ms:
        return min(float(retry_after_ms) / 1000.0, MAX_BACKOFF_SECONDS)
    return min(2 ** attempt * 0.1, MAX_BACKOFF_SECONDS) * (0.5 + random.random())
