"""Gift demand, workbench production, and the messy Workshop API (WRAP) records.

Each workbench fills the sleigh sack of one country, so every workbench and API record carries the
country's CountryCode. The API filters by it, and pages are counted within one country.
"""

from __future__ import annotations

import datetime as dt
import math
from dataclasses import dataclass, field
from typing import Any

import numpy as np

from .geography import largest_remainder
from .ids import generate
from .output import OutputWriter
from .randomness import Randomness
from .scores import NICE_TIERS

AGE_RANGES = [("0-2", 0, 2, "Babies and Toddlers"), ("3-5", 3, 5, "Preschool"), ("6-8", 6, 8, "Early Primary"),
              ("9-12", 9, 12, "Upper Primary"), ("13-15", 13, 15, "Young Teens"), ("16-17", 16, 17, "Older Teens")]
NUMBER_WORDS = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
                "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen"]
AGE_RANGE_FORMATS = 3  # The clean code, "6 to 8", and "six-ish to eight".
ROWS = ["Tinsel Row", "Holly Lane", "Candy Cane Alley", "Gingerbread Corner", "Snowflake Hall",
        "Mistletoe Mezzanine", "Bauble Bay", "Sleighbell Wing", "Peppermint Place", "Jingle Junction",
        "Pudding Lane", "Reindeer Run"]
ELVES = ["Tinsel", "Sprocket", "Holly", "Juniper", "Nutmeg", "Clove", "Twinkle", "Buttons", "Snowdrop", "Pudding"]
QUANTITY_FIELDS = ["GiftsOnHand", "ProductionRatePerDay", "ElvesAssigned"]
QUANTITY_SUFFIX = {"GiftsOnHand": "gifts", "ProductionRatePerDay": "per day", "ElvesAssigned": "elves"}
QUANTITY_SUFFIX_SINGULAR = {"GiftsOnHand": "gift", "ProductionRatePerDay": "per day", "ElvesAssigned": "elf"}
API_COLUMNS = ["ApiPage", "ReportId", "CountryCode", "WorkbenchName", "GiftTier", "AgeRange", "GiftsOnHand",
               "ProductionRatePerDay", "ElvesAssigned", "ReportedAt", "ReportedBy"]
# Every issue code a record can have. <field> is one of QUANTITY_FIELDS.
ISSUE_CODES = {"AGE_RANGE_FORMAT", "DUPLICATE"} | {f"{issue}:{name}" for issue in
                                                   ("HEAPS", "NEGATIVE_VALUE", "QUANTITY_AS_TEXT")
                                                   for name in QUANTITY_FIELDS}


def age_range_index(ages: np.ndarray) -> np.ndarray:
    index = np.zeros(len(ages), dtype=np.int64)
    for i, (_, low, _, _) in enumerate(AGE_RANGES):
        index[ages >= low] = i
    return index


@dataclass
class Cell:
    tier: str
    age_range: str
    label: str
    demand: int
    configured_coverage: float
    on_hand: int = 0
    rate: int = 0
    benches: list[int] = field(default_factory=list)  # indices into WorkshopResult.benches

    def supply(self, days: int) -> int:
        return self.on_hand + self.rate * days


@dataclass
class Bench:
    number: int          # 1-based position, used for the name, ordering, and random streams
    workbench_id: str    # GUID
    name: str
    cell: int
    on_hand: int
    rate: int
    elves: int


@dataclass
class WorkshopResult:
    country_code: str
    cells: list[Cell]
    benches: list[Bench]
    days: int
    records: list[dict[str, Any]]       # clean records in API order
    raw_records: list[dict[str, str]]   # raw API values in the same order


def _age_range_text(code: str, low: int, high: int, choice: int) -> str:
    return [code, f"{low} to {high}", f"{NUMBER_WORDS[low]}-ish to {NUMBER_WORDS[high]}"][choice]


def _quantity_text(value: int, name: str) -> str:
    """A quantity with its unit, for example "1200 gifts" or "1 elf"."""
    suffix = QUANTITY_SUFFIX_SINGULAR[name] if value == 1 else QUANTITY_SUFFIX[name]
    return f"{value} {suffix}"


