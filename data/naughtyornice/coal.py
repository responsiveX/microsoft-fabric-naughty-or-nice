"""Coal demand from the Naughty list, and the three suppliers' weekly spreadsheets."""

from __future__ import annotations

import datetime as dt
from dataclasses import dataclass, field
from typing import Any

import numpy as np

from .geography import Geography
from .output import OutputWriter
from .people import Registry
from .randomness import Randomness

LUMPS = "Lumps & Sons Coal Co."
SOOT = "Soot Happens Pty Ltd"
SCUTTLE = "Scuttlebutt Carbon Supply"
SUPPLIERS = {
    LUMPS: {"file": "LumpsAndSons", "suffix": "Yard", "prefix": "LS"},
    SOOT: {"file": "SootHappens", "suffix": "Works", "prefix": "SH"},
    SCUTTLE: {"file": "Scuttlebutt", "suffix": "Pit", "prefix": "SC"},
}
MONTHS = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]
WEEKDAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"]
# Every supplier sends the same layout with its own column names. See "Spreadsheet Formats" in GenerateDemoData.md.
LUMPS_HEADER = ["DepotCode", "DepotName", "Town", "State", "WeekEnding", "LumpsOnHand", "LumpsPerDay"]
SOOT_HEADER = ["Depot ID", "Depot", "Location", "State/Territory", "Week Ending", "Stock on Hand (t)",
               "Daily Output (t)"]
SCUTTLE_HEADER = ["Site Code", "Site", "City", "ST", "Week Of", "Scuttles Available", "Scuttles/Day"]
SURCHARGE_HEADER = "Reindeer Surcharge ($)"
# Scuttlebutt writes the common Australian short form of a state where there is one. Other codes stay as they are.
SCUTTLE_STATES = {"QLD": "Qld", "VIC": "Vic", "TAS": "Tas"}


@dataclass
class Depot:
    code: str
    supplier: str
    city: str
    region: str
    weight: float = 0.0
    on_hand: int = 0                 # latest week, lumps
    daily: int = 0                   # latest week, lumps per day
    weekly: list[tuple[int, int]] = field(default_factory=list)  # (on hand, daily) oldest first

    @property
    def name(self) -> str:
        return f"{self.city} {SUPPLIERS[self.supplier]['suffix']}"

    def supply(self, days: int) -> int:
        return self.on_hand + self.daily * days


@dataclass
class CoalResult:
    depots: list[Depot]
    weeks: list[dt.date]
    days_to_christmas: int
    region_demand: dict[str, int]
    region_naughty: dict[str, int]
    region_coverage: dict[str, float]
    depot_coverage: dict[str, float]
    supplier_files: list[tuple[str, str, dt.date]] = field(default_factory=list)  # (supplier, path, week)


def week_endings(snapshot: dt.date, weekday: str, weeks: int) -> list[dt.date]:
    target = WEEKDAYS.index(weekday)
    latest = snapshot - dt.timedelta(days=(snapshot.weekday() - target) % 7)
    return [latest - dt.timedelta(weeks=w) for w in range(weeks - 1, -1, -1)]


def scuttle_date(day: dt.date) -> str:
    return f"{day.day} {MONTHS[day.month - 1]} {day.year}"


def scuttle_state(region: str) -> str:
    return SCUTTLE_STATES.get(region, region)


def _random_depots(geography: Geography, rng: np.random.Generator) -> list[Depot]:
    """A random assignment: 1-3 suppliers per region, at least 70% of regions with two or more."""
    regions = geography.region_codes
    multi_needed = int(np.ceil(0.7 * len(regions)))
    multi = set(rng.choice(len(regions), size=multi_needed, replace=False).tolist())
    suppliers = list(SUPPLIERS)
    depots = []
    for s, region in enumerate(regions):
        cities = [geography.city_names[i] for i in np.flatnonzero(geography.city_region == s)]
        count = int(rng.integers(2, 4)) if s in multi else 1
        count = min(count, len(cities))
        chosen_suppliers = rng.choice(len(suppliers), size=count, replace=False)
        chosen_cities = rng.choice(len(cities), size=count, replace=False)
        for sup, city in zip(chosen_suppliers, chosen_cities):
            name = suppliers[int(sup)]
            city_name = cities[int(city)]
            code = f"{SUPPLIERS[name]['prefix']}-{region}-{city_name.replace(' ', '')[:3].upper()}"
            depots.append(Depot(code, name, city_name, region))
    return depots


