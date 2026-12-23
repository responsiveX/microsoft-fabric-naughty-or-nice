"""Regions (states and territories), cities, and the number of children per city and age."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any

import numpy as np

from .ids import Guids, generate
from .randomness import Randomness
from .reference import ReferenceData

STREET_TYPES = ["Street", "Road", "Avenue", "Crescent", "Court", "Parade", "Close", "Way", "Drive", "Place",
                "Lane", "Terrace"]


def largest_remainder(total: int, weights: np.ndarray) -> np.ndarray:
    """Splits ``total`` into integers proportional to ``weights``. Ties go to the earlier index."""
    weights = np.asarray(weights, dtype=np.float64)
    if total == 0 or weights.sum() == 0:
        return np.zeros(len(weights), dtype=np.int64)
    exact = weights / weights.sum() * total
    counts = np.floor(exact).astype(np.int64)
    short = int(total - counts.sum())
    if short:
        remainders = exact - counts
        order = np.lexsort((np.arange(len(weights)), -remainders))
        counts[order[:short]] += 1
    return counts


@dataclass
class Geography:
    region_codes: list[str]
    region_names: list[str]
    region_children: np.ndarray        # per region, in delivery order
    city_ids: Guids                   # per city
    city_names: list[str]
    city_region: np.ndarray            # region index per city
    city_postcode_from: np.ndarray
    city_postcode_to: np.ndarray
    city_lat: list[str]
    city_long: list[str]
    city_age_counts: np.ndarray       # cities x ages
    regions: list[dict[str, str]]

    def city_index(self, city_name: str, region_code: str) -> int:
        region = self.region_codes.index(region_code)
        for i, name in enumerate(self.city_names):
            if name == city_name and self.city_region[i] == region:
                return i
        raise KeyError(f"City {city_name}, {region_code} is not in the reference list")


def build_geography(config: dict[str, Any], reference: ReferenceData, randomness: Randomness) -> Geography:
    children = config["children"]
    total = int(children["totalChildren"])
    country = str(config["generation"]["countryCode"])
    regions = reference.regions
    region_codes = [r["RegionCode"] for r in regions]

    rng = randomness.stream("geography/states")  # Stream name kept so the output stays the same.
    shares = np.array([float(r["ChildShare"]) for r in regions])
    jitter = float(children["regionShareJitter"])
    if jitter:
        shares = shares * (1 + rng.uniform(-jitter, jitter, len(shares)))
    shares = shares / shares.sum()
    region_children = np.floor(total * shares + 0.5).astype(np.int64)
    remainder_region = region_codes.index("NSW") if "NSW" in region_codes else 0
    region_children[remainder_region] += total - region_children.sum()

    cities = reference.cities
    city_region = np.array([region_codes.index(c["RegionCode"]) for c in cities])
    rng = randomness.stream("geography/cities")
    city_jitter = float(children["cityWeightJitter"])
    weights = np.array([float(c["Weight"]) for c in cities])
    weights = weights * (1 + rng.uniform(-city_jitter, city_jitter, len(weights)))

    city_children = np.zeros(len(cities), dtype=np.int64)
    for region in range(len(regions)):
        members = np.flatnonzero(city_region == region)
        city_children[members] = largest_remainder(int(region_children[region]), weights[members])

    ages = range(children["minAge"], children["maxAge"] + 1)
    age_weights = np.array([children["ageWeights"][a] for a in ages])
    city_age_counts = np.vstack([largest_remainder(int(n), age_weights) for n in city_children])

    return Geography(
        region_codes=region_codes,
        region_names=[r["RegionName"] for r in regions],
        region_children=region_children,
        city_ids=generate(randomness, country, "city", len(cities)),
        city_names=[c["CityName"] for c in cities],
        city_region=city_region,
        city_postcode_from=np.array([int(c["PostcodeFrom"]) for c in cities]),
        city_postcode_to=np.array([int(c["PostcodeTo"]) for c in cities]),
        city_lat=[f"{float(c['Latitude']):.5f}" for c in cities],
        city_long=[f"{float(c['Longitude']):.5f}" for c in cities],
        city_age_counts=city_age_counts,
        regions=regions,
    )
