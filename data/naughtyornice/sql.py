"""Writes the Children's Registry tables for Azure SQL."""

from __future__ import annotations

from typing import Any

import numpy as np
import pyarrow as pa

from .geography import Geography
from .output import OutputWriter, take_strings
from .people import Registry


def write_sql(config: dict[str, Any], geography: Geography, registry: Registry, writer: OutputWriter,
              log=print) -> dict[str, int]:
    generation = config["generation"]
    limit = int(generation["csvPartRowLimit"])
    country = str(generation["countryCode"])

    writer.write_rows(
        "sql/Region.csv",
        ["CountryCode", "RegionCode", "RegionName", "RegionType", "DeliveryOrder", "TimeZone",
         "UtcOffsetChristmasEve"],
        [[country, r["RegionCode"], r["RegionName"], r["RegionType"], int(r["DeliveryOrder"]), r["TimeZone"],
          r["UtcOffsetChristmasEve"]] for r in geography.regions],
        "sql", "Region")

    city_ids = geography.city_ids.text()
    writer.write_rows(
        "sql/City.csv", ["CityId", "CountryCode", "RegionCode", "CityName", "Latitude", "Longitude"],
        [[geography.city_ids.text_at(i), country, geography.region_codes[geography.city_region[i]],
          geography.city_names[i], geography.city_lat[i], geography.city_long[i]]
         for i in range(len(geography.city_names))],
        "sql", "City")

    postcodes = pa.array([f"{i:04d}" for i in range(10000)])
    regions = pa.array(geography.region_codes)
    household_region = geography.city_region[registry.household_city]
    addresses = pa.array(registry.household_address, type=pa.string())
    surnames = pa.array(registry.surnames)
    household = pa.table({
        "HouseholdId": registry.household_id.text(),
        "FamilyName": take_strings(surnames, registry.household_family_name),
        "StreetAddress": addresses,
        "CityId": take_strings(city_ids, registry.household_city),
        "CountryCode": pa.repeat(country, len(household_region)),
        "RegionCode": take_strings(regions, household_region),
        "Postcode": take_strings(postcodes, registry.household_postcode),
        "ChildCount": pa.array(registry.household_size.astype(np.int32)),
    })
    writer.write_parts("sql/Household", household, "sql", "Household", limit)
    log(f"  Household: {household.num_rows:,} rows")

    hh = registry.child_household
    child = pa.table({
        "ChildId": registry.child_id.text(),
        "HouseholdId": take_strings(registry.household_id.text(), hh),
        "FirstName": take_strings(pa.array(registry.first_names), registry.child_first),
        "LastName": take_strings(surnames, registry.child_last),
        "PreferredName": take_strings(pa.array(registry.preferred_names), np.maximum(registry.child_preferred, 0),
                                      registry.child_preferred < 0),
        "DateOfBirth": pa.array(registry.child_dob.astype("datetime64[D]")),
        "Gender": take_strings(pa.array(["Female", "Male"]), registry.child_male.astype(np.int64)),
    })
    writer.write_parts("sql/Child", child, "sql", "Child", limit)
    log(f"  Child: {child.num_rows:,} rows")
    return {"Household": household.num_rows, "Child": child.num_rows}
