"""Uploads the coal supplier spreadsheets to the Coal Chute (the coal-chute container in Blob Storage).

Each supplier CSV file is converted to .xlsx (northpoleloader/spreadsheets.py) and uploaded with the same base
name, in the folder of its country: blob/coal-chute/AU/LumpsAndSons_2026-11-27.csv becomes
coal-chute/AU/LumpsAndSons_2026-11-27.xlsx.

Pipeline_IngestCoalChute moves the files out of the container, and the dataflow appends their rows to
BronzeLakehouse.dbo.CoalChute. So the loader doesn't upload a file again just because the container no longer
has it: an upload counts as done when it is recorded in the progress file, and a rerun skips it. --force uploads
every file again, for example to reset the demo after the bronze table is cleared.

The incident file (Chapter 9) isn't part of the normal load. --incident uploads only that file, to the same
folder, when the presenters are ready for it.

Sign-in uses DefaultAzureCredential (your `az login`). The Entra admin has Storage Blob Data Contributor on the
account (infra/main.bicep).
"""

from __future__ import annotations

import argparse
from pathlib import PurePosixPath

from . import spreadsheets
from .common import LoaderError, Stage, log
from .context import LoaderContext
from .manifest import ManifestFile, verify_hash
from .progress import ProgressStore

NAME = "coal"
DESCRIPTION = "Coal supplier spreadsheets: converted to .xlsx and uploaded to the coal-chute container."
DESTINATION = "blob"
TABLE = "coal-chute"
INCIDENT_TABLE = "coal-chute-incidents"


def add_arguments(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--incident", action="store_true",
                        help="Upload only the Chapter 9 incident file (with the new Reindeer Surcharge column) "
                             "to the same folder as the weekly files.")
    parser.add_argument("--force", action="store_true",
                        help="Upload the files again, including the files already recorded as uploaded. The "
                             "pipeline appends every file it finds, so clear BronzeLakehouse.dbo.CoalChute first.")
    parser.add_argument("--dry-run", action="store_true",
                        help="Check the hashes and convert every file, but don't connect to Azure.")


def run(context: LoaderContext, args: argparse.Namespace) -> int:
    table = INCIDENT_TABLE if args.incident else TABLE
    files = context.manifest.files_for(DESTINATION, table)
    if not files:
        if args.incident:
            raise LoaderError("The manifest lists no incident file. Set coal.includeIncidentFile to true in the "
                              "generator config and run the generator again.")
        raise LoaderError(f"The manifest lists no {table} files.")
    if args.dry_run:
        return _dry_run(context, files)
    return _upload(context, files, args.force)


def status(context: LoaderContext) -> None:
    progress = ProgressStore(context.output_directory, _target(context))
    for table in (TABLE, INCIDENT_TABLE):
        files = context.manifest.files_for(DESTINATION, table)
        if not files:
            continue
        uploaded = [f for f in files if progress.is_loaded(f)]
        label = NAME if table == TABLE else f"{NAME} --incident"
        log(f"  {label}: {len(uploaded)} of {len(files)} files uploaded to {_target(context)}")
        for file in files:
            log(f"    {'uploaded' if progress.is_loaded(file) else 'pending '}  {file.path}")


def check(context: LoaderContext, args: argparse.Namespace) -> str:
    """Lists the container. Writes nothing, so it can't prove the upload permission."""
    import openpyxl  # noqa: F401 (the conversion needs it)
    from azure.identity import DefaultAzureCredential
    from azure.storage.blob import BlobServiceClient

    outputs = context.outputs
    endpoint = outputs.require("storageBlobEndpoint")
    container_name = outputs.require("coalChuteContainerName")
    credential = DefaultAzureCredential()
    try:
        with BlobServiceClient(endpoint, credential=credential) as service:
            container = service.get_container_client(container_name)
            if not container.exists():
                raise LoaderError(f"The container {container_name} doesn't exist at {endpoint}.")
            blobs = sum(1 for _ in container.list_blobs())
    finally:
        credential.close()
    return f"listed {container_name} ({blobs} blob(s) in it now)"


def blob_name(file: ManifestFile) -> str:
    """The path below the table's folder, as .xlsx: blob/coal-chute/AU/X.csv becomes AU/X.xlsx. The incident
    file goes to the same country folder as the weekly files."""
    relative = PurePosixPath(file.path).relative_to(PurePosixPath(DESTINATION) / file.table)
    return str(relative.with_name(spreadsheets.xlsx_name(relative.name)))


def _target(context: LoaderContext) -> str:
    outputs = context.outputs
    return f"blob:{outputs.require('storageBlobEndpoint')}{outputs.require('coalChuteContainerName')}"


def _convert(context: LoaderContext, file: ManifestFile) -> bytes:
    verify_hash(context.manifest, file)
    return spreadsheets.convert(context.manifest.full_path(file).read_bytes(), file.path)


def _dry_run(context: LoaderContext, files: list[ManifestFile]) -> int:
    with Stage(f"{files[0].table} (dry run, nothing is uploaded)"):
        for file in files:
            content = _convert(context, file)
            log(f"  {file.path}: {file.rows:,} rows -> {blob_name(file)} ({len(content):,} bytes)")
    return 0


def _upload(context: LoaderContext, files: list[ManifestFile], force: bool) -> int:
    # Imported here, so --dry-run and status work without the Azure packages.
    from azure.identity import DefaultAzureCredential
    from azure.storage.blob import BlobServiceClient, ContentSettings

    outputs = context.outputs
    endpoint = outputs.require("storageBlobEndpoint")
    container_name = outputs.require("coalChuteContainerName")
    progress = ProgressStore(context.output_directory, _target(context))
    if force:
        progress.clear(files)

    pending_files = [f for f in files if not progress.is_loaded(f)]
    log(f"  {len(files) - len(pending_files)} of {len(files)} files already uploaded. "
        f"{len(pending_files)} to upload to {container_name} at {endpoint}")
    if not pending_files:
        return 0

    credential = DefaultAzureCredential()
    try:
        with BlobServiceClient(endpoint, credential=credential) as service:
            container = service.get_container_client(container_name)
            # Fails fast on a wrong name or missing access, before any uploads.
            if not container.exists():
                raise LoaderError(f"The container {container_name} doesn't exist at {endpoint}.")
            with Stage(files[0].table):
                for file in pending_files:
                    name = blob_name(file)
                    container.upload_blob(
                        name, _convert(context, file), overwrite=True,
                        content_settings=ContentSettings(content_type=spreadsheets.XLSX_CONTENT_TYPE),
                        metadata={"sourcesha256": file.sha256})
                    progress.mark_loaded(file, 1)
                    log(f"  {file.path} -> {container_name}/{name}")
    finally:
        credential.close()
    return 0
