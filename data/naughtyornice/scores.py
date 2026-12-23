"""The yearly Nice score chain, calibrated to exact list percentages."""

from __future__ import annotations

from dataclasses import dataclass
from typing import Any

import numpy as np

from .geography import largest_remainder
from .people import Registry, date_parts
from .randomness import Randomness

# Default band shares from the plan (coal bands sum to 6%, bubble bands to 10%).
BASE_SHARES = np.array([0.005, 0.015, 0.020, 0.020, 0.080, 0.100, 0.300, 0.335, 0.125])
BASE_COAL = 0.06

OUTCOMES = ["Sleigh-Grade", "Big Bow", "Under the Tree", "Stocking Stuffer",
            "A Single Lump", "A Stocking Full", "The Full Scuttle"]
OUTCOME_FLOORS = [9500, 8000, 6500, 5000, 3500, 2000, 0]   # hundredths
OUTCOME_LUMPS = np.array([0, 0, 0, 0, 1, 5, 20], dtype=np.int8)
NICE_TIERS = OUTCOMES[:4]


def outcome_index(scores: np.ndarray) -> np.ndarray:
    """0-6 index into OUTCOMES for scores in hundredths."""
    index = np.full(scores.shape, 6, dtype=np.int8)
    for i in range(5, -1, -1):
        index[scores >= OUTCOME_FLOORS[i]] = i
    return index


def band_ranges(bubble_min: int, bubble_max: int) -> list[tuple[int, int]]:
    return [(0, 1999), (2000, 3499), (3500, bubble_min - 1), (bubble_min, 4999), (5000, bubble_max),
            (bubble_max + 1, 6499), (6500, 7999), (8000, 9499), (9500, 10000)]


def band_counts(total: int, coal_rate: float, bubble_rate: float) -> np.ndarray:
    """Exact child counts per band so coal and bubble totals equal round(total x rate)."""
    coal = int(np.floor(total * coal_rate + 0.5))
    bubble = int(np.floor(total * bubble_rate + 0.5))
    scale = coal_rate / BASE_COAL
    lower_bubble = min(int(np.floor(total * BASE_SHARES[3] * scale + 0.5)), coal, bubble)
    upper_bubble = bubble - lower_bubble
    counts = np.zeros(9, dtype=np.int64)
    counts[3] = lower_bubble
    counts[4] = upper_bubble
    counts[0:3] = largest_remainder(coal - lower_bubble, BASE_SHARES[0:3])
    counts[5:9] = largest_remainder(total - coal - upper_bubble, BASE_SHARES[5:9])
    return counts


