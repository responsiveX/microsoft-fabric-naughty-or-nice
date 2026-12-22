"""Dates of birth, genders, names, addresses, featured children, and ID assignment."""

from __future__ import annotations

import datetime as dt
from dataclasses import dataclass, field
from typing import Any

import numpy as np

from .families import Households
from .geography import STREET_TYPES, Geography
from .ids import Guids, generate
from .randomness import Randomness
from .reference import ReferenceData

MIN_SIBLING_GAP_DAYS = 275  # About nine months. Only twins may be born closer together.
EPOCH = dt.date(1970, 1, 1)

# Featured children. Attributes, including their IDs and their household IDs, are fixed regardless of seed.
# Scores are in hundredths.
FEATURED = [
    dict(key="timmy", first="Timothy", last="Nguyen", preferred="Little Timmy", male=True, age=3,
         city=("Sydney", "NSW"), dob_offset=201, temperament=0.0, current=5050, household=None,
         child_id="00000000-0000-4000-8000-000000000001", household_id="00000000-0000-4000-8000-100000000001"),
    dict(key="tilly", first="Matilda", last="Henderson", preferred="Tilly", male=False, age=9,
         city=("Ballarat", "VIC"), dob_offset=145, temperament=0.8, current=8800, household="henderson",
         child_id="00000000-0000-4000-8000-000000000002", household_id="00000000-0000-4000-8000-100000000002"),
    dict(key="hamish", first="Hamish", last="Henderson", preferred=None, male=True, age=7,
         city=("Ballarat", "VIC"), dob_offset=254, temperament=-0.3, current=None, household="henderson",
         child_id="00000000-0000-4000-8000-000000000003", household_id="00000000-0000-4000-8000-100000000002"),
    dict(key="jacko", first="Jack", last="O'Brien", preferred="Jacko", male=True, age=15,
         city=("Rockhampton", "QLD"), dob_offset=96, temperament=-1.6, current=2740, household=None,
         child_id="00000000-0000-4000-8000-000000000004", household_id="00000000-0000-4000-8000-100000000003"),
    dict(key="kirra", first="Kirra", last="Walker", preferred=None, male=False, age=0,
         city=("Hobart", "TAS"), dob_offset=60, temperament=0.5, current=9780, household=None,
         child_id="00000000-0000-4000-8000-000000000005", household_id="00000000-0000-4000-8000-100000000004"),
]


def add_years(day: dt.date, years: int) -> dt.date:
    try:
        return day.replace(year=day.year + years)
    except ValueError:  # 29 February in a non-leap year
        return day.replace(year=day.year + years, day=28)


def to_days(day: dt.date) -> int:
    return (day - EPOCH).days


def from_days(days: int) -> dt.date:
    return EPOCH + dt.timedelta(days=int(days))


