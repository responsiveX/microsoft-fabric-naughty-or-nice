"""End-of-run validation. Results go to validation/Summary.md; any failure makes the run exit non-zero."""

from __future__ import annotations

import csv
import io
import math
import re
from dataclasses import dataclass
from typing import Any

import numpy as np
import pyarrow as pa
import pyarrow.csv as pacsv

from .coal import CoalResult, LUMPS, SCUTTLE, SOOT
from .geography import Geography
from .ids import GuidIndex
from .ids import parse as parse_guids
from .output import OutputWriter
from .people import FEATURED, MIN_SIBLING_GAP_DAYS, Registry, add_years, from_days
from .scores import OUTCOME_LUMPS, OUTCOMES, ScoreHistory, outcome_index
from .workshop import (AGE_RANGE_FORMATS, AGE_RANGES, ISSUE_CODES, NUMBER_WORDS, QUANTITY_FIELDS, QUANTITY_SUFFIX,
                       QUANTITY_SUFFIX_SINGULAR, WorkshopResult, age_range_index)

DEFAULT_TOTAL = 5_850_000


@dataclass
class Check:
    section: str
    name: str
    passed: bool
    detail: str = ""


class Validator:
    def __init__(self) -> None:
        self.checks: list[Check] = []
        self.section = ""

    def check(self, name: str, passed: bool, detail: str = "") -> None:
        self.checks.append(Check(self.section, name, bool(passed), detail))

    @property
    def failed(self) -> list[Check]:
        return [c for c in self.checks if not c.passed]


def _round(value: float) -> int:
    return int(np.floor(value + 0.5))


def validate_children(v: Validator, config: dict[str, Any], geography: Geography, registry: Registry) -> None:
    v.section = "Children and Families"
    children = config["children"]
    total = int(children["totalChildren"])
    n = len(registry.child_id)
    v.check("Child row count equals totalChildren", n == total, f"{n:,} rows")

    shares = np.array([float(r["ChildShare"]) for r in geography.regions])
    if float(children["regionShareJitter"]) == 0:
        expected = np.floor(total * shares / shares.sum() + 0.5).astype(np.int64)
        expected[geography.region_codes.index("NSW")] += total - expected.sum()
    else:
        expected = geography.region_children
    child_region = geography.city_region[registry.child_city]
    actual = np.bincount(child_region, minlength=len(geography.region_codes))
    v.check("Children per region match the configured shares (remainder in NSW)",
            np.array_equal(actual, expected),
            ", ".join(f"{s} {c:,}" for s, c in zip(geography.region_codes, actual)))

    age_counts = np.bincount(registry.child_age, minlength=children["maxAge"] + 1)
    minimum = 250_000 * total / DEFAULT_TOTAL
    v.check(f"Every age has at least {minimum:,.0f} children", age_counts.min() >= minimum,
            f"smallest age group {age_counts.min():,}, largest {age_counts.max():,}")

    only = registry.household_size[registry.child_household] == 1
    rate = float(children["onlyChildRate"])
    national = only.mean()
    city_children = np.bincount(registry.child_city, minlength=len(geography.city_names))
    city_only = np.bincount(registry.child_city, weights=only, minlength=len(geography.city_names))
    big = city_children >= 1000
    city_rates = city_only[big] / city_children[big]
    v.check("Only-child share within 0.1% nationally and in every city with 1,000+ children",
            abs(national - rate) <= 0.001 and np.all(np.abs(city_rates - rate) <= 0.001),
            f"national {national:.4%}, cities {city_rates.min():.4%} to {city_rates.max():.4%}")

    v.check("ChildId, HouseholdId, and CityId values are unique GUIDs",
            registry.child_id.is_unique() and registry.household_id.is_unique() and geography.city_ids.is_unique())
    v.check("Every child's household exists",
            registry.child_household.min() >= 0 and registry.child_household.max() < len(registry.household_id))

    counts = np.bincount(registry.child_household, minlength=len(registry.household_id))
    v.check("Household.ChildCount equals the number of children in the household",
            np.array_equal(counts, registry.household_size.astype(np.int64)))

    dob = registry.child_dob
    hh = registry.child_household
    twin_group = registry.child_twin_group
    members = np.flatnonzero(twin_group >= 0)
    by_group = members[np.argsort(twin_group[members], kind="stable")]
    same_group = twin_group[by_group[:-1]] == twin_group[by_group[1:]]
    v.check("Twins share a household and a date of birth",
            np.array_equal(hh[by_group[:-1]][same_group], hh[by_group[1:]][same_group])
            and np.array_equal(dob[by_group[:-1]][same_group], dob[by_group[1:]][same_group]),
            f"{len(members):,} children in {len(np.unique(twin_group[members])):,} twin groups")
    order = np.lexsort((dob, hh))
    x, y = order[:-1], order[1:]
    same = hh[x] == hh[y]
    twins = (registry.child_twin_group[x] >= 0) & (registry.child_twin_group[x] == registry.child_twin_group[y])
    close = same & ~twins & (dob[y] - dob[x] < MIN_SIBLING_GAP_DAYS)
    v.check("No non-twin siblings are born less than 9 months apart", not close.any(),
            f"{int(close.sum())} pairs too close")

    starts = np.concatenate([[0], np.cumsum(counts)[:-1]])
    by_household = np.lexsort((np.arange(n), hh))
    ages = registry.child_age[by_household].astype(np.int64)
    span = np.maximum.reduceat(ages, starts) - np.minimum.reduceat(ages, starts)
    v.check(f"Age span within a family is at most {children['maxFamilyAgeSpan']} years",
            span.max() <= int(children["maxFamilyAgeSpan"]), f"largest span {span.max()}")

    snapshot = config["generation"]["snapshotDate"]
    problems = []
    for spec in FEATURED:
        c = registry.featured[spec["key"]]
        city = geography.city_names[registry.child_city[c]]
        preferred = registry.preferred_names[registry.child_preferred[c]] if registry.child_preferred[c] >= 0 else None
        expected_dob = add_years(snapshot, -spec["age"])
        ok = (registry.child_id.text_at(c) == spec["child_id"]
              and registry.household_id.text_at(int(registry.child_household[c])) == spec["household_id"]
              and registry.first_names[registry.child_first[c]] == spec["first"]
              and registry.surnames[registry.child_last[c]] == spec["last"]
              and preferred == spec["preferred"] and registry.child_age[c] == spec["age"]
              and city == spec["city"][0] and from_days(dob[c]) <= expected_dob)
        if not ok:
            problems.append(spec["key"])
    tilly, hamish = registry.featured["tilly"], registry.featured["hamish"]
    if registry.child_household[tilly] != registry.child_household[hamish]:
        problems.append("tilly/hamish household")
    v.check("Featured children exist with their fixed attributes", not problems, ", ".join(problems))


