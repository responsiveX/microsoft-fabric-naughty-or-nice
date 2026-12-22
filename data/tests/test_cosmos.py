"""The Great Scroll Archive documents, and the cosmos loader against a fake Cosmos DB container."""

from __future__ import annotations

import json
from typing import Any

import pytest
from azure.cosmos.exceptions import CosmosHttpResponseError, CosmosResourceNotFoundError

import northpoleloader.cosmos as cosmos
from conftest import SAMPLES, FakeAsyncCredential, OutputFolder
from northpoleloader.greatscroll import COLUMNS, read_documents

SAMPLE = json.loads((SAMPLES / "GreatScrollArchive-sample.json").read_text(encoding="utf-8"))


def to_rows(document: dict[str, Any]) -> list[list[str]]:
    return [[document["childId"], str(o["year"]), str(o["ageAtChristmas"]), f"{o['startingScore']:.2f}",
             f"{o['finalScore']:.2f}", f"{o['scoreDelta']:.2f}", o["listPlacement"], o["outcome"],
             str(o["coalLumps"]), "true" if o["wasOnTheBubble"] else "false", o["santasNotes"] or ""]
            for o in document["yearlyOutcomes"]]


@pytest.fixture
def scroll(output: OutputFolder) -> OutputFolder:
    """The sample documents as two part files. A child's rows never span parts."""
    half = len(SAMPLE) // 2
    for number, documents in enumerate([SAMPLE[:half], SAMPLE[half:]], start=1):
        output.add_csv("cosmos", "GreatScrollArchive", f"cosmos/GreatScrollArchive/part-{number:05d}.csv",
                       COLUMNS, [row for document in documents for row in to_rows(document)])
    output.totals["GreatScrollArchive (documents)"] = len(SAMPLE)
    output.save()
    return output


class FakeContainer:
    def __init__(self) -> None:
        self.items: dict[str, dict[str, Any]] = {}
        self.throttle: set[str] = set()     # IDs that get one 429 before the upsert succeeds.
        self.fail_after: int | None = None  # Stop the run (as Ctrl+C would) after this many upserts.
        self.upserts = 0

    async def read(self) -> dict[str, Any]:
        return {}

    async def upsert_item(self, document: dict[str, Any]) -> None:
        if document["id"] in self.throttle:
            self.throttle.discard(document["id"])
            raise CosmosHttpResponseError(status_code=429, message="Request rate is large")
        if self.fail_after is not None and self.upserts >= self.fail_after:
            raise KeyboardInterrupt
        assert document["id"] == document["childId"]
        self.items[document["id"]] = document
        self.upserts += 1

    async def delete_item(self, item: str, partition_key: str) -> None:
        if item not in self.items:
            raise CosmosResourceNotFoundError(status_code=404, message="Not found")
        assert self.items[item]["childId"] == partition_key
        del self.items[item]


@pytest.fixture
def container(monkeypatch: pytest.MonkeyPatch) -> FakeContainer:
    fake = FakeContainer()

    class Database:
        def get_container_client(self, name: str) -> FakeContainer:
            assert name == "GreatScrollArchive"
            return fake

    class Client:
        def __init__(self, endpoint: str, credential: Any):
            assert endpoint == "https://cosmos-fake.documents.azure.com:443/"

        async def __aenter__(self) -> Client:
            return self

        async def __aexit__(self, *exc: object) -> None:
            return None

        def get_database_client(self, name: str) -> Database:
            assert name == "NorthPole"
            return Database()

    monkeypatch.setattr("azure.cosmos.aio.CosmosClient", Client)
    monkeypatch.setattr("azure.identity.aio.DefaultAzureCredential", FakeAsyncCredential)
    monkeypatch.setattr(cosmos, "_backoff_seconds", lambda error, attempt: 0)
    return fake


def test_documents_match_the_sample(scroll: OutputFolder) -> None:
    built = [d for f in scroll.files for d in read_documents(scroll.root / f["path"], "AU")]
    assert json.dumps(built, sort_keys=True) == json.dumps(SAMPLE, sort_keys=True)


def test_dry_run_checks_the_document_total(scroll: OutputFolder) -> None:
    assert scroll.run("cosmos", "--dry-run") == 0
    scroll.totals["GreatScrollArchive (documents)"] += 1
    scroll.save()
    assert scroll.run("cosmos", "--dry-run") == 1


