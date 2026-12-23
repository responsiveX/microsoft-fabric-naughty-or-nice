"""The lakehouse loader against a local Delta table, and the Fabric name lookup against a fake API."""

from __future__ import annotations

import decimal
import io
import json
import uuid
from pathlib import Path
from typing import Any

import pytest
from deltalake import DeltaTable, write_deltalake

import northpoleloader.lakehouse as lakehouse
from conftest import FakeSyncCredential, OutputFolder

HEADER = ["ChildId", "ScoringYear", "StartingScore", "CurrentScore", "ScoreDeltaYearToDate", "ListPlacement",
          "ProjectedOutcome", "CoalLumps", "IsOnTheBubble", "AgeAtChristmasEve", "ScoreAsOf"]
PART_1 = "lakehouse/CurrentNiceScore/part-00001.csv"
PART_2 = "lakehouse/CurrentNiceScore/part-00002.csv"


def row(number: int, current: str = "73.16", start: str = "76.32") -> list[str]:
    score = decimal.Decimal(current)
    nice = score >= 50
    return [str(uuid.UUID(int=number)), "2026", start, current, str(score - decimal.Decimal(start)),
            "Nice" if nice else "Naughty", "Under the Tree" if nice else "A Single Lump", "0" if nice else "1",
            "true" if 45 <= score <= 55 else "false", str(number % 13), "2026-12-01T00:00:00Z"]


SECOND = [row(7, "49.99", "100.00"), row(8, "0.00", "3.16"), row(9, "100.00", "95.00"), row(10),
          row(11, "45.00", "60.01")]


@pytest.fixture
def scores(output: OutputFolder) -> OutputFolder:
    output.add_csv("lakehouse", "CurrentNiceScore", PART_1, HEADER, [row(n) for n in range(7)])
    output.add_csv("lakehouse", "CurrentNiceScore", PART_2, HEADER, SECOND)
    output.totals["CurrentNiceScore"] = 12
    output.save()
    return output


@pytest.fixture
def table(tmp_path: Path, monkeypatch: pytest.MonkeyPatch) -> Path:
    path = tmp_path / "onelake" / "Tables" / "dbo" / "CurrentNiceScore"
    monkeypatch.setattr(lakehouse, "resolve_target",
                        lambda workspace, name: lakehouse.Target(str(path), {}, f"{name} in {workspace}"))
    return path


def version(path: Path) -> int:
    return DeltaTable(str(path)).version()


def rows(path: Path) -> dict[str, dict[str, Any]]:
    return {r["ChildId"]: r for r in DeltaTable(str(path)).to_pyarrow_table().to_pylist()}


def test_dry_run(scores: OutputFolder) -> None:
    assert scores.run("lakehouse", "--dry-run") == 0


def test_load_matches_the_seed_notebook_schema(scores: OutputFolder, table: Path) -> None:
    assert scores.run("lakehouse") == 0
    delta = DeltaTable(str(table))
    fields = json.loads(delta.schema().to_json())["fields"]
    assert [(f["name"], f["type"], f["nullable"]) for f in fields] == [
        ("ChildId", "string", False), ("ScoringYear", "integer", False), ("StartingScore", "decimal(5,2)", False),
        ("CurrentScore", "decimal(5,2)", False), ("ScoreDeltaYearToDate", "decimal(6,2)", False),
        ("ListPlacement", "string", False), ("ProjectedOutcome", "string", False), ("CoalLumps", "integer", False),
        ("IsOnTheBubble", "boolean", False), ("AgeAtChristmasEve", "integer", False),
        ("ScoreAsOf", "timestamp", False)]
    protocol = delta.protocol()
    assert (protocol.min_reader_version, protocol.min_writer_version) == (1, 2)
    loaded = rows(table)
    assert len(loaded) == 12
    bubble = loaded[str(uuid.UUID(int=7))]
    assert bubble["CurrentScore"] == decimal.Decimal("49.99") and bubble["IsOnTheBubble"] is True
    assert bubble["ScoreDeltaYearToDate"] == decimal.Decimal("-50.01") and bubble["ListPlacement"] == "Naughty"
    assert bubble["ScoreAsOf"].isoformat() == "2026-12-01T00:00:00+00:00"


