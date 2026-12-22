"""Groups the already-aged children of each city into households without changing the age distribution."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any

import numpy as np

from .geography import Geography
from .randomness import Randomness


@dataclass
class Households:
    household_city: np.ndarray    # city index per household, households in HouseholdId order
    household_size: np.ndarray
    child_household: np.ndarray   # household index per child, children grouped by household (oldest first)
    child_age: np.ndarray         # age on snapshotDate
    child_twin_group: np.ndarray  # -1, or an id shared by twins (and triplets)


def _gap_table(children: dict[str, Any]) -> tuple[list[float], list[tuple[int, int]]]:
    """Cumulative probabilities for: twin, then each non-twin gap range."""
    twin_rate = float(children["twinRate"])
    ranges = []
    weights = []
    for key, weight in children["siblingAgeGapWeights"].items():
        low, _, high = key.partition("-")
        ranges.append((int(low), int(high or low)))
        weights.append(weight)
    weights = np.array(weights) / sum(weights) * (1 - twin_rate)
    cumulative = list(np.cumsum([twin_rate, *weights]))
    cumulative[-1] = 1.0
    return cumulative, ranges


def _form_city(age_counts: np.ndarray, children: dict[str, Any], rng: np.random.Generator,
               gap_cumulative: list[float], gap_ranges: list[tuple[int, int]]) -> list[tuple[list[int], list[int]]]:
    """Returns the city's households as (ages, twin keys). A twin key is the index of the first twin, or -1."""
    max_age = len(age_counts) - 1
    max_span = int(children["maxFamilyAgeSpan"])
    total = int(age_counts.sum())
    only_count = int(np.floor(total * float(children["onlyChildRate"]) + 0.5))
    only_ages = rng.multivariate_hypergeometric(age_counts, only_count)
    households: list[tuple[list[int], list[int]]] = []
    for age, count in enumerate(only_ages):
        households.extend(([age], [-1]) for _ in range(int(count)))

    sizes = sorted(children["familySizeWeights"])
    size_weights = np.array([children["familySizeWeights"][s] for s in sizes])
    size_cumulative = list(np.cumsum(size_weights / size_weights.sum()))
    size_cumulative[-1] = 1.0
    max_size = max(sizes)

    pool = (age_counts - only_ages).tolist()
    remaining = sum(pool)
    families: list[tuple[list[int], list[int]]] = []
    draws: list[float] = []
    pointer = 0

    while remaining > 0:
        if pointer + 8 * max_size > len(draws):
            draws = rng.random(65536).tolist()
            pointer = 0
        u = draws[pointer]; pointer += 1
        size = sizes[-1]
        for s, c in zip(sizes, size_cumulative):
            if u < c:
                size = s
                break
        # Anchor age, weighted by what is left in the pool.
        target = draws[pointer] * remaining; pointer += 1
        anchor = max_age
        running = 0
        for age, count in enumerate(pool):
            running += count
            if target < running:
                anchor = age
                break
        pool[anchor] -= 1
        remaining -= 1
        ages = [anchor]
        twins = [-1]
        while len(ages) < size and remaining > 0:
            u = draws[pointer]; pointer += 1
            base = int(draws[pointer] * len(ages)); pointer += 1
            direction = 1 if draws[pointer] < 0.5 else -1; pointer += 1
            base_age = ages[base]
            if u < gap_cumulative[0]:
                if pool[base_age] > 0:
                    pool[base_age] -= 1
                    remaining -= 1
                    ages.append(base_age)
                    key = twins[base] if twins[base] >= 0 else base
                    twins[base] = key
                    twins.append(key)
                    continue
                gap = 1
            else:
                gap_index = 0
                for i in range(1, len(gap_cumulative)):
                    if u < gap_cumulative[i]:
                        gap_index = i - 1
                        break
                low, high = gap_ranges[gap_index]
                gap = low + int(draws[pointer] * (high - low + 1)); pointer += 1
            wanted = base_age + direction * gap
            if wanted < 0 or wanted > max_age:
                wanted = base_age - direction * gap
            wanted = min(max(wanted, 0), max_age)
            youngest = min(ages)
            oldest = max(ages)
            chosen = -1
            for distance in range(0, max_age + 1):
                for candidate in ((wanted,) if distance == 0 else (wanted - distance * direction,
                                                                   wanted + distance * direction)):
                    if (0 <= candidate <= max_age and pool[candidate] > 0 and candidate not in ages
                            and max(oldest, candidate) - min(youngest, candidate) <= max_span):
                        chosen = candidate
                        break
                if chosen >= 0:
                    break
            if chosen < 0:
                break
            pool[chosen] -= 1
            remaining -= 1
            ages.append(chosen)
            twins.append(-1)
        families.append((ages, twins))

    # A one-child "family" joins an earlier family where it fits, so it doesn't inflate the only-child share.
    kept: list[tuple[list[int], list[int]]] = []
    orphans: list[int] = []
    for ages, twins in families:
        if len(ages) == 1:
            orphans.append(ages[0])
        else:
            kept.append((ages, twins))
    for age in orphans:
        placed = False
        for ages, twins in reversed(kept):
            if (len(ages) < max_size and age not in ages
                    and max(max(ages), age) - min(min(ages), age) <= max_span):
                ages.append(age)
                twins.append(-1)
                placed = True
                break
        if not placed:
            kept.append(([age], [-1]))
    households.extend(kept)
    order = rng.permutation(len(households))
    return [households[i] for i in order]


def build_households(config: dict[str, Any], geography: Geography, randomness: Randomness,
                     log=print) -> Households:
    children = config["children"]
    gap_cumulative, gap_ranges = _gap_table(children)
    household_city: list[int] = []
    household_size: list[int] = []
    child_household: list[int] = []
    child_age: list[int] = []
    child_twin: list[int] = []
    for city in range(len(geography.city_names)):
        rng = randomness.stream(f"families/city/{city}")
        city_households = _form_city(geography.city_age_counts[city], children, rng, gap_cumulative, gap_ranges)
        for ages, twins in city_households:
            index = len(household_size)
            household_city.append(city)
            household_size.append(len(ages))
            # Oldest child first. Twins keep a group id unique across all households.
            for position in sorted(range(len(ages)), key=lambda i: (-ages[i], i)):
                child_household.append(index)
                child_age.append(ages[position])
                child_twin.append(index * 8 + twins[position] if twins[position] >= 0 else -1)
    log(f"  households formed: {len(household_size):,}")
    return Households(
        household_city=np.array(household_city, dtype=np.int32),
        household_size=np.array(household_size, dtype=np.int8),
        child_household=np.array(child_household, dtype=np.int32),
        child_age=np.array(child_age, dtype=np.int8),
        child_twin_group=np.array(child_twin, dtype=np.int64),
    )
