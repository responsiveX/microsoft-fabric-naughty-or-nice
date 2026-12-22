"""Shared test helpers for the loader. The tests need no Azure resources: they fake the Azure clients and the
resource names. The SQL tests use LocalDB and are skipped without it."""

from __future__ import annotations

import csv
import hashlib
import io
import json
import sys
from pathlib import Path
from typing import Any, Iterable

import pytest

DATA = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(DATA))

import northpoleloader.context as context_module  # noqa: E402
from northpoleloader.__main__ import main  # noqa: E402
from northpoleloader.targets import DeploymentOutputs  # noqa: E402

SAMPLES = DATA / "samples"

FAKE_OUTPUTS = {
    "cosmosAccountName": "cosmos-fake",
    "cosmosAccountEndpoint": "https://cosmos-fake.documents.azure.com:443/",
    "cosmosDatabaseName": "NorthPole",
    "cosmosContainerName": "GreatScrollArchive",
    "storageBlobEndpoint": "https://stfake.blob.core.windows.net/",
    "coalChuteContainerName": "coal-chute",
    "sqlServerFqdn": "sqlfake.database.windows.net",
    "sqlDatabaseName": "northpoletest",
}


class OutputFolder:
    """A generator output folder: files plus manifest.json."""

    def __init__(self, root: Path):
        self.root = root
        self.files: list[dict[str, Any]] = []
        self.totals: dict[str, int] = {}

    def add(self, destination: str, table: str, path: str, content: bytes, rows: int) -> dict[str, Any]:
        (self.root / path).parent.mkdir(parents=True, exist_ok=True)
        (self.root / path).write_bytes(content)
        record = {"destination": destination, "table": table, "path": path, "rows": rows, "bytes": len(content),
                  "sha256": hashlib.sha256(content).hexdigest()}
        positions = [i for i, f in enumerate(self.files) if f["path"] == path]
        if positions:
            self.files[positions[0]] = record  # Keep the manifest order: the loaders follow it.
        else:
            self.files.append(record)
        return record

    def add_csv(self, destination: str, table: str, path: str, header: list[str],
                rows: Iterable[list[str]]) -> dict[str, Any]:
        rows = list(rows)
        buffer = io.StringIO()
        writer = csv.writer(buffer, lineterminator="\n")
        writer.writerow(header)
        writer.writerows(rows)
        return self.add(destination, table, path, buffer.getvalue().encode("utf-8"), len(rows))

    def save(self) -> None:
        manifest = {"generatedAtUtc": "2026-11-18T00:00:00Z", "configSha256": "test",
                    "config": {"generation": {"countryCode": "AU"}}, "totals": self.totals, "files": self.files}
        self.root.mkdir(parents=True, exist_ok=True)
        (self.root / "manifest.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")

    def run(self, *arguments: str) -> int:
        """Runs the loader on this folder: run("cosmos", "--dry-run")."""
        return main([arguments[0], "--output-directory", str(self.root), *arguments[1:]])


@pytest.fixture
def output(tmp_path: Path) -> OutputFolder:
    return OutputFolder(tmp_path / "output")


@pytest.fixture(autouse=True)
def fake_outputs(monkeypatch: pytest.MonkeyPatch) -> dict[str, str]:
    """No test reads the real parameter file."""
    values = dict(FAKE_OUTPUTS)
    monkeypatch.setattr(context_module, "read_deployment_outputs",
                        lambda group, path: DeploymentOutputs(group, "test.bicepparam", values))
    return values


class FakeSyncCredential:
    def __init__(self, *args: Any, **kwargs: Any):
        pass

    def get_token(self, scope: str) -> Any:
        import types
        return types.SimpleNamespace(token=f"token-{scope}")

    def close(self) -> None:
        pass


class FakeAsyncCredential:
    def __init__(self, *args: Any, **kwargs: Any):
        pass

    async def __aenter__(self) -> FakeAsyncCredential:
        return self

    async def __aexit__(self, *exc: object) -> None:
        return None