def test_rerun_keeps_real_time_updates_until_force(scores: OutputFolder, table: Path) -> None:
    assert scores.run("lakehouse") == 0
    assert scores.run("lakehouse") == 0 and version(table) == 0
    first = str(uuid.UUID(int=0))
    DeltaTable(str(table)).update(predicate=f"ChildId = '{first}'",
                                  updates={"CurrentScore": "CAST(10.00 AS DECIMAL(5,2))"})
    assert scores.run("lakehouse") == 0 and rows(table)[first]["CurrentScore"] == decimal.Decimal("10.00")
    assert scores.run("lakehouse", "--force") == 0 and rows(table)[first]["CurrentScore"] == decimal.Decimal("73.16")


def test_table_written_by_something_else_is_overwritten(scores: OutputFolder, table: Path) -> None:
    assert scores.run("lakehouse") == 0
    write_deltalake(str(table), DeltaTable(str(table)).to_pyarrow_table().slice(0, 3), mode="overwrite")
    assert scores.run("lakehouse") == 0 and DeltaTable(str(table)).count() == 12


def test_bad_data_leaves_the_table_unchanged(scores: OutputFolder, table: Path) -> None:
    assert scores.run("lakehouse") == 0
    empty_score = row(11, "45.00", "60.01")
    empty_score[3] = ""
    scores.add_csv("lakehouse", "CurrentNiceScore", PART_2, HEADER, SECOND[:-1] + [empty_score])
    scores.save()
    assert scores.run("lakehouse") == 1 and version(table) == 0

    scores.add_csv("lakehouse", "CurrentNiceScore", PART_2, HEADER, SECOND)
    scores.files[1]["rows"] += 1
    scores.totals["CurrentNiceScore"] = 13
    scores.save()
    assert scores.run("lakehouse", "--force") == 1 and version(table) == 0


def test_new_generator_run_loads(scores: OutputFolder, table: Path) -> None:
    assert scores.run("lakehouse") == 0
    scores.add_csv("lakehouse", "CurrentNiceScore", PART_2, HEADER, SECOND[:4])
    scores.totals["CurrentNiceScore"] = 11
    scores.save()
    assert scores.run("lakehouse") == 0 and version(table) == 1 and DeltaTable(str(table)).count() == 11


WORKSPACE_ID = "11111111-1111-1111-1111-111111111111"
LAKEHOUSE_ID = "22222222-2222-2222-2222-222222222222"
PAGES = {
    "https://api.fabric.microsoft.com/v1/workspaces": {
        "value": [{"displayName": "Other", "id": "w0"}], "continuationToken": "abc=="},
    "https://api.fabric.microsoft.com/v1/workspaces?continuationToken=abc%3D%3D": {
        "value": [{"displayName": "North Pole DataWorks", "id": WORKSPACE_ID}]},
    f"https://api.fabric.microsoft.com/v1/workspaces/{WORKSPACE_ID}/lakehouses": {
        "value": [{"displayName": "BronzeLakehouse", "id": "b"}, {"displayName": "SilverLakehouse", "id": LAKEHOUSE_ID}]},
}


class Response(io.BytesIO):
    def __enter__(self) -> Response:
        return self

    def __exit__(self, *exc: object) -> None:
        return None


@pytest.fixture
def fabric_api(monkeypatch: pytest.MonkeyPatch) -> list[str]:
    requested: list[str] = []

    def urlopen(request: Any, timeout: int) -> Response:
        requested.append(request.full_url)
        assert request.headers["Authorization"] == "Bearer token-https://api.fabric.microsoft.com/.default"
        return Response(json.dumps(PAGES[request.full_url]).encode())

    monkeypatch.setattr(lakehouse.urllib.request, "urlopen", urlopen)
    monkeypatch.setattr("azure.identity.DefaultAzureCredential", FakeSyncCredential)
    return requested


def test_name_lookup_follows_pages_and_accepts_ids(fabric_api: list[str]) -> None:
    target = lakehouse.resolve_target("North Pole DataWorks", "SilverLakehouse")
    assert target.uri == (f"abfss://{WORKSPACE_ID}@onelake.dfs.fabric.microsoft.com/{LAKEHOUSE_ID}"
                          "/Tables/dbo/CurrentNiceScore")
    assert target.storage_options == {"bearer_token": "token-https://storage.azure.com/.default",
                                      "use_fabric_endpoint": "true"}
    fabric_api.clear()
    assert lakehouse.resolve_target(WORKSPACE_ID, "SilverLakehouse").uri == target.uri
    assert len(fabric_api) == 1  # Only the lakehouse lookup.


def test_missing_lakehouse_names_the_ones_found(fabric_api: list[str]) -> None:
    with pytest.raises(Exception, match="Found: BronzeLakehouse, SilverLakehouse"):
        lakehouse.resolve_target("North Pole DataWorks", "GoldLakehouse")