def validate_scores(v: Validator, config: dict[str, Any], registry: Registry, history: ScoreHistory,
                    current: dict[str, np.ndarray], writer: OutputWriter, archive: dict[str, Any]) -> None:
    v.section = "Scores"
    scores_cfg = config["scores"]
    generation = config["generation"]
    scoring_year = int(generation["scoringYear"])
    n = len(registry.child_id)
    child_index = GuidIndex(registry.child_id)
    bubble_min = int(round(scores_cfg["bubbleMin"] * 100))
    bubble_max = int(round(scores_cfg["bubbleMax"] * 100))
    newborn = int(round(float(scores_cfg["newbornStartingScore"]) * 100))
    max_years = scores_cfg["maxHistoryYears"]

    v.check("CurrentNiceScore has exactly one row per child", len(current["current"]) == n)
    coal = int((current["current"] < 5000).sum())
    v.check("Share of children below 50.00 equals coalRate", coal == _round(n * float(scores_cfg["coalRate"])),
            f"{coal:,} children ({coal / n:.4%})")
    bubble = int(((current["current"] >= bubble_min) & (current["current"] <= bubble_max)).sum())
    v.check("Share of children On the Bubble equals bubbleRate",
            bubble == _round(n * float(scores_cfg["bubbleRate"])), f"{bubble:,} children ({bubble / n:.4%})")
    no_history = history.first_year_scored == scoring_year
    v.check("Children with no history start at 100.00", np.all(current["starting"][no_history] == newborn),
            f"{int(no_history.sum()):,} children")
    outcome = outcome_index(current["current"])
    v.check("Current ListPlacement, outcome, coal lumps, and bubble flag match the thresholds",
            np.array_equal(outcome, current["outcome"])
            and np.array_equal(current["lumps"], OUTCOME_LUMPS[outcome])
            and np.array_equal(current["naughty"], outcome >= 4)
            and np.array_equal(current["bubble"], (current["current"] >= bubble_min) & (current["current"] <= bubble_max)))

    # Read the written archive back and check it row by row.
    files = [f for f in writer.files if f.table == "GreatScrollArchive"]
    last_final = np.full(n, -1, dtype=np.int64)
    row_count = np.zeros(n, dtype=np.int64)
    first_year_seen = np.zeros(n, dtype=np.int64)
    sorted_ok = chain_ok = delta_ok = threshold_ok = no_span = known_ok = True
    previous_last = -1
    outcome_names = np.array(OUTCOMES)
    for record in files:
        table = pacsv.read_csv(writer.root / record.path, convert_options=pacsv.ConvertOptions(column_types={
            "ChildId": pa.string(), "StartingScore": pa.string(), "FinalScore": pa.string(),
            "ScoreDelta": pa.string(), "SantasNotes": pa.string()}))
        child = child_index.lookup(*parse_guids(table["ChildId"]))
        if np.any(child < 0):
            known_ok = False
            continue
        year = table["Year"].to_numpy()
        start = _hundredths(table["StartingScore"])
        final = _hundredths(table["FinalScore"])
        delta = _hundredths(table["ScoreDelta"])
        if child[0] <= previous_last:
            no_span = False
        previous_last = child[-1]
        key = child.astype(np.int64) * 10000 + year
        if np.any(np.diff(key) <= 0):
            sorted_ok = False
        same = child[1:] == child[:-1]
        if np.any(same & ((year[1:] != year[:-1] + 1) | (start[1:] != final[:-1]))):
            chain_ok = False
        if np.any(final - start != delta):
            delta_ok = False
        out = outcome_index(final)
        placement = table["ListPlacement"].to_numpy(zero_copy_only=False)
        names = table["Outcome"].to_numpy(zero_copy_only=False)
        lumps = table["CoalLumps"].to_numpy()
        flag = table["WasOnTheBubble"].to_numpy(zero_copy_only=False).astype(bool)
        if (np.any(names != outcome_names[out]) or np.any(lumps != OUTCOME_LUMPS[out])
                or np.any((placement == "Naughty") != (out >= 4))
                or np.any(flag != ((final >= bubble_min) & (final <= bubble_max)))):
            threshold_ok = False
        row_count += np.bincount(child, minlength=n)
        firsts = np.concatenate([[True], ~same])
        first_year_seen[child[firsts]] = year[firsts]
        lasts = np.concatenate([~same, [True]])
        last_final[child[lasts]] = final[lasts]

    v.check("Every history ChildId exists in Child", known_ok)
    v.check("History rows are grouped by ChildId (in Child file order), then sorted by Year", sorted_ok)
    v.check("No child's history rows span two part files", no_span, f"{len(files)} part files")
    v.check("Each year's StartingScore equals the previous year's FinalScore", chain_ok)
    v.check("ScoreDelta equals FinalScore minus StartingScore", delta_ok)
    v.check("History ListPlacement, Outcome, CoalLumps, and bubble flag match the thresholds", threshold_ok)
    has_history = ~no_history
    v.check("CurrentNiceScore.StartingScore equals the latest history FinalScore",
            np.array_equal(current["starting"][has_history], last_final[has_history]))
    full_rows = scoring_year - history.first_year_scored
    expected_rows = full_rows if max_years is None else np.minimum(full_rows, int(max_years))
    v.check("Every child aged N has N history rows (0 for newborns)",
            np.array_equal(full_rows, registry.child_age.astype(np.int64)) and np.array_equal(row_count, expected_rows),
            "after maxHistoryYears trimming" if max_years is not None else "")
    expected_first = scoring_year - expected_rows
    v.check("Each child's first history record is at their first scored Christmas" +
            (" (after trimming)" if max_years is not None else ""),
            np.array_equal(first_year_seen[has_history], expected_first[has_history]))
    documents = int((row_count > 0).sum())
    aged_one_plus = int((registry.child_age >= 1).sum())
    v.check("Distinct history ChildIds equal children aged 1+ (Cosmos DB documents), under 6 million",
            documents == aged_one_plus and documents < 6_000_000, f"{documents:,} documents")

    naughty = current["naughty"]
    age = registry.child_age

    def rate(ages):
        mask = np.isin(age, ages)
        return naughty[mask].mean() if mask.any() else 0.0

    young, teen, angel = rate([2, 3]), rate([13, 14, 15]), rate([7, 8, 9])
    v.check("Coal rate for ages 2-3 and 13-15 is higher than for ages 7-9", young > angel and teen > angel,
            f"ages 2-3 {young:.2%}, 13-15 {teen:.2%}, 7-9 {angel:.2%}")

    featured_scores = []
    for spec in FEATURED:
        if spec["current"] is not None:
            c = registry.featured[spec["key"]]
            featured_scores.append(current["current"][c] == spec["current"])
    v.check("Featured children have their fixed current scores", all(featured_scores))


