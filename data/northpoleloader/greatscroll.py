"""Builds the Great Scroll Archive documents from the generator's CSV rows.

One document per child. The generator groups each child's rows together and sorts them by Year, and a child's
rows never span two part files, so a part file converts to complete documents on its own. See "Great Scroll
Archive (Cosmos DB)" in data/GenerateDemoData.md for the document shape.
"""

from __future__ import annotations

import csv
from pathlib import Path
from typing import Any, Iterator

from .common import LoaderError

COLUMNS = ["ChildId", "Year", "AgeAtChristmas", "StartingScore", "FinalScore", "ScoreDelta", "ListPlacement",
           "Outcome", "CoalLumps", "WasOnTheBubble", "SantasNotes"]

BOOLEANS = {"true": True, "false": False}


def read_documents(path: Path, country_code: str) -> Iterator[dict[str, Any]]:
    """Yields one document per child, in file order. Holds only one child's rows in memory at a time."""
    with open(path, encoding="utf-8", newline="") as handle:
        reader = csv.reader(handle)
        header = next(reader, None)
        if header != COLUMNS:
            raise LoaderError(f"{path.name} has the columns {header}, not {COLUMNS}.")
        child_id: str | None = None
        outcomes: list[dict[str, Any]] = []
        seen: set[str] = set()
        for line_number, row in enumerate(reader, start=2):
            if row[0] != child_id:
                if child_id is not None:
                    yield build_document(child_id, country_code, outcomes)
                child_id = row[0]
                if child_id in seen:
                    raise LoaderError(f"{path.name} line {line_number}: the rows of child {child_id} aren't "
                                      "together. The loader needs each child's rows in one block.")
                seen.add(child_id)
                outcomes = []
            outcomes.append(_outcome(row, path, line_number))
        if child_id is not None:
            yield build_document(child_id, country_code, outcomes)


def build_document(child_id: str, country_code: str, outcomes: list[dict[str, Any]]) -> dict[str, Any]:
    return {
        "id": child_id,
        "childId": child_id,
        "countryCode": country_code,
        "yearlyOutcomes": sorted(outcomes, key=lambda outcome: outcome["year"]),
    }


def _outcome(row: list[str], path: Path, line_number: int) -> dict[str, Any]:
    try:
        return {
            "year": int(row[1]),
            "ageAtChristmas": int(row[2]),
            "startingScore": float(row[3]),
            "finalScore": float(row[4]),
            "scoreDelta": float(row[5]),
            "listPlacement": row[6],
            "outcome": row[7],
            "coalLumps": int(row[8]),
            "wasOnTheBubble": BOOLEANS[row[9]],
            "santasNotes": row[10] or None,
        }
    except (IndexError, KeyError, ValueError) as error:
        raise LoaderError(f"{path.name} line {line_number}: can't read the row ({error!r}).") from error
