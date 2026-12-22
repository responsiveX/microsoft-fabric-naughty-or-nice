"""The SQL loader against a real LocalDB database, signed in with Windows authentication instead of an Entra token.
Skipped when LocalDB or the ODBC Driver 18 isn't installed."""

from __future__ import annotations

import uuid
from typing import Any, Iterator

import pytest

import northpoleloader.sql as sql_loader
from conftest import OutputFolder
from northpoleloader.context import LoaderContext

pyodbc = pytest.importorskip("pyodbc")

SERVER = r"(localdb)\MSSQLLocalDB"
BASE = f"Driver={{ODBC Driver 18 for SQL Server}};Server={SERVER};Trusted_Connection=yes;TrustServerCertificate=yes"
DATABASE = "NorthPoleLoaderTest"

HEADERS = {
    "Region": ["CountryCode", "RegionCode", "RegionName", "RegionType", "DeliveryOrder", "TimeZone",
               "UtcOffsetChristmasEve"],
    "City": ["CityId", "CountryCode", "RegionCode", "CityName", "Latitude", "Longitude"],
    "Household": ["HouseholdId", "FamilyName", "StreetAddress", "CityId", "CountryCode", "RegionCode", "Postcode",
                  "ChildCount"],
    "Child": ["ChildId", "HouseholdId", "FirstName", "LastName", "PreferredName", "DateOfBirth", "Gender"],
}


def gid(number: int, kind: int) -> str:
    return str(uuid.UUID(int=(kind << 64) + number))


REGIONS = [["AU", "TAS", "Tasmania", "State", "1", "Australia/Hobart", "+11:00"],
           ["AU", "ACT", "Australian Capital Territory", "Territory", "2", "Australia/Sydney", "+11:00"]]
CITIES = [[gid(1, 1), "AU", "TAS", "Hobart", "-42.88214", "147.32720"],
          [gid(2, 1), "AU", "TAS", "Launceston", "-41.43320", "147.14410"],
          [gid(3, 1), "AU", "ACT", "Canberra", "-35.28090", "149.13000"]]
HOUSEHOLDS = [[gid(h, 2), f"Family{h}", f"{h} Holly Lane", CITIES[h % 3][0], "AU", CITIES[h % 3][2],
               f"{7000 + h:04d}", "2"] for h in range(1, 51)]