def _hundredths(column: pa.ChunkedArray) -> np.ndarray:
    values = column.to_numpy(zero_copy_only=False)
    return np.rint(values.astype(np.float64) * 100).astype(np.int64)


def validate_coal(v: Validator, config: dict[str, Any], geography: Geography, coal: CoalResult,
                  writer: OutputWriter) -> None:
    v.section = "Coal"
    cfg = config["coal"]
    regions = geography.region_codes
    supplier_count = {s: len({d.supplier for d in coal.depots if d.region == s}) for s in regions}
    multi = sum(1 for s in regions if supplier_count[s] >= 2)
    cities_ok = all(len({d.city for d in coal.depots if d.region == s})
                    == len([d for d in coal.depots if d.region == s]) for s in regions)
    v.check("Every region has 1-3 suppliers, 70%+ have two or more, and depots in a region are in different cities",
            all(1 <= supplier_count[s] <= 3 for s in regions) and multi / len(regions) >= 0.7 and cities_ok,
            f"{multi} of {len(regions)} regions have two or more suppliers")
    known = {(geography.city_names[i], regions[geography.city_region[i]]) for i in range(len(geography.city_names))}
    v.check("Every depot city exists in City", all((d.city, d.region) in known for d in coal.depots))

    problems = []
    for region, cover in coal.region_coverage.items():
        if region == cfg["shortageRegion"]:
            low, high = cfg["shortageCoverage"]
        elif region == cfg["overproductionRegion"]:
            low, high = cfg["overproductionCoverage"]
        else:
            low, high = cfg["normalCoverage"]
        if not low <= cover <= high:
            problems.append(f"{region} {cover:.3f}")
    v.check("Region coverage is within the configured ranges", not problems,
            "; ".join(problems) or ", ".join(f"{s} {c:.2f}" for s, c in coal.region_coverage.items()))
    lowest = min(coal.depot_coverage, key=coal.depot_coverage.get)
    shortage = cfg["shortageDepot"]
    v.check("The shortage depot has the lowest coverage of any depot", lowest == shortage,
            f"lowest {lowest} ({coal.depot_coverage[lowest]:.2f})")

    expected = {}
    for depot in coal.depots:
        for w, week in enumerate(coal.weeks):
            expected[(depot.code, week.isoformat())] = depot.weekly[w]
    per_tonne = int(cfg["lumpsPerTonne"])
    per_scuttle = int(cfg["lumpsPerScuttle"])
    mismatches = 0
    checked = 0
    for supplier, path, week in coal.supplier_files:
        with open(writer.root / path, encoding="utf-8", newline="") as handle:
            rows = list(csv.reader(handle))[1:]
        for row in rows:
            # Every supplier file has the same column order: code, name, city, state, week, on hand, daily.
            code = row[0]
            if supplier == LUMPS:
                on_hand, daily, tolerance = int(row[5]), int(row[6]), 0
            elif supplier == SOOT:
                on_hand, daily = float(row[5]) * per_tonne, float(row[6]) * per_tonne
                tolerance = 0.005 * per_tonne
            else:
                on_hand, daily = float(row[5]) * per_scuttle, float(row[6]) * per_scuttle
                tolerance = 0.05 * per_scuttle
            want = expected[(code, week.isoformat())]
            checked += 1
            if abs(on_hand - want[0]) > tolerance + 1e-6 or abs(daily - want[1]) > tolerance + 1e-6:
                mismatches += 1
    v.check("Supplier files converted back to lumps reproduce CoalSupplyExpected.csv within rounding",
            mismatches == 0 and checked == len(coal.depots) * len(coal.weeks), f"{checked} rows checked")