def date_parts(days: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Returns (year, month * 100 + day) for an array of day numbers since 1970-01-01."""
    d = days.astype("datetime64[D]")
    years = d.astype("datetime64[Y]").astype(np.int64) + 1970
    months = d.astype("datetime64[M]").astype(np.int64) % 12 + 1
    day_of_month = (d - d.astype("datetime64[M]")).astype(np.int64) + 1
    return years, months * 100 + day_of_month


@dataclass
class Registry:
    """The Children's Registry. Child arrays share one order (featured children first, then household order),
    and so do household arrays. Code works with these positions; the GUIDs are only for output."""

    child_id: Guids
    child_household: np.ndarray
    child_age: np.ndarray
    child_dob: np.ndarray            # days since 1970-01-01
    child_male: np.ndarray
    child_first: np.ndarray          # index into first_names
    child_last: np.ndarray           # index into surnames
    child_preferred: np.ndarray      # index into preferred_names, -1 = none
    child_twin_group: np.ndarray
    child_temperament_override: np.ndarray  # NaN = use the random temperament
    child_current_override: np.ndarray      # -1 = no fixed current score (hundredths)
    household_id: Guids
    household_city: np.ndarray
    household_size: np.ndarray
    household_family_name: np.ndarray
    household_address: list[str]
    household_postcode: np.ndarray
    first_names: list[str]
    surnames: list[str]
    preferred_names: list[str]
    featured: dict[str, int] = field(default_factory=dict)  # key -> child index

    @property
    def child_city(self) -> np.ndarray:
        return self.household_city[self.child_household]


def _age_window(snapshot: dt.date, age: int) -> tuple[int, int]:
    """First and last day of birth (inclusive) that give ``age`` on ``snapshot``."""
    first = add_years(snapshot, -(age + 1)) + dt.timedelta(days=1)
    last = add_years(snapshot, -age)
    return to_days(first), to_days(last)


def _sample_dobs(ages: np.ndarray, snapshot: dt.date, rng: np.random.Generator) -> np.ndarray:
    result = np.zeros(len(ages), dtype=np.int64)
    for age in np.unique(ages):
        members = np.flatnonzero(ages == age)
        first, last = _age_window(snapshot, int(age))
        days = np.arange(first, last + 1)
        months = days.astype("datetime64[D]").astype("datetime64[M]").astype(np.int64) % 12 + 1
        weights = np.where((months == 9) | (months == 10), 1.06, 1.0)
        result[members] = rng.choice(days, size=len(members), p=weights / weights.sum())
    return result


def _twin_leaders(twin_group: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """For twin children, returns (member indices, leader index for each member)."""
    members = np.flatnonzero(twin_group >= 0)
    groups = twin_group[members]
    _, first_position, inverse = np.unique(groups, return_index=True, return_inverse=True)
    leaders = members[first_position][inverse]
    return members, leaders


def _assign_dobs(households: Households, snapshot: dt.date, rng: np.random.Generator) -> np.ndarray:
    ages = households.child_age
    dob = _sample_dobs(ages, snapshot, rng)
    twin_members, twin_leader = _twin_leaders(households.child_twin_group)
    dob[twin_members] = dob[twin_leader]
    leader_of = np.arange(len(ages))
    leader_of[twin_members] = twin_leader
    hh = households.child_household
    for _ in range(500):
        order = np.lexsort((dob, hh))
        a, b = order[:-1], order[1:]
        same = hh[a] == hh[b]
        twins = (households.child_twin_group[a] >= 0) & (households.child_twin_group[a] == households.child_twin_group[b])
        bad = same & ~twins & (dob[b] - dob[a] < MIN_SIBLING_GAP_DAYS)
        if not bad.any():
            return dob
        pick_b = rng.random(int(bad.sum())) < 0.5
        victims = np.where(pick_b, b[bad], a[bad])
        victims = np.unique(leader_of[victims])
        dob[victims] = _sample_dobs(ages[victims], snapshot, rng)
        dob[twin_members] = dob[twin_leader]
    raise RuntimeError("Could not space sibling dates of birth; check the family settings")


def _dedupe_first_names(first: np.ndarray, male: np.ndarray, hh: np.ndarray, male_count: int,
                        reference: ReferenceData, rng: np.random.Generator) -> None:
    for _ in range(100):
        order = np.lexsort((first, hh))
        a, b = order[:-1], order[1:]
        dup = b[(hh[a] == hh[b]) & (first[a] == first[b])]
        if len(dup) == 0:
            return
        boys = dup[male[dup]]
        girls = dup[~male[dup]]
        first[boys] = rng.choice(len(reference.male.names), size=len(boys), p=reference.male.weights)
        first[girls] = male_count + rng.choice(len(reference.female.names), size=len(girls),
                                               p=reference.female.weights)
    raise RuntimeError("Could not give siblings distinct first names")


def build_registry(config: dict[str, Any], geography: Geography, households: Households,
                   reference: ReferenceData, randomness: Randomness, log=print) -> Registry:
    generation = config["generation"]
    children_cfg = config["children"]
    snapshot: dt.date = generation["snapshotDate"]
    country = str(generation["countryCode"])
    n = len(households.child_age)
    hh = households.child_household
    n_households = len(households.household_size)

    # Dates of birth.
    dob = _assign_dobs(households, snapshot, randomness.stream("people/dob"))

    # Gender. Twins are identical (same gender) at the configured rate.
    rng = randomness.stream("people/gender")
    male = rng.random(n) < float(children_cfg["maleRate"])
    twin_members, twin_leader = _twin_leaders(households.child_twin_group)
    identical = rng.random(len(twin_members)) < float(children_cfg["identicalTwinRate"])
    male[twin_members[identical]] = male[twin_leader[identical]]

    # First names, distinct within a household.
    rng = randomness.stream("people/first-names")
    male_count = len(reference.male.names)
    first_names = reference.male.names + reference.female.names
    first = np.empty(n, dtype=np.int32)
    first[male] = rng.choice(male_count, size=int(male.sum()), p=reference.male.weights)
    first[~male] = male_count + rng.choice(len(reference.female.names), size=int((~male).sum()),
                                           p=reference.female.weights)
    _dedupe_first_names(first, male, hh, male_count, reference, rng)

    # Family names, with one differently named child in blended families.
    rng = randomness.stream("people/surnames")
    surname_count = len(reference.surnames.names)
    family_name = rng.choice(surname_count, size=n_households, p=reference.surnames.weights).astype(np.int32)
    last = family_name[hh].copy()
    multi = np.flatnonzero(households.household_size >= 2)
    blended_count = int(np.floor(len(multi) * float(children_cfg["blendedFamilyRate"]) + 0.5))
    blended = np.sort(rng.choice(multi, size=blended_count, replace=False))
    household_start = np.searchsorted(hh, np.arange(n_households))
    member = household_start[blended] + (rng.random(blended_count) * households.household_size[blended]).astype(np.int64)
    new_names = rng.choice(surname_count, size=blended_count, p=reference.surnames.weights).astype(np.int32)
    for _ in range(100):
        clash = new_names == family_name[blended]
        if not clash.any():
            break
        new_names[clash] = rng.choice(surname_count, size=int(clash.sum()), p=reference.surnames.weights)
    last[member] = new_names

    # Casual names.
    preferred_names = sorted({d["Diminutive"] for d in reference.diminutives})
    options: dict[tuple[int, str], list[int]] = {}
    for row in reference.diminutives:
        for index, name in enumerate(first_names):
            if name == row["FirstName"]:
                options.setdefault((index, row["Form"]), []).append(preferred_names.index(row["Diminutive"]))
    little_max = int(children_cfg["littleFormMaxAge"])
    form_is_little = households.child_age <= little_max
    option_count = np.zeros((len(first_names), 2), dtype=np.int64)
    option_table = np.full((len(first_names), 2, 8), -1, dtype=np.int64)
    for (index, form), values in options.items():
        column = 0 if form == "Little" else 1
        option_count[index, column] = len(values)
        option_table[index, column, :len(values)] = values
    form_column = np.where(form_is_little, 0, 1)
    eligible = np.flatnonzero(option_count[first, form_column] > 0)
    rng = randomness.stream("people/casual-names")
    casual_count = min(len(eligible), int(np.floor(n * float(children_cfg["casualNameRate"]) + 0.5)))
    chosen = np.sort(rng.choice(eligible, size=casual_count, replace=False))
    preferred = np.full(n, -1, dtype=np.int32)
    pick = (rng.random(casual_count) * option_count[first[chosen], form_column[chosen]]).astype(np.int64)
    preferred[chosen] = option_table[first[chosen], form_column[chosen], pick]

    # Addresses: unique within each city.
    streets = reference.street_names
    max_number = int(children_cfg["maxStreetNumber"])
    space = len(streets) * len(STREET_TYPES) * max_number
    addresses: list[str] = [""] * n_households
    postcodes = np.zeros(n_households, dtype=np.int32)
    city_of_household = households.household_city
    for city in range(len(geography.city_names)):
        members = np.flatnonzero(city_of_household == city)
        if len(members) > space * 0.8:
            raise RuntimeError(f"Not enough street names for {len(members):,} households in "
                               f"{geography.city_names[city]}")
        rng = randomness.stream(f"addresses/city/{city}")
        slots = rng.choice(space, size=len(members), replace=False)
        numbers = slots % max_number + 1
        types = (slots // max_number) % len(STREET_TYPES)
        names = slots // (max_number * len(STREET_TYPES))
        units = rng.random(len(members)) < float(children_cfg["unitAddressRate"])
        unit_numbers = rng.integers(1, 21, size=len(members))
        for i, household in enumerate(members.tolist()):
            number = f"{unit_numbers[i]}/{numbers[i]}" if units[i] else str(numbers[i])
            addresses[household] = f"{number} {streets[names[i]]} {STREET_TYPES[types[i]]}"
        postcodes[members] = rng.integers(geography.city_postcode_from[city], geography.city_postcode_to[city] + 1,
                                          size=len(members))

    temperament_override = np.full(n, np.nan)
    current_override = np.full(n, -1, dtype=np.int32)

    # Featured children replace generated children of the same city and age.
    featured: dict[str, int] = {}
    child_city = city_of_household[hh]
    size_of_child = households.household_size[hh]
    used_households: set[int] = set()
    by_household: dict[str, list[dict]] = {}
    for spec in FEATURED:
        if spec["household"]:
            by_household.setdefault(spec["household"], []).append(spec)
    for spec in FEATURED:
        city = geography.city_index(*spec["city"])
        if spec["household"]:
            if spec["key"] in featured:
                continue
            group = by_household[spec["household"]]
            wanted_ages = sorted(s["age"] for s in group)
            candidates = np.flatnonzero((child_city == city) & (size_of_child == len(group))
                                        & (households.child_age == group[0]["age"]))
            found = None
            for child in candidates.tolist():
                household = int(hh[child])
                start = household_start[household]
                ages = sorted(households.child_age[start:start + len(group)].tolist())
                if ages == wanted_ages and household not in used_households:
                    found = household
                    break
            if found is None:
                raise RuntimeError(f"No {len(group)}-child household with ages {wanted_ages} in "
                                   f"{spec['city'][0]} for the featured children")
            used_households.add(found)
            start = household_start[found]
            for s in group:
                child = start + int(np.flatnonzero(households.child_age[start:start + len(group)] == s["age"])[0])
                featured[s["key"]] = child
        else:
            candidates = np.flatnonzero((child_city == city) & (size_of_child == 1)
                                        & (households.child_age == spec["age"]))
            candidates = [c for c in candidates.tolist() if int(hh[c]) not in used_households]
            if not candidates:
                raise RuntimeError(f"No only child aged {spec['age']} in {spec['city'][0]} for featured child "
                                   f"{spec['key']}")
            featured[spec["key"]] = candidates[0]
            used_households.add(int(hh[candidates[0]]))

    for spec in FEATURED:
        child = featured[spec["key"]]
        household = int(hh[child])
        first[child] = first_names.index(spec["first"])
        last[child] = reference.surnames.index_of(spec["last"])
        family_name[household] = last[child]
        preferred[child] = preferred_names.index(spec["preferred"]) if spec["preferred"] else -1
        male[child] = spec["male"]
        dob[child] = to_days(add_years(snapshot, -spec["age"]) - dt.timedelta(days=spec["dob_offset"]))
        households.child_twin_group[child] = -1
        temperament_override[child] = spec["temperament"]
        if spec["current"] is not None:
            current_override[child] = spec["current"]

    # Order: featured children first, then everyone else in household order. IDs are GUIDs; featured
    # children and their households get fixed GUIDs so demo scripts can reference them.
    featured_children = [featured[spec["key"]] for spec in FEATURED]
    rest = np.setdiff1d(np.arange(n), featured_children, assume_unique=False)
    order = np.concatenate([np.array(featured_children, dtype=np.int64), rest])
    position = np.empty(n, dtype=np.int64)
    position[order] = np.arange(n)
    child_id = generate(randomness, country, "child", n)
    household_id = generate(randomness, country, "household", n_households)
    for spec in FEATURED:
        child_id.set(int(position[featured[spec["key"]]]), spec["child_id"])
        household_id.set(int(hh[featured[spec["key"]]]), spec["household_id"])
    log(f"  children named and housed: {n:,}")
    return Registry(
        child_id=child_id,
        child_household=hh[order],
        child_age=households.child_age[order],
        child_dob=dob[order],
        child_male=male[order],
        child_first=first[order],
        child_last=last[order],
        child_preferred=preferred[order],
        child_twin_group=households.child_twin_group[order],
        child_temperament_override=temperament_override[order],
        child_current_override=current_override[order],
        household_id=household_id,
        household_city=households.household_city,
        household_size=households.household_size,
        household_family_name=family_name,
        household_address=addresses,
        household_postcode=postcodes,
        first_names=first_names,
        surnames=reference.surnames.names,
        preferred_names=preferred_names,
        featured={key: int(position[child]) for key, child in featured.items()},
    )