def build_workshop(config: dict[str, Any], snapshot: dict[str, np.ndarray], randomness: Randomness) -> WorkshopResult:
    workshop = config["workshop"]
    generation = config["generation"]
    country = str(generation["countryCode"])
    snapshot_date: dt.date = generation["snapshotDate"]
    days = (generation["christmasEve"] - snapshot_date).days
    report_days = int(workshop["reportDays"])

    nice = snapshot["outcome"] < 4
    ranges = age_range_index(snapshot["age"])
    cells: list[Cell] = []
    benches: list[Bench] = []
    for t, tier in enumerate(NICE_TIERS):
        for r, (code, _, _, label) in enumerate(AGE_RANGES):
            demand = int((nice & (snapshot["outcome"] == t) & (ranges == r)).sum())
            coverage = float(workshop["coverage"][tier][code])
            cell = Cell(tier, code, label, demand, coverage)
            rng = randomness.stream(f"workshop/cell/{tier}/{code}")
            supply = int(round(demand * coverage))
            share = float(rng.uniform(*workshop["onHandShareOfSupply"]))
            cell.rate = int(round(supply * (1 - share) / days))
            cell.on_hand = supply - cell.rate * days
            count = int(rng.integers(workshop["workbenchesPerCell"][0], workshop["workbenchesPerCell"][1] + 1))
            weights = rng.uniform(0.5, 1.5, size=count)
            bench_on_hand = largest_remainder(cell.on_hand, weights)
            bench_rate = largest_remainder(cell.rate, weights)
            per_elf = float(workshop["giftsPerElfPerDay"][tier])
            for b in range(count):
                elves = max(1, int(round(bench_rate[b] / per_elf)) + int(rng.integers(-1, 2)))
                number = len(benches) + 1
                cell.benches.append(len(benches))
                benches.append(Bench(number, "", f"Bench {number:02d} - {ROWS[len(cells) % len(ROWS)]}",
                                     len(cells), int(bench_on_hand[b]), int(bench_rate[b]), elves))
            cells.append(cell)
    bench_ids = generate(randomness, country, "workbench", len(benches)).text().to_pylist()
    for bench, bench_id in zip(benches, bench_ids):
        bench.workbench_id = bench_id

    # Daily reports, ending on snapshotDate. The final day's values match the targets.
    jitter = float(workshop["dailyProductionJitter"])
    reports = []
    for bench in benches:
        rng = randomness.stream(f"workshop/reports/{bench.number}")
        on_hand = bench.on_hand
        elves = bench.elves
        daily = []
        for back in range(report_days):
            day = snapshot_date - dt.timedelta(days=back)
            rate = bench.rate if back == 0 else int(round(bench.rate * rng.uniform(1 - jitter, 1 + jitter)))
            reported_elves = bench.elves if back == 0 else max(1, elves + int(rng.choice([-1, 0, 0, 0, 1])))
            moment = dt.datetime.combine(day, dt.time(int(rng.integers(8, 18)), int(rng.integers(0, 60)),
                                                      int(rng.integers(0, 60))))
            daily.append({"date": day, "moment": moment, "bench": bench.number, "WorkbenchId": bench.workbench_id,
                          "WorkbenchName": bench.name, "GiftTier": cells[bench.cell].tier, "AgeRange": cells[bench.cell].age_range,
                          "GiftsOnHand": max(on_hand, 0), "ProductionRatePerDay": rate,
                          "ElvesAssigned": reported_elves})
            on_hand -= rate
        reports.extend(daily)
    reports.sort(key=lambda r: (r["date"], r["bench"]))

    # Duplicates sit just after (or a couple of records after) the original.
    messiness = workshop["messiness"]
    rng = randomness.stream("workshop/duplicates")
    keyed = []
    for i, report in enumerate(reports):
        keyed.append((float(i), report, None))
        if rng.random() < float(messiness["duplicateReportRate"]):
            keyed.append((i + int(rng.integers(0, 3)) + 0.5, report, i))
    keyed.sort(key=lambda item: item[0])

    rng = randomness.stream("workshop/messiness")
    page_size = int(workshop["apiPageSize"])
    report_ids = generate(randomness, country, "workshop-report", len(keyed)).text().to_pylist()
    original_position: dict[int, int] = {}
    original_by: dict[int, str] = {}
    original_raw: dict[int, dict[str, str]] = {}
    records: list[dict[str, Any]] = []
    raw_records: list[dict[str, str]] = []
    for position, (key, report, duplicate_of) in enumerate(keyed):
        report_id = report_ids[position]
        page = position // page_size + 1
        if duplicate_of is None:
            issues: list[str] = []
            code = report["AgeRange"]
            _, low, high, _ = next(a for a in AGE_RANGES if a[0] == code)
            age_choice = int(rng.integers(AGE_RANGE_FORMATS))
            age_text = _age_range_text(code, low, high, age_choice)
            if age_choice:
                issues.append("AGE_RANGE_FORMAT")
            raw = {"GiftTier": report["GiftTier"], "AgeRange": age_text}
            thresholds = np.cumsum([messiness["heapsRate"], messiness["negativeValueRate"],
                                    messiness["quantityAsTextRate"]])
            for name in QUANTITY_FIELDS:
                value = int(report[name])
                u = rng.random()
                if u < thresholds[0]:
                    raw[name] = "heaps"
                    issues.append(f"HEAPS:{name}")
                elif u < thresholds[1] and value > 0:
                    raw[name] = f"-{value}"
                    issues.append(f"NEGATIVE_VALUE:{name}")
                elif u < thresholds[2]:
                    raw[name] = _quantity_text(value, name)
                    issues.append(f"QUANTITY_AS_TEXT:{name}")
                else:
                    raw[name] = str(value)
            raw["ReportedAt"] = report["moment"].strftime("%Y-%m-%dT%H:%M:%SZ")
            raw["ReportedBy"] = ELVES[int(rng.integers(len(ELVES)))]
            original_position[int(key)] = position
            original_by[int(key)] = raw["ReportedBy"]
            original_raw[int(key)] = raw
            issue_text = ";".join(issues)
        else:
            raw = dict(original_raw[duplicate_of])
            others = [e for e in ELVES if e != original_by[duplicate_of]]
            raw["ReportedBy"] = others[int(rng.integers(len(others)))]
            issue_text = ";".join(["DUPLICATE"] + [i for i in records[original_position[duplicate_of]]
                                                   ["IssueCodes"].split(";") if i])
        raw_records.append({"ApiPage": str(page), "ReportId": report_id, "CountryCode": country,
                            "WorkbenchName": report["WorkbenchName"],
                            **raw})
        records.append({"ReportId": report_id, "ApiPage": page, "CountryCode": country,
                        "WorkbenchId": report["WorkbenchId"], "WorkbenchName": report["WorkbenchName"],
                        "GiftTier": report["GiftTier"], "AgeRange": report["AgeRange"],
                        "GiftsOnHand": report["GiftsOnHand"], "ProductionRatePerDay": report["ProductionRatePerDay"],
                        "ElvesAssigned": report["ElvesAssigned"],
                        "ReportedAt": report["moment"].strftime("%Y-%m-%dT%H:%M:%SZ"),
                        "ReportDate": report["date"].isoformat(),
                        "IsDuplicate": duplicate_of is not None,
                        "DuplicateOfReportId": (records[original_position[duplicate_of]]["ReportId"]
                                                if duplicate_of is not None else None),
                        "IssueCodes": issue_text})
    return WorkshopResult(country, cells, benches, days, records, raw_records)