def validate_gifts(v: Validator, config: dict[str, Any], workshop: WorkshopResult,
                   current: dict[str, np.ndarray]) -> None:
    v.section = "Gifts"
    low, high = config["workshop"]["workbenchesPerCell"]
    v.check("Every tier x age range has 3-6 workbenches and at least one elf per workbench",
            all(low <= len(c.benches) <= high for c in workshop.cells) and all(b.elves >= 1 for b in workshop.benches),
            f"{len(workshop.benches)} workbenches")
    ranges = age_range_index(current["age"])
    demand_ok = True
    for t, cell in enumerate(workshop.cells):
        tier = t // 6
        r = t % 6
        count = int(((current["outcome"] == tier) & (ranges == r)).sum())
        demand_ok &= count == cell.demand
    v.check("Gift demand per cell equals the Nice children in CurrentNiceScore", demand_ok,
            f"{sum(c.demand for c in workshop.cells):,} gifts")
    off = [f"{c.tier} {c.age_range}" for c in workshop.cells
           if c.demand and abs(c.supply(workshop.days) / c.demand - c.configured_coverage) > 0.01]
    v.check("Coverage ratio for every cell is within 0.01 of its configured value", not off, ", ".join(off))
    final_day = config["generation"]["snapshotDate"].isoformat()
    bench_cell = {b.workbench_id: b.cell for b in workshop.benches}
    on_hand = np.zeros(len(workshop.cells), dtype=np.int64)
    rate = np.zeros(len(workshop.cells), dtype=np.int64)
    for record in workshop.records:
        if record["ReportDate"] == final_day and not record["IsDuplicate"]:
            cell = bench_cell[record["WorkbenchId"]]
            on_hand[cell] += record["GiftsOnHand"]
            rate[cell] += record["ProductionRatePerDay"]
    v.check("Cleansed final-day totals reproduce the supply targets",
            all(on_hand[i] == c.on_hand and rate[i] == c.rate for i, c in enumerate(workshop.cells)))
    validate_workshop_api(v, config, workshop)