def build_coal(config: dict[str, Any], geography: Geography, registry: Registry, snapshot: dict[str, np.ndarray],
               randomness: Randomness) -> CoalResult:
    coal = config["coal"]
    generation = config["generation"]
    weeks = week_endings(generation["snapshotDate"], generation["weekEndingDay"], int(coal["weeksOfSpreadsheets"]))
    days = (generation["christmasEve"] - weeks[-1]).days

    if coal.get("depots"):
        depots = [Depot(d["depotCode"], d["supplier"], d["city"], d["region"]) for d in coal["depots"]]
    else:
        depots = _random_depots(geography, randomness.stream("coal/depots"))
    shortage_depot = coal["shortageDepot"]
    if shortage_depot not in [d.code for d in depots]:
        shortage_depot = next(d.code for d in depots if d.region == coal["shortageRegion"])

    child_region = geography.city_region[registry.household_city[registry.child_household]]
    demand = {}
    naughty = {}
    for s, region in enumerate(geography.region_codes):
        members = child_region == s
        demand[region] = int(snapshot["lumps"][members].sum())
        naughty[region] = int((snapshot["naughty"] & members).sum())

    def coverage_range(region: str) -> tuple[float, float]:
        if region == coal["shortageRegion"]:
            return tuple(coal["shortageCoverage"])
        if region == coal["overproductionRegion"]:
            return tuple(coal["overproductionCoverage"])
        return tuple(coal["normalCoverage"])

    def plan_region(region: str, rng: np.random.Generator, floor: float | None) -> tuple[float, dict[str, float]]:
        members = [d for d in depots if d.region == region]
        low, high = coverage_range(region)
        margin = (high - low) * 0.02
        ratio = float(rng.uniform(low + margin, high - margin))
        total_supply = ratio * demand[region]
        fair_share = demand[region] / len(members) if demand[region] else 1.0
        for _ in range(1000):
            weights = rng.uniform(*coal["depotWeightRange"], size=len(members))
            for i, depot in enumerate(members):
                if depot.code == shortage_depot:
                    weights[i] = float(coal["shortageDepotWeight"])
            shares = weights / weights.sum()
            depot_cover = {d.code: total_supply * shares[i] / fair_share for i, d in enumerate(members)}
            if floor is None or all(v > floor * 1.05 for v in depot_cover.values()):
                break
        for i, depot in enumerate(members):
            depot.weight = float(weights[i])
            depot_supply = total_supply * shares[i]
            on_hand_share = float(rng.uniform(*coal["onHandShareOfSupply"]))
            depot.on_hand = int(round(depot_supply * on_hand_share))
            depot.daily = max(int(round((depot_supply - depot.on_hand) / days)), 0)
        return ratio, depot_cover

    shortage_region = coal["shortageRegion"]
    ordered_regions = [shortage_region] + [s for s in geography.region_codes if s != shortage_region]
    floor = None
    for region in ordered_regions:
        if not any(d.region == region for d in depots):
            continue
        _, cover = plan_region(region, randomness.stream(f"coal/state/{region}"), floor)  # Stream name kept.
        if region == shortage_region:
            floor = cover.get(shortage_depot)

    # Weekly history, working backward from the latest week. Production builds the pile.
    jitter = float(coal["weeklyProductionJitter"])
    for depot in depots:
        rng = randomness.stream(f"coal/weekly/{depot.code}")
        on_hand, daily = depot.on_hand, depot.daily
        history = [(on_hand, daily)]
        for _ in range(len(weeks) - 1):
            earlier_on_hand = on_hand - 7 * daily
            if earlier_on_hand < 0.15 * depot.on_hand:
                earlier_on_hand = int(round(on_hand * rng.uniform(0.85, 0.93)))
            daily = int(round(depot.daily * rng.uniform(1 - jitter, 1 + jitter)))
            on_hand = earlier_on_hand
            history.append((on_hand, daily))
        depot.weekly = history[::-1]

    region_cover = {}
    depot_cover = {}
    for region in geography.region_codes:
        members = [d for d in depots if d.region == region]
        if not members:
            continue
        supply = sum(d.supply(days) for d in members)
        region_cover[region] = supply / demand[region] if demand[region] else float("inf")
        fair = demand[region] / len(members) if demand[region] else 1.0
        for d in members:
            depot_cover[d.code] = d.supply(days) / fair
    return CoalResult(depots, weeks, days, demand, naughty, region_cover, depot_cover)


def _sorted_depots(result: CoalResult, supplier: str, region_order: list[str]) -> list[Depot]:
    members = [d for d in result.depots if d.supplier == supplier]
    return sorted(members, key=lambda d: (region_order.index(d.region), d.code))