def calibrate(raw: np.ndarray, tiebreak: np.ndarray, counts: np.ndarray, ranges: list[tuple[int, int]],
              fixed: dict[int, int] | None = None) -> np.ndarray:
    """Ranks raw scores and spreads each band linearly across its score range (hundredths).

    ``fixed`` maps a position in ``raw`` to a required score. Each fixed child swaps ranks with the child
    whose calibrated score is closest to the required score, so the band counts stay exact.
    """
    order = np.lexsort((tiebreak, raw))
    total = len(raw)
    band = np.repeat(np.arange(len(counts)), counts)
    starts = np.concatenate([[0], np.cumsum(counts)[:-1]])
    rank_in_band = np.arange(total) - starts[band]
    size = counts[band]
    low = np.array([r[0] for r in ranges], dtype=np.int64)[band]
    high = np.array([r[1] for r in ranges], dtype=np.int64)[band]
    span = high - low
    denominator = np.maximum(size - 1, 1)
    spread = np.where(size > 1, low + (2 * span * rank_in_band + denominator) // (2 * denominator),
                      low + span // 2)
    by_position = spread.astype(np.int64)
    if fixed:
        position_of = np.empty(total, dtype=np.int64)
        position_of[order] = np.arange(total)
        taken = {int(position_of[c]) for c in fixed}
        for child, target in fixed.items():
            current = int(position_of[child])
            distance = np.abs(by_position - target).astype(np.float64)
            for t in taken:
                distance[t] = np.inf
            swap = int(np.argmin(distance))
            other = int(order[swap])
            order[current], order[swap] = other, child
            position_of[other], position_of[child] = current, swap
            taken.discard(current)
            taken.add(swap)
            by_position[swap] = target
    result = np.empty(total, dtype=np.int16)
    result[order] = by_position
    return result


@dataclass
class ScoreHistory:
    first_year_scored: np.ndarray   # per child
    birth_year: np.ndarray
    birth_monthday: np.ndarray
    years: list[int]                # every scored Christmas, oldest first
    finals: np.ndarray              # years x children, hundredths, -1 = not scored
    history_rates: dict[int, tuple[float, float]]

    def year_index(self, year: int) -> int:
        return year - self.years[0]

    def age_at(self, year: np.ndarray | int, month_day: int) -> np.ndarray:
        return np.asarray(year) - self.birth_year - (month_day < self.birth_monthday)


def run_score_chain(config: dict[str, Any], registry: Registry, randomness: Randomness, log=print) -> ScoreHistory:
    generation = config["generation"]
    scores_cfg = config["scores"]
    scoring_year = int(generation["scoringYear"])
    snapshot = generation["snapshotDate"]
    christmas = generation["christmasEve"]
    snapshot_md = snapshot.month * 100 + snapshot.day
    christmas_md = christmas.month * 100 + christmas.day
    max_age = int(config["children"]["maxAge"])
    n = len(registry.child_id)

    birth_year, birth_md = date_parts(registry.child_dob)
    first_year = birth_year + (birth_md > snapshot_md)
    years = list(range(int(first_year.min()), scoring_year + 1))
    finals = np.full((len(years), n), -1, dtype=np.int16)

    temperament = randomness.stream("scores/temperament").standard_normal(n)
    override = ~np.isnan(registry.child_temperament_override)
    temperament[override] = registry.child_temperament_override[override]

    typical = np.array([scores_cfg["ageBehaviour"][a][0] for a in range(max_age + 1)])
    variability = np.array([scores_cfg["ageBehaviour"][a][1] for a in range(max_age + 1)])
    reversion = float(scores_cfg["meanReversion"])
    trait = float(scores_cfg["traitWeight"])
    expectation_shift = float(scores_cfg["ageExpectationShift"])
    newborn = int(round(float(scores_cfg["newbornStartingScore"]) * 100))
    ranges = band_ranges(int(round(scores_cfg["bubbleMin"] * 100)), int(round(scores_cfg["bubbleMax"] * 100)))

    rate_rng = randomness.stream("scores/history-rates")
    history_rates: dict[int, tuple[float, float]] = {}
    for year in years[:-1]:
        coal = float(rate_rng.uniform(*scores_cfg["historyCoalRateRange"]))
        bubble = float(rate_rng.uniform(*scores_cfg["historyBubbleRateRange"]))
        history_rates[year] = (coal, bubble)

    for y, year in enumerate(years):
        active = np.flatnonzero(first_year <= year)
        rng = randomness.stream(f"scores/year/{year}")
        noise = rng.standard_normal(n)[active]
        tiebreak = rng.random(n)[active]
        is_first = first_year[active] == year
        start = np.where(is_first, newborn, finals[y - 1, active] if y > 0 else newborn).astype(np.float64) / 100
        age = np.clip(year - birth_year[active] - (christmas_md < birth_md[active]), 0, max_age)
        # Expectation shift: when society expects less of an age (the terrible twos), scores move with it.
        shift = expectation_shift * (typical[age] - typical[np.maximum(age - 1, 0)])
        raw = (start + shift + reversion * (typical[age] - start) + trait * temperament[active]
               + variability[age] * noise)
        if year == scoring_year:
            coal_rate, bubble_rate = float(scores_cfg["coalRate"]), float(scores_cfg["bubbleRate"])
            fixed_children = np.flatnonzero(registry.child_current_override >= 0)
            position = {int(c): int(np.searchsorted(active, c)) for c in fixed_children}
            fixed = {position[c]: int(registry.child_current_override[c]) for c in position}
        else:
            coal_rate, bubble_rate = history_rates[year]
            fixed = None
        counts = band_counts(len(active), coal_rate, bubble_rate)
        finals[y, active] = calibrate(raw, tiebreak, counts, ranges, fixed)
        log(f"  scored Christmas {year}: {len(active):,} children")

    return ScoreHistory(first_year_scored=first_year, birth_year=birth_year, birth_monthday=birth_md,
                        years=years, finals=finals, history_rates=history_rates)