def write_workshop(result: WorkshopResult, writer: OutputWriter, log=print) -> None:
    writer.write_rows("workshop-api/Workbench.csv",
                      ["WorkbenchId", "CountryCode", "WorkbenchName", "GiftTier", "AgeRange"],
                      [[b.workbench_id, result.country_code, b.name, result.cells[b.cell].tier,
                        result.cells[b.cell].age_range] for b in result.benches], "workshop-api", "Workbench")
    writer.write_rows("workshop-api/WorkshopApiRecords.csv", API_COLUMNS,
                      [[r[c] for c in API_COLUMNS] for r in result.raw_records], "workshop-api", "WorkshopApiRecords")
    clean_columns = ["ReportId", "ApiPage", "CountryCode", "WorkbenchId", "WorkbenchName", "GiftTier", "AgeRange", "GiftsOnHand",
                     "ProductionRatePerDay", "ElvesAssigned", "ReportedAt", "ReportDate", "IsDuplicate",
                     "DuplicateOfReportId", "IssueCodes"]
    writer.write_rows("validation/WorkshopProductionClean.csv", clean_columns,
                      [[("true" if r[c] else "false") if c == "IsDuplicate" else r[c] for c in clean_columns]
                       for r in result.records], "validation", "WorkshopProductionClean")
    rows = []
    for cell in result.cells:
        supply = cell.supply(result.days)
        coverage = supply / cell.demand if cell.demand else None
        required = max(0, math.ceil((cell.demand - cell.on_hand) / result.days))
        rows.append([result.country_code, cell.tier, cell.age_range, cell.label, len(cell.benches),
                     sum(result.benches[b].elves for b in cell.benches), cell.demand, cell.on_hand, cell.rate,
                     result.days, supply, "" if coverage is None else f"{coverage:.4f}",
                     f"{cell.configured_coverage:.2f}", supply - cell.demand, required])
    writer.write_rows("validation/GiftSupplyDemandExpected.csv",
                      ["CountryCode", "GiftTier", "AgeRange", "AgeRangeLabel", "Workbenches", "ElvesAssigned",
                       "DemandGifts", "GiftsOnHand", "ProductionRatePerDay", "DaysToChristmasEve", "SupplyByChristmasEve",
                       "CoverageRatio", "ConfiguredCoverage", "ProductionGap", "RequiredProductionRatePerDay"],
                      rows, "validation", "GiftSupplyDemandExpected")
    log(f"  workshop: {len(result.benches)} workbenches, {len(result.raw_records):,} API records")