def write_coal(config: dict[str, Any], geography: Geography, result: CoalResult, writer: OutputWriter,
               randomness: Randomness, log=print) -> None:
    coal = config["coal"]
    per_tonne = int(coal["lumpsPerTonne"])
    per_scuttle = int(coal["lumpsPerScuttle"])
    region_order = geography.region_codes
    region_name = dict(zip(geography.region_codes, geography.region_names))
    # Each country's files land in their own folder in the container, for example coal-chute/AU/.
    country = str(config["generation"]["countryCode"])

    for w, week in enumerate(result.weeks):
        depots = _sorted_depots(result, LUMPS, region_order)
        if depots:
            path = f"blob/coal-chute/{country}/{SUPPLIERS[LUMPS]['file']}_{week.isoformat()}.csv"
            writer.write_rows(path, LUMPS_HEADER,
                              [[d.code, d.name, d.city, d.region, week.isoformat(), d.weekly[w][0], d.weekly[w][1]]
                               for d in depots], "blob", "coal-chute")
            result.supplier_files.append((LUMPS, path, week))

        depots = _sorted_depots(result, SOOT, region_order)
        if depots:
            path = f"blob/coal-chute/{country}/{SUPPLIERS[SOOT]['file']}_{week.isoformat()}.csv"
            writer.write_rows(path, SOOT_HEADER,
                              [[d.code, d.name, d.city, region_name[d.region], week.strftime("%d/%m/%Y"),
                                f"{d.weekly[w][0] / per_tonne:.2f}", f"{d.weekly[w][1] / per_tonne:.2f}"]
                               for d in depots], "blob", "coal-chute")
            result.supplier_files.append((SOOT, path, week))

        depots = _sorted_depots(result, SCUTTLE, region_order)
        if depots:
            path = f"blob/coal-chute/{country}/{SUPPLIERS[SCUTTLE]['file']}_{week.isoformat()}.csv"
            writer.write_rows(path, SCUTTLE_HEADER,
                              [[d.code, d.name, d.city, scuttle_state(d.region), scuttle_date(week),
                                f"{d.weekly[w][0] / per_scuttle:.1f}", f"{d.weekly[w][1] / per_scuttle:.1f}"]
                               for d in depots], "blob", "coal-chute")
            result.supplier_files.append((SCUTTLE, path, week))

    if coal["includeIncidentFile"]:
        depots = _sorted_depots(result, SCUTTLE, region_order)
        week = result.weeks[-1] + dt.timedelta(weeks=1)
        rng = randomness.stream("coal/incident")
        header = list(SCUTTLE_HEADER)
        header.insert(6, SURCHARGE_HEADER)
        rows = []
        for d in depots:
            on_hand = d.on_hand + 7 * d.daily
            surcharge = f"{rng.integers(5, 40) + rng.integers(0, 4) * 0.25:.2f}"
            rows.append([d.code, d.name, d.city, scuttle_state(d.region), scuttle_date(week),
                         f"{on_hand / per_scuttle:.1f}", surcharge,
                         f"{d.daily / per_scuttle:.1f}"])
        writer.write_rows(f"blob/coal-chute-incidents/{country}/{SUPPLIERS[SCUTTLE]['file']}_{week.isoformat()}.csv",
                          header, rows, "blob", "coal-chute-incidents")

    rows = []
    for w, week in enumerate(result.weeks):
        for d in sorted(result.depots, key=lambda d: (region_order.index(d.region), d.code)):
            rows.append([d.code, d.supplier, d.city, country, d.region, week.isoformat(), d.weekly[w][0],
                         d.weekly[w][1]])
    writer.write_rows("validation/CoalSupplyExpected.csv",
                      ["DepotCode", "Supplier", "City", "CountryCode", "RegionCode", "WeekEnding", "OnHandLumps",
                       "DailyProductionLumps"],
                      rows, "validation", "CoalSupplyExpected")

    rows = []
    for region in region_order:
        members = [d for d in result.depots if d.region == region]
        supply = sum(d.supply(result.days_to_christmas) for d in members)
        cover = result.region_coverage.get(region)
        rows.append([country, region, result.region_naughty[region], result.region_demand[region], supply,
                     "" if cover is None or cover == float("inf") else f"{cover:.4f}"])
    writer.write_rows("validation/CoalDemandExpected.csv",
                      ["CountryCode", "RegionCode", "NaughtyChildren", "DemandLumps", "SupplyByChristmasEveLumps",
                       "CoverageRatio"],
                      rows, "validation", "CoalDemandExpected")
    log(f"  coal: {len(result.depots)} depots, {len(result.supplier_files)} supplier files, "
        f"weeks ending {result.weeks[0]} to {result.weeks[-1]}")
