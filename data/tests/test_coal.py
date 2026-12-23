"""The coal spreadsheets: conversion against the samples, and the upload against a fake Blob client."""

from __future__ import annotations

import csv
import io
from pathlib import Path
from typing import Any

import pytest
from openpyxl import load_workbook

from conftest import SAMPLES, FakeSyncCredential, OutputFolder
from northpoleloader.spreadsheets import convert

DECIMALS = {"0": 0, "0.0": 1, "0.00": 2}


def sheet_contents(source: Path | bytes) -> Any:
    book = load_workbook(io.BytesIO(source) if isinstance(source, bytes) else source)
    sheet = book.active
    return sheet.title, book.properties.creator, [
        [(c.value, c.data_type, c.number_format) for c in row] for row in sheet.iter_rows()]


def to_csv(xlsx: Path) -> bytes:
    """Rebuilds the generator's CSV text from a sample spreadsheet."""
    buffer = io.StringIO()
    writer = csv.writer(buffer, lineterminator="\n")
    for row in load_workbook(xlsx).active.iter_rows():
        writer.writerow([c.value if c.data_type == "s" else f"{c.value:.{DECIMALS[c.number_format]}f}" for c in row])
    return buffer.getvalue().encode("utf-8")


@pytest.fixture
def coal(output: OutputFolder) -> OutputFolder:
    for table in ("coal-chute", "coal-chute-incidents"):
        for xlsx in sorted((SAMPLES / table).rglob("*.xlsx")):
            content = to_csv(xlsx)
            path = f"blob/{table}/{xlsx.relative_to(SAMPLES / table).with_suffix('.csv').as_posix()}"
            output.add("blob", table, path, content, content.count(b"\n") - 1)
    output.save()
    return output


def weekly(output: OutputFolder) -> list[dict[str, Any]]:
    return [f for f in output.files if f["table"] == "coal-chute"]


def test_conversion_matches_every_sample(coal: OutputFolder) -> None:
    assert len(coal.files) == 19
    for file in coal.files:
        sample = SAMPLES / file["path"].removeprefix("blob/").replace(".csv", ".xlsx")
        assert sheet_contents(convert((coal.root / file["path"]).read_bytes(), file["path"])) == \
            sheet_contents(sample), file["path"]


def test_dry_runs(coal: OutputFolder) -> None:
    assert coal.run("coal", "--dry-run") == 0
    assert coal.run("coal", "--incident", "--dry-run") == 0


class FakeContainer:
    def __init__(self) -> None:
        self.uploads: list[tuple[str, str]] = []
        self.stop_after: int | None = None

    def exists(self) -> bool:
        return True

    def list_blobs(self) -> list[str]:
        return ["AU/old.xlsx"]

    def upload_blob(self, name: str, data: bytes, overwrite: bool, content_settings: Any,
                    metadata: dict[str, str]) -> None:
        assert overwrite and data[:2] == b"PK"
        assert content_settings.content_type.endswith("spreadsheetml.sheet")
        self.uploads.append((name, metadata["sourcesha256"]))
        if self.stop_after is not None and len(self.uploads) >= self.stop_after:
            raise KeyboardInterrupt


@pytest.fixture
def container(monkeypatch: pytest.MonkeyPatch) -> FakeContainer:
    fake = FakeContainer()

    class Service:
        def __init__(self, endpoint: str, credential: Any):
            assert endpoint == "https://stfake.blob.core.windows.net/"

        def __enter__(self) -> Service:
            return self

        def __exit__(self, *exc: object) -> None:
            return None

        def get_container_client(self, name: str) -> FakeContainer:
            assert name == "coal-chute"
            return fake

    monkeypatch.setattr("azure.storage.blob.BlobServiceClient", Service)
    monkeypatch.setattr("azure.identity.DefaultAzureCredential", FakeSyncCredential)
    return fake


def test_stop_and_rerun_uploads_the_rest_once(coal: OutputFolder, container: FakeContainer) -> None:
    container.stop_after = 5
    assert coal.run("coal") == 130
    container.stop_after = None
    container.uploads.clear()
    assert coal.run("coal") == 0
    assert len(container.uploads) == len(weekly(coal)) - 4  # The 5th upload stopped before it was recorded.
    container.uploads.clear()
    assert coal.run("coal") == 0 and container.uploads == []  # The pipeline empties the container; no re-upload.


def test_force_uploads_every_weekly_file(coal: OutputFolder, container: FakeContainer) -> None:
    assert coal.run("coal") == 0
    container.uploads.clear()
    assert coal.run("coal", "--force") == 0
    assert sorted(name for name, _ in container.uploads) == sorted(
        f"AU/{Path(f['path']).stem}.xlsx" for f in weekly(coal))
    assert {sha for _, sha in container.uploads} == {f["sha256"] for f in weekly(coal)}


def test_incident_uploads_only_the_incident_file(coal: OutputFolder, container: FakeContainer) -> None:
    assert coal.run("coal", "--incident") == 0
    assert [name for name, _ in container.uploads] == ["AU/Scuttlebutt_2026-12-04.xlsx"]


def test_hash_mismatch_stops_the_upload(coal: OutputFolder, container: FakeContainer) -> None:
    coal.files[0]["sha256"] = "0" * 64
    coal.save()
    assert coal.run("coal") == 1 and container.uploads == []


def test_check_lists_the_container(container: FakeContainer) -> None:
    import northpoleloader.coal as coal_loader
    from northpoleloader.context import LoaderContext

    assert coal_loader.check(LoaderContext(SAMPLES, "rg", "main"), None) == "listed coal-chute (1 blob(s) in it now)"
