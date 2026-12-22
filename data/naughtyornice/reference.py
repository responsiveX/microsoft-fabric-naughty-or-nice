"""Reads the committed reference lists in data/reference."""

from __future__ import annotations

import csv
from dataclasses import dataclass
from pathlib import Path

import numpy as np


def read_csv(path: Path) -> list[dict[str, str]]:
    with open(path, encoding="utf-8", newline="") as handle:
        return list(csv.DictReader(handle))


@dataclass
class NameList:
    names: list[str]
    weights: np.ndarray  # normalized probabilities

    @classmethod
    def load(cls, path: Path) -> "NameList":
        rows = read_csv(path)
        weights = np.array([float(r["Weight"]) for r in rows])
        return cls([r["Name"] for r in rows], weights / weights.sum())

    def index_of(self, name: str) -> int:
        return self.names.index(name)


@dataclass
class ReferenceData:
    regions: list[dict[str, str]]
    cities: list[dict[str, str]]
    male: NameList
    female: NameList
    surnames: NameList
    diminutives: list[dict[str, str]]
    street_names: list[str]

    @classmethod
    def load(cls, folder: Path) -> "ReferenceData":
        regions = sorted(read_csv(folder / "Regions.csv"), key=lambda r: int(r["DeliveryOrder"]))
        order = {r["RegionCode"]: i for i, r in enumerate(regions)}
        cities = read_csv(folder / "Cities.csv")
        # Stable sort: region delivery order, then the order the cities are listed in the file.
        cities = sorted(cities, key=lambda c: order[c["RegionCode"]])
        return cls(
            regions=regions,
            cities=cities,
            male=NameList.load(folder / "FirstNamesMale.csv"),
            female=NameList.load(folder / "FirstNamesFemale.csv"),
            surnames=NameList.load(folder / "Surnames.csv"),
            diminutives=read_csv(folder / "Diminutives.csv"),
            street_names=[r["Name"] for r in read_csv(folder / "StreetNames.csv")],
        )