CHILDREN = [[gid(c, 3), HOUSEHOLDS[c // 2][0], f"First{c}", HOUSEHOLDS[c // 2][1], "" if c % 3 else f"Pref{c}",
             f"2015-{1 + c % 12:02d}-{1 + c % 28:02d}", "Female" if c % 2 else "Male"] for c in range(100)]


@pytest.fixture
def database(monkeypatch: pytest.MonkeyPatch) -> Iterator[Any]:
    try:
        master = pyodbc.connect(BASE + ";Database=master", autocommit=True, timeout=30)
    except pyodbc.Error as error:
        pytest.skip(f"LocalDB isn't available: {error}")
    drop = (f"IF DB_ID('{DATABASE}') IS NOT NULL BEGIN ALTER DATABASE [{DATABASE}] SET SINGLE_USER WITH "
            f"ROLLBACK IMMEDIATE; DROP DATABASE [{DATABASE}]; END")
    master.execute(drop)
    master.execute(f"CREATE DATABASE [{DATABASE}]")

    def connect(server: str, database: str) -> Any:
        assert (server, database) == ("sqlfake.database.windows.net", "northpoletest")
        return pyodbc.connect(BASE + f";Database={DATABASE}", autocommit=True)

    monkeypatch.setattr(sql_loader, "_connect", connect)
    yield lambda: pyodbc.connect(BASE + f";Database={DATABASE}", autocommit=True)
    pyodbc.pooling = False
    master.execute(drop)
    master.close()


@pytest.fixture
def registry(output: OutputFolder) -> OutputFolder:
    output.add_csv("sql", "Region", "sql/Region.csv", HEADERS["Region"], REGIONS)
    output.add_csv("sql", "City", "sql/City.csv", HEADERS["City"], CITIES)
    output.add_csv("sql", "Household", "sql/Household/part-00001.csv", HEADERS["Household"], HOUSEHOLDS[:30])
    output.add_csv("sql", "Household", "sql/Household/part-00002.csv", HEADERS["Household"], HOUSEHOLDS[30:])
    output.add_csv("sql", "Child", "sql/Child/part-00001.csv", HEADERS["Child"], CHILDREN[:40])
    output.add_csv("sql", "Child", "sql/Child/part-00002.csv", HEADERS["Child"], CHILDREN[40:80])
    output.add_csv("sql", "Child", "sql/Child/part-00003.csv", HEADERS["Child"], CHILDREN[80:])
    output.totals.update({"Region": 2, "City": 3, "Household": 50, "Child": 100})
    output.save()
    return output


def count(connect: Any, table: str) -> int:
    with connect() as connection:
        return connection.execute(f"SELECT COUNT(*) FROM {table}").fetchval()


def load(registry: OutputFolder, *arguments: str) -> int:
    return registry.run("sql", "--batch-size", "10", *arguments)


def test_dry_run(registry: OutputFolder) -> None:
    assert registry.run("sql", "--dry-run") == 0
    registry.totals["Child"] = 99
    registry.save()
    assert registry.run("sql", "--dry-run") == 1


def test_bad_part_rolls_back_and_a_rerun_finishes(registry: OutputFolder, database: Any) -> None:
    bad = [row[:] for row in CHILDREN[40:80]]
    bad[25][5] = "2015-13-45"  # Not a date: the part fails after its first two batches.
    registry.add_csv("sql", "Child", "sql/Child/part-00002.csv", HEADERS["Child"], bad)
    registry.save()
    assert load(registry) == 1
    assert count(database, "dbo.Child") == 40 and count(database, "etl.LoadProgress") == 5

    registry.add_csv("sql", "Child", "sql/Child/part-00002.csv", HEADERS["Child"], CHILDREN[40:80])
    registry.save()
    assert load(registry) == 0
    assert [count(database, f"dbo.{t}") for t in ("Region", "City", "Household", "Child")] == [2, 3, 50, 100]
    with database() as connection:
        assert connection.execute("SELECT COUNT(*) FROM sys.key_constraints WHERE type = 'PK'").fetchval() == 5
        assert connection.execute("SELECT COUNT(*) FROM sys.foreign_keys WHERE is_not_trusted = 0").fetchval() == 4
        assert connection.execute("SELECT COUNT(*) FROM dbo.Child WHERE PreferredName IS NULL").fetchval() == \
            sum(1 for c in CHILDREN if c[4] == "")
        latitude, city_id = connection.execute(
            "SELECT Latitude, CityId FROM dbo.City WHERE CityName = 'Hobart'").fetchone()
        assert str(latitude) == "-42.88214" and str(city_id).lower() == CITIES[0][0]
        assert str(connection.execute("SELECT DateOfBirth FROM dbo.Child WHERE ChildId = ?",
                                      CHILDREN[7][0]).fetchval()) == CHILDREN[7][5]
    assert load(registry) == 0 and count(database, "dbo.Child") == 100  # Nothing left to load.


def test_another_run_stops_until_reset(registry: OutputFolder, database: Any) -> None:
    assert load(registry) == 0
    registry.add_csv("sql", "Region", "sql/Region.csv", HEADERS["Region"],
                     [r[:2] + [r[2] + " "] + r[3:] for r in REGIONS])
    registry.save()
    assert load(registry) == 1
    assert load(registry, "--reset") == 0
    assert count(database, "dbo.Child") == 100 and count(database, "etl.LoadProgress") == 7
    with database() as connection:
        assert connection.execute("SELECT RegionName FROM dbo.Region WHERE RegionCode = 'TAS'").fetchval() \
            == "Tasmania "


def test_pending_part_with_keys_in_place_stops(registry: OutputFolder, database: Any) -> None:
    assert load(registry) == 0
    with database() as connection:
        connection.execute("DELETE FROM etl.LoadProgress WHERE FilePath = 'sql/Child/part-00003.csv'")
    assert load(registry) == 1 and count(database, "dbo.Child") == 100


def test_check_reports_permission_and_progress(registry: OutputFolder, database: Any) -> None:
    context = LoaderContext(registry.root, "rg", "main")
    assert "can create tables; 0 part(s) in etl.LoadProgress, keys not added" in sql_loader.check(context, None)
    assert load(registry) == 0
    assert "7 part(s) in etl.LoadProgress, keys added" in sql_loader.check(context, None)