def test_changed_file_fails_the_hash_check(scroll: OutputFolder) -> None:
    path = scroll.root / scroll.files[1]["path"]
    path.write_bytes(path.read_bytes().replace(b"Nice", b"Naughty", 1))
    assert scroll.run("cosmos", "--dry-run") == 1


def test_split_child_is_rejected(tmp_path: Any, scroll: OutputFolder) -> None:
    lines = (scroll.root / scroll.files[0]["path"]).read_text(encoding="utf-8").splitlines()
    broken = tmp_path / "broken.csv"
    broken.write_text("\n".join([lines[0], lines[1], lines[-1], *lines[2:-1]]) + "\n", encoding="utf-8")
    with pytest.raises(Exception, match="aren't together"):
        list(read_documents(broken, "AU"))


def test_missing_manifest_fails_cleanly(output: OutputFolder) -> None:
    assert output.run("cosmos", "--dry-run") == 1


def test_load_retries_throttling_and_a_rerun_skips(scroll: OutputFolder, container: FakeContainer) -> None:
    container.throttle = {SAMPLE[0]["childId"], SAMPLE[-1]["childId"]}
    assert scroll.run("cosmos") == 0
    assert sorted(container.items) == sorted(d["id"] for d in SAMPLE)
    assert all(container.items[d["id"]] == d for d in SAMPLE)
    upserts = container.upserts
    assert scroll.run("cosmos") == 0 and container.upserts == upserts
    assert scroll.run("cosmos", "--force") == 0 and container.upserts == 2 * upserts


def test_stop_part_way_then_rerun_loads_the_rest(scroll: OutputFolder, container: FakeContainer) -> None:
    first_part = sum(1 for _ in read_documents(scroll.root / scroll.files[0]["path"], "AU"))
    container.fail_after = first_part + 3
    assert scroll.run("cosmos", "--concurrency", "1") == 130
    container.fail_after = None
    container.upserts = 0
    assert scroll.run("cosmos") == 0
    assert container.upserts == len(SAMPLE) - first_part  # Only the unfinished part loads again.
    assert len(container.items) == len(SAMPLE)


def test_delete_removes_the_documents_of_the_folder(scroll: OutputFolder, container: FakeContainer) -> None:
    assert scroll.run("cosmos") == 0
    container.items["someone-else"] = {"id": "someone-else", "childId": "someone-else"}
    del container.items[SAMPLE[0]["id"]]  # Already gone: the delete carries on.
    assert scroll.run("cosmos", "--delete") == 0
    assert list(container.items) == ["someone-else"]
    container.upserts = 0
    assert scroll.run("cosmos") == 0 and container.upserts == len(SAMPLE)  # The parts are pending again.


@pytest.fixture
def throughput(monkeypatch: pytest.MonkeyPatch) -> list[int]:
    """A fake `az cosmosdb sql container throughput`. Returns the values that were set."""
    state = {"maximum": 4000}
    updates: list[int] = []

    def fake_az(*arguments: str, what: str) -> Any:
        assert "--account-name" in arguments and "cosmos-fake" in arguments
        if "update" in arguments:
            state["maximum"] = int(arguments[arguments.index("--max-throughput") + 1])
            updates.append(state["maximum"])
        return state["maximum"]

    monkeypatch.setattr(cosmos, "az", fake_az)
    return updates


def test_max_throughput_is_set_back_after_the_load(scroll: OutputFolder, container: FakeContainer,
                                                   throughput: list[int]) -> None:
    assert scroll.run("cosmos", "--resource-group", "rg-test", "--max-throughput", "40000") == 0
    assert throughput == [40000, 4000]


def test_max_throughput_is_set_back_after_a_stop(scroll: OutputFolder, container: FakeContainer,
                                                 throughput: list[int]) -> None:
    container.fail_after = 5
    assert scroll.run("cosmos", "--resource-group", "rg-test", "--max-throughput", "40000") == 130
    assert throughput == [40000, 4000]


def test_check_reads_the_container_and_throughput(container: FakeContainer, throughput: list[int]) -> None:
    from northpoleloader.context import LoaderContext

    context = LoaderContext(SAMPLES, "rg-test", "main")
    assert cosmos.check(context, None) == "read NorthPole/GreatScrollArchive; autoscale maximum 4,000 RU/s"
    assert throughput == []