ISO_TIMESTAMP = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")


def _within_rate(count: int, trials: int, rate: float) -> bool:
    """True when count is within 4 standard deviations (plus 1) of trials x rate."""
    expected = trials * rate
    return abs(count - expected) <= 4 * math.sqrt(trials * rate * (1 - rate)) + 1


def validate_workshop_api(v: Validator, config: dict[str, Any], workshop: WorkshopResult) -> None:
    """Checks that the raw API records have only the planned problems, at the configured rates."""
    messiness = config["workshop"]["messiness"]
    raw = workshop.raw_records
    clean = workshop.records
    tiers = {cell.tier for cell in workshop.cells}

    names = [b.name for b in workshop.benches]
    v.check("Each workbench name is unique within the country", len(set(names)) == len(names),
            f"{len(names)} names")
    v.check("Every raw GiftTier is clean", all(r["GiftTier"] in tiers for r in raw))
    v.check("Every raw ReportedAt is ISO 8601 UTC", all(ISO_TIMESTAMP.match(r["ReportedAt"]) for r in raw))
    v.check("No raw quantity is empty", all(r[name] != "" for r in raw for name in QUANTITY_FIELDS))
    unknown = sorted({code for r in clean for code in r["IssueCodes"].split(";") if code} - ISSUE_CODES)
    v.check("Every issue code is one of the planned problems", not unknown, ", ".join(unknown))

    # Every raw value must lead back to the clean value, except "heaps".
    age_text = {}
    for code, low, high, _ in AGE_RANGES:
        age_text[code] = code
        age_text[f"{low} to {high}"] = code
        age_text[f"{NUMBER_WORDS[low]}-ish to {NUMBER_WORDS[high]}"] = code
    mismatches = 0
    for r, c in zip(raw, clean):
        mismatches += age_text.get(r["AgeRange"]) != c["AgeRange"]
        mismatches += (r["ReportId"], r["WorkbenchName"], r["GiftTier"]) != (
            c["ReportId"], c["WorkbenchName"], c["GiftTier"])
        mismatches += r["ReportedAt"] != c["ReportedAt"]
        for name in QUANTITY_FIELDS:
            value, want = r[name], int(c[name])
            if value == "heaps":
                continue
            number, _, suffix = value.partition(" ")
            if suffix not in ("", QUANTITY_SUFFIX[name], QUANTITY_SUFFIX_SINGULAR[name]) or not re.fullmatch(
                    r"-?\d+", number):
                mismatches += 1
                continue
            mismatches += abs(int(number)) != want
    v.check("Raw values lead back to the clean values (except heaps)", mismatches == 0,
            f"{len(raw):,} records checked")

    originals = [c for c in clean if not c["IsDuplicate"]]
    n = len(originals)
    counts = {"AGE_RANGE_FORMAT": 0, "HEAPS": 0, "NEGATIVE_VALUE": 0, "QUANTITY_AS_TEXT": 0}
    for record in originals:
        for code in record["IssueCodes"].split(";"):
            if code in ISSUE_CODES and code != "DUPLICATE":
                counts[code.split(":")[0]] += 1
    duplicates = len(clean) - n
    rates = [("AGE_RANGE_FORMAT", n, (AGE_RANGE_FORMATS - 1) / AGE_RANGE_FORMATS),
             ("HEAPS", 3 * n, float(messiness["heapsRate"])),
             ("NEGATIVE_VALUE", 3 * n, float(messiness["negativeValueRate"])),
             ("QUANTITY_AS_TEXT", 3 * n, float(messiness["quantityAsTextRate"]))]
    off = [f"{code} {counts[code]} of {trials:,}" for code, trials, rate in rates
           if not _within_rate(counts[code], trials, rate)]
    if not _within_rate(duplicates, n, float(messiness["duplicateReportRate"])):
        off.append(f"DUPLICATE {duplicates} of {n:,}")
    v.check("Each problem's rate is close to its configured rate", not off, "; ".join(off))
    missing = [code for code, trials, rate in rates if rate > 0 and counts[code] == 0]
    if float(messiness["duplicateReportRate"]) > 0 and duplicates == 0:
        missing.append("DUPLICATE")
    detail = ", ".join(f"{code} {counts[code]}" for code in counts) + f", DUPLICATE {duplicates}"
    v.check("Each planned problem is in the data at least once", not missing,
            detail if not missing else "missing: " + ", ".join(missing))


def write_summary(v: Validator, config: dict[str, Any], config_digest: str, totals: dict[str, int],
                  coal: CoalResult, workshop: WorkshopResult, writer: OutputWriter) -> None:
    lines = ["# Validation Summary", "",
             f"Config SHA-256: `{config_digest}`", "",
             f"Result: **{'PASS' if not v.failed else 'FAIL'}** "
             f"({len(v.checks) - len(v.failed)} of {len(v.checks)} checks passed)", "",
             "## Row Counts", "", "| Table | Rows |", "| --- | ---: |"]
    lines += [f"| {name} | {count:,} |" for name, count in totals.items()]
    section = None
    for check in v.checks:
        if check.section != section:
            section = check.section
            lines += ["", f"## {section}", "", "| Check | Result | Detail |", "| --- | --- | --- |"]
        detail = check.detail.replace("|", "\\|")
        lines.append(f"| {check.name} | {'PASS' if check.passed else 'FAIL'} | {detail} |")
    lines += ["", "## Coal Position", "", "| Region | Naughty children | Demand (lumps) | Coverage |",
              "| --- | ---: | ---: | ---: |"]
    for region, demand in coal.region_demand.items():
        cover = coal.region_coverage.get(region)
        lines.append(f"| {region} | {coal.region_naughty[region]:,} | {demand:,} | "
                     f"{'' if cover is None else f'{cover:.2f}'} |")
    lines += ["", "## Gift Coverage", "", "| Tier | Age range | Demand | Supply | Coverage |",
              "| --- | --- | ---: | ---: | ---: |"]
    for cell in workshop.cells:
        supply = cell.supply(workshop.days)
        cover = f"{supply / cell.demand:.2f}" if cell.demand else ""
        lines.append(f"| {cell.tier} | {cell.age_range} | {cell.demand:,} | {supply:,} | {cover} |")
    lines += ["", "## Determinism", "",
              "Run the generator twice with the same config and compare the file hashes in `manifest.json` "
              "(`--compare-manifest <path>` does this).", ""]
    writer.write_text("validation/Summary.md", "\n".join(lines), "validation", "Summary")
