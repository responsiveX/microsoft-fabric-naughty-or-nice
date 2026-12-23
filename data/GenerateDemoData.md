# GenerateDemoData.md

<!-- markdownlint-disable MD001 MD022 MD024 MD025 -->

## Naughty or Nice Demo Data Generation Plan

### Festive Tech Calendar 2026

---

# Overview

This document defines the rules for generating the demo data used in the **North Pole DataWorks** session (see the video [Microsoft Fabric End to End: Building Santa's Naughty or Nice List](https://www.youtube.com/watch?v=TIFeBbe3RyQ)).

The data is produced in three stages:

1. **Generate.** A Python script generates every dataset in a single run and writes them as CSV files. Generating everything in one pass is what guarantees referential consistency across files. For example, every child in the Great Scroll Archive exists in the Children's Registry, and coal demand matches the children on the Naughty list.
2. **Load.** A separate Python loader (`northpoleloader`) loads the CSVs into their destinations: Azure SQL Database, Azure Cosmos DB, Azure Blob Storage, the mock Workshop API (an endpoint in the North Pole Hotline web app, which reads its records from Blob Storage), and a Fabric Lakehouse. The loader also converts the CSVs into each destination's format (for example, Cosmos DB JSON documents and coal supplier `.xlsx` files). Loading must be resumable.
3. **Demo.** Fabric pipelines, notebooks, dataflows, and real-time processing consume the loaded data.

This document covers stage 1 only, plus the output conventions stage 2 depends on. **The generator writes CSV only.** It never writes JSON, Excel, or any other destination format.

The goals are:

- Use realistic Australian volumes: roughly one record for every child in Australia
- Produce believable families, locations, names, and behaviour histories
- Hit exact, configurable list outcomes (coal rate, bubble rate)
- Plant specific, discoverable findings for the Chapter 8 analytics
- Provide deliberately messy source data for the cleansing demos
- Produce identical output for identical configuration (including the seed)
- Produce output that can be loaded in resumable chunks

---

# Configuration Settings

Every value below is configurable. The generator reads these settings from a config file (for example `data/config/generate-config.yaml`), and command-line arguments can override them. The defaults shown produce the dataset the session is designed around.

Changing any setting, including the seed, changes the output. With identical settings, the output must be byte-for-byte identical.

```yaml
generation:
  seed: 20261224                  # Master seed. All randomness derives from this.
  countryCode: AU                 # ISO 3166-1 alpha-2. Value of the Fabric pipeline "CountryCode" parameter.
  scoringYear: 2026               # The current Christmas.
  snapshotDate: 2026-12-01        # "Today" in the data. Ages, current scores, and inventory are as of this date.
  christmasEve: 2026-12-24        # Delivery date used for supply versus demand.
  outputDirectory: data/output    # Root for all generated files. Not committed to git.
  csvPartRowLimit: 1000000        # Max rows per CSV part file for large tables.

children:
  totalChildren: 5850000          # Children aged 0-17 in Australia. Confirmed.
  minAge: 0
  maxAge: 17
  maleRate: 0.513                 # Remainder female.
  onlyChildRate: 0.23             # Share of children with no siblings.
  familySizeWeights:              # Share of multi-child families by number of children.
    2: 0.58
    3: 0.29
    4: 0.09
    5: 0.03
    6: 0.01
  twinRate: 0.025                 # Chance that a sibling added to a family is a twin of an existing sibling.
  blendedFamilyRate: 0.06         # Share of multi-child families where one child has a different surname.
  casualNameRate: 0.03            # Share of children with a casual PreferredName ("Little Timmy").
  cityWeightJitter: 0.15          # +/- random variation applied to each city's weight.
  regionShareJitter: 0.0          # Keep 0 so region totals match the ABS shares exactly.

scores:
  coalRate: 0.06                  # Share of children on the Naughty list in the current snapshot.
  bubbleRate: 0.10                # Share of children On the Bubble in the current snapshot.
  bubbleMin: 45.00
  bubbleMax: 55.00
  newbornStartingScore: 100.00
  meanReversion: 0.35             # Pull toward the age-typical score each year.
  traitWeight: 6.0                # Strength of each child's persistent temperament.
  ageExpectationShift: 1.0        # Weight of the change in typical score from last year's age to this year's.
  historyCoalRateRange: [0.05, 0.07]
  historyBubbleRateRange: [0.09, 0.11]
  maxHistoryYears: null           # null = every scored Christmas. Set a number to cap the length of each child's yearlyOutcomes array.
  santaNoteRate: 0.35             # Share of history records that include one of Santa's notes.
  noteTranscriptionErrorRate: 0.10

coal:
  lumpsPerScuttle: 20             # Matches "The Full Scuttle" = 20 lumps.
  lumpsPerTonne: 400
  weeksOfSpreadsheets: 6          # Weekly files per supplier, ending at the last Friday on or before snapshotDate.
  normalCoverage: [1.15, 1.50]    # Supply / demand at Christmas Eve for normal regions.
  shortageRegion: QLD
  shortageCoverage: [0.55, 0.70]
  shortageDepot: LS-QLD-ROK       # The depot that carries most of the shortfall.
  overproductionRegion: TAS
  overproductionCoverage: [4.0, 6.0]
  includeIncidentFile: true       # Generates the Chapter 9 "brand-new column" spreadsheet.

workshop:
  workbenchesPerCell: [3, 6]      # Workbenches per gift tier x age range.
  reportDays: 14                  # Daily reports per workbench, ending on snapshotDate.
  apiPageSize: 100
  onHandShareOfSupply: [0.70, 0.85]
  giftsPerElfPerDay:
    Sleigh-Grade: 20
    Big Bow: 45
    Under the Tree: 90
    Stocking Stuffer: 250
  messiness:
    quantityAsTextRate: 0.15
    heapsRate: 0.005
    negativeValueRate: 0.003
    duplicateReportRate: 0.02
```

---

# Determinism

The generator must produce identical output for identical configuration.

- **One master seed.** Each component (children, names, scores, coal, workshop, and so on) gets its own random stream, derived from the master seed and the component's name using `numpy.random.SeedSequence`. Adding a new component must not shift the random numbers used by existing ones.
- **Stable hashing.** Turn component names into integers with `hashlib.sha256`, never Python's built-in `hash()`, which is randomized per process.
- **No wall-clock dates.** All dates come from `snapshotDate`, `scoringYear`, and `christmasEve`. Nothing uses "today".
- **Fixed processing order.** Process regions, cities, and households in a documented order (region `DeliveryOrder`, then city order in this document, then generation sequence). If parallelism is used, each worker gets a seed derived from its partition key, and output is written in partition order.
- **Pinned dependencies.** NumPy may change distribution algorithms between versions. Pin exact package versions in `requirements.txt`.
- **Invariant formatting.** Format numbers, dates, and decimals explicitly. Do not rely on locale.
- **Deterministic GUIDs.** Every ID is a GUID (see [IDs](#ids)), derived from the seed, never from `uuid.uuid4()`.
- **Verification.** The run writes `manifest.json` with a SHA-256 hash for every file. Two runs with the same config must produce identical manifests (excluding the run timestamp).

---

# Output Conventions

## Folder Layout

Output is grouped by destination so the loader knows where each file goes.

```text
data/output/
  manifest.json
  sql/
    Region.csv
    City.csv
    Household/part-00001.csv ...
    Child/part-00001.csv ...
  cosmos/
    GreatScrollArchive/part-00001.csv ...
  blob/
    coal-chute/
      AU/
        LumpsAndSons_2026-11-27.csv ...
        SootHappens_2026-11-27.csv ...
        Scuttlebutt_2026-11-27.csv ...
    coal-chute-incidents/
      AU/
        Scuttlebutt_2026-12-04.csv
  workshop-api/
    Workbench.csv
    WorkshopApiRecords.csv
  lakehouse/
    CurrentNiceScore/part-00001.csv ...
  validation/
    CoalSupplyExpected.csv
    CoalDemandExpected.csv
    GiftSupplyDemandExpected.csv
    WorkshopProductionClean.csv
    Summary.md
```

`data/output/` must be added to `.gitignore` when the generator is built. Only the generator, config, reference lists, and this plan are committed.

## CSV Format

- UTF-8 without a byte order mark
- Comma-delimited, with a header row
- Fields quoted only when needed (names like `O'Brien` are fine unquoted; values with commas are quoted)
- LF line endings
- Dates as `YYYY-MM-DD`, timestamps as ISO 8601 UTC (`2026-12-01T00:00:00Z`)
- Decimals use `.` and a fixed number of places (scores use 2)
- Empty field = null

**Exception:** coal supplier files and Workshop API records are messy on purpose. Their formats are defined in their own sections.

## Part Files and the Manifest

Large tables are split into part files of at most `csvPartRowLimit` rows. Part files are the unit of resumability for the loader: a part is either fully loaded or not loaded at all.

**Great Scroll Archive exception:** the loader builds one Cosmos DB document per child from all of that child's rows, so a child's rows must never be split across part files. Rows are grouped by `ChildId` (in Child file order), then sorted by `Year`, and a new part starts before any child whose rows would push the current part past `csvPartRowLimit`. Parts may therefore be slightly smaller than the limit.

`manifest.json` contains:

- The full resolved configuration and its SHA-256 hash
- Generator version and package versions
- For every file: destination, table or container name, relative path, row count, and SHA-256 hash
- Total row counts per table

The loader reads the manifest, not the folder listing.

---

# Entity Counts

Approximate counts with default settings.

| Dataset | Destination | Approx. rows |
| --- | --- | ---: |
| Region | Azure SQL | 8 |
| City | Azure SQL | 66 |
| Household | Azure SQL | ~3,080,000 |
| Child | Azure SQL | 5,850,000 |
| GreatScrollArchive (CSV rows, one per child per year) | Cosmos DB | ~50,300,000 |
| GreatScrollArchive (documents, one per child aged 1+) | Cosmos DB | ~5,550,000 |
| CurrentNiceScore | Fabric Lakehouse | 5,850,000 |
| Coal supplier spreadsheets | Blob Storage | 18 files (+1 incident file), 16 depots |
| Workbench | Workshop API | ~110 |
| WorkshopApiRecords | Workshop API | ~1,550 |

Estimated total output size: around 8 GB, most of it the Great Scroll Archive.

**Cosmos DB volume:** one document per child keeps the container under 6 million documents (about 5.55 million, because children aged 0 have no document). Each document holds an average of about 9 yearly entries (17 at most), so documents stay small, at roughly 2–5 KB. If storage still needs trimming, `maxHistoryYears` caps the length of each `yearlyOutcomes` array without changing the document count. Scoring still runs over the full history internally, so current scores don't change.

---

# Geography

## Region (States and Territories)

Two terms describe geography, so that the pilot can grow into a global rollout:

- **Country** is the unit of rollout. `CountryCode` is the ISO 3166-1 alpha-2 code (`AU`) and is the value of the Fabric pipeline's `CountryCode` parameter. Every geographic table carries it (Region, City, and Household). Child doesn't: a child's country comes from their household.
- **Region** is a first-level division of a country: a state or territory in Australia, and a province, prefecture, or similar elsewhere. `RegionCode` (`NSW`) is unique only within its country (`WA` is Western Australia, but also Washington), so Region's key is `CountryCode` plus `RegionCode`. `RegionType` keeps the local word (`State` or `Territory`).

The story's `Region` table lists Australia's eight states and territories.

Santa delivers east to west, following midnight. Australia's time zones in December (with daylight saving) set the delivery order, which teaches the time zone lesson from the story: South Australia comes before Queensland.

| DeliveryOrder | RegionCode | RegionName | TimeZone | UTC offset on Christmas Eve | Share of children |
| ---: | --- | --- | --- | --- | ---: |
| 1 | NSW | New South Wales | Australia/Sydney | +11:00 | 31.2% |
| 2 | ACT | Australian Capital Territory | Australia/Sydney | +11:00 | 1.8% |
| 3 | TAS | Tasmania | Australia/Hobart | +11:00 | 2.0% |
| 4 | VIC | Victoria | Australia/Melbourne | +11:00 | 25.8% |
| 5 | SA | South Australia | Australia/Adelaide | +10:30 | 6.5% |
| 6 | QLD | Queensland | Australia/Brisbane | +10:00 | 20.6% |
| 7 | NT | Northern Territory | Australia/Darwin | +09:30 | 1.1% |
| 8 | WA | Western Australia | Australia/Perth | +08:00 | 11.0% |

The shares approximate the ABS distribution of residents aged 0–17 and have been confirmed. Children per region = `round(totalChildren × share)`, with any rounding remainder added to NSW so the total is exact.

## Cities

Children in each region are spread across that region's cities by relative weight. Each weight is multiplied by a random factor within `±cityWeightJitter` (seeded), so city sizes vary without being uniform. The weights are relative within each region and don't need to sum to 100.

Postcodes are sampled from the listed range. They are representative, not guaranteed deliverable. Coordinates are approximate city centres for Real-Time Dashboard maps. Check them before publishing.

ACT is effectively one city (Canberra), so its "cities" are Canberra's districts.

### New South Wales

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Sydney | 62 | 2000–2234 | -33.87 | 151.21 |
| Newcastle | 8 | 2280–2305 | -32.93 | 151.78 |
| Central Coast | 7 | 2250–2263 | -33.43 | 151.34 |
| Wollongong | 6 | 2500–2530 | -34.42 | 150.89 |
| Coffs Harbour | 2.5 | 2450 | -30.30 | 153.11 |
| Port Macquarie | 2.5 | 2444 | -31.43 | 152.91 |
| Wagga Wagga | 2.5 | 2650 | -35.12 | 147.37 |
| Albury | 2 | 2640 | -36.08 | 146.92 |
| Tamworth | 2 | 2340 | -31.09 | 150.93 |
| Orange | 1.8 | 2800 | -33.28 | 149.10 |
| Dubbo | 1.8 | 2830 | -32.25 | 148.60 |
| Bathurst | 1.6 | 2795 | -33.42 | 149.58 |
| Lismore | 1.3 | 2480 | -28.81 | 153.28 |

### Victoria

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Melbourne | 76 | 3000–3207 | -37.81 | 144.96 |
| Geelong | 6 | 3212–3227 | -38.15 | 144.36 |
| Ballarat | 3.5 | 3350–3356 | -37.56 | 143.85 |
| Bendigo | 3.2 | 3550–3556 | -36.76 | 144.28 |
| Shepparton | 2 | 3630 | -36.38 | 145.40 |
| Traralgon | 2 | 3844 | -38.20 | 146.54 |
| Mildura | 1.6 | 3500 | -34.19 | 142.16 |
| Wodonga | 1.4 | 3690 | -36.12 | 146.89 |
| Warrnambool | 1.1 | 3280 | -38.38 | 142.48 |

### Queensland

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Brisbane | 48 | 4000–4179 | -27.47 | 153.03 |
| Gold Coast | 13 | 4207–4230 | -28.02 | 153.40 |
| Sunshine Coast | 7 | 4550–4575 | -26.65 | 153.07 |
| Townsville | 4.5 | 4810–4818 | -19.26 | 146.82 |
| Cairns | 4.2 | 4868–4879 | -16.92 | 145.77 |
| Toowoomba | 3.7 | 4350 | -27.56 | 151.95 |
| Mackay | 2.4 | 4740 | -21.14 | 149.19 |
| Rockhampton | 2.2 | 4700–4701 | -23.38 | 150.51 |
| Bundaberg | 1.8 | 4670 | -24.87 | 152.35 |
| Hervey Bay | 1.7 | 4655 | -25.29 | 152.85 |

### Western Australia

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Perth | 80 | 6000–6199 | -31.95 | 115.86 |
| Mandurah | 4.5 | 6210 | -32.53 | 115.72 |
| Bunbury | 4 | 6230 | -33.33 | 115.64 |
| Geraldton | 2.2 | 6530 | -28.78 | 114.61 |
| Busselton | 2.2 | 6280 | -33.65 | 115.35 |
| Kalgoorlie | 2 | 6430 | -30.75 | 121.47 |
| Albany | 2 | 6330 | -35.02 | 117.88 |
| Broome | 1.1 | 6725 | -17.96 | 122.24 |

### South Australia

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Adelaide | 83 | 5000–5171 | -34.93 | 138.60 |
| Mount Gambier | 3.5 | 5290 | -37.83 | 140.78 |
| Whyalla | 2.5 | 5600 | -33.03 | 137.58 |
| Murray Bridge | 2.4 | 5253 | -35.12 | 139.27 |
| Port Augusta | 1.7 | 5700 | -32.49 | 137.77 |
| Port Lincoln | 1.6 | 5606 | -34.73 | 135.86 |
| Victor Harbor | 1.5 | 5211 | -35.55 | 138.62 |

### Tasmania

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Hobart | 40 | 7000–7019 | -42.88 | 147.33 |
| Launceston | 22 | 7248–7250 | -41.43 | 147.14 |
| Devonport | 6 | 7310 | -41.18 | 146.35 |
| Burnie | 5.5 | 7320 | -41.05 | 145.91 |
| Kingston | 5 | 7050 | -42.98 | 147.31 |
| Ulverstone | 3.5 | 7315 | -41.16 | 146.17 |

### Australian Capital Territory

| City (district) | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Belconnen | 20 | 2614–2617 | -35.24 | 149.07 |
| Tuggeranong | 19 | 2900–2906 | -35.42 | 149.07 |
| Gungahlin | 18 | 2912–2914 | -35.18 | 149.13 |
| Canberra Central | 12 | 2600–2603 | -35.28 | 149.13 |
| Woden Valley | 9 | 2605–2607 | -35.35 | 149.09 |
| Molonglo Valley | 6 | 2611 | -35.30 | 149.03 |
| Weston Creek | 5 | 2611 | -35.34 | 149.05 |

### Northern Territory

| City | Weight | Postcodes | Lat | Long |
| --- | ---: | --- | ---: | ---: |
| Darwin | 45 | 0800–0820 | -12.46 | 130.84 |
| Palmerston | 22 | 0830–0832 | -12.48 | 130.98 |
| Alice Springs | 15 | 0870 | -23.70 | 133.88 |
| Katherine | 6 | 0850 | -14.46 | 132.26 |
| Nhulunbuy | 3 | 0880 | -12.18 | 136.78 |
| Tennant Creek | 2 | 0860 | -19.65 | 134.19 |

## Addresses

Each household gets one synthetic street address: `{number} {street name} {street type}`.

- Street number: 1–250, with a small chance (3%) of a unit form like `4/27`
- Street names (sample): Wattle, Banksia, Jacaranda, Kookaburra, Wombat, Bottlebrush, Eucalyptus, Grevillea, Lilly Pilly, Magpie, Currawong, Boronia, Waratah, Coral, Banjo Paterson, Bluegum, Ironbark, Cockatoo, Echidna, Platypus
- Street types: Street, Road, Avenue, Crescent, Court, Parade, Close, Way, Drive, Place, Lane, Terrace
- The combination of address and city must be unique per household

---

# Children

## Age Distribution

Ages run from `minAge` to `maxAge` (0–17), measured as of `snapshotDate`. Every age has a large population, with mild variation that roughly follows Australian birth numbers (slightly fewer of the youngest children).

| Age | Weight | Age | Weight | Age | Weight |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 0 | 0.93 | 6 | 1.00 | 12 | 1.03 |
| 1 | 0.95 | 7 | 1.01 | 13 | 1.02 |
| 2 | 0.97 | 8 | 1.02 | 14 | 1.02 |
| 3 | 0.98 | 9 | 1.02 | 15 | 1.01 |
| 4 | 0.99 | 10 | 1.03 | 16 | 1.00 |
| 5 | 1.00 | 11 | 1.03 | 17 | 0.99 |

With default settings, each age has roughly 300,000–335,000 children. Age counts are calculated per city (city children × normalized weights, with the largest-remainder method so totals are exact), so every city has a realistic mix of ages.

**Date of birth:** pick a date uniformly within the range that gives the assigned age on `snapshotDate`, with mild monthly variation (September and October slightly more common). Twins share a date of birth.

## Gender

`Male` or `Female`, using `maleRate`. Sibling genders are independent, except twins, who are identical (same gender) 30% of the time.

## Family Groups and Siblings

Siblings are defined by household. Every household is one family group and every child in it is a sibling of every other child in it, so the sibling relationship is automatically symmetric and transitive: if A has siblings B and C, then B has siblings A and C.

There's no sibling table. Two children are siblings when they have the same `HouseholdId`.

Rules:

- All children in a family live at the same address, so they're in the same city.
- `onlyChildRate` (23%) of children in each city live in a household with no other children. The count is calculated per city, so the rate holds locally as well as nationally.
- The remaining 77% are grouped into families of 2–6 children using `familySizeWeights`. Average family size is about 2.6.
- Siblings outside the 0–17 range (adult siblings) are not in the registry.

### Forming Families Without Distorting Ages

Ages are assigned first, so family formation must draw from the city's pool of already-aged children. That keeps the age distribution exact.

For each city:

1. Build the age pool for the sibling share of children (counts per age).
2. Pick a family size from `familySizeWeights`.
3. Pick an anchor age, weighted by the remaining pool.
4. For each additional sibling, pick an age gap: twin 2.5%, 1 year 15%, 2 years 30%, 3 years 25%, 4 years 13%, 5–7 years 12%, 8–12 years 2.5%. Go older or younger from an existing sibling, staying within 0–17.
5. If no child of that age is left in the pool, take the nearest available age that keeps the family's age span at or under 14 years. Non-twin siblings never have the same age. A twin draw with no child of the same age left uses a 1-year gap instead.
6. Repeat until the pool is empty. A family that ends with only one child (because no sibling age fits) isn't kept as a one-child "family". The child joins the most recently formed family that has fewer than 6 children, has no child of the same age, and stays within the 14-year age span. If no family fits, the child becomes an only child.

### Surnames and Blended Families

- A household has one `FamilyName` and normally every child uses it.
- In `blendedFamilyRate` (6%) of multi-child households, one child has a different surname. Sibling verification joins on `HouseholdId`, not surnames, so this tests that the notebook joins on the right thing.

## Names

Names come from reference lists stored in `data/reference/` and committed to source control:

- `FirstNamesMale.csv` and `FirstNamesFemale.csv`: Name, Weight, Style (at least 150 names each)
- `Surnames.csv`: Name, Weight (at least 300 names)
- `Diminutives.csv`: FirstName, Diminutive, Form (`Little` or `Aussie`)

The lists should reflect modern, multicultural Australia: popular Australian names, classic names, and names common in Australia's largest migrant communities.

Sample first names (male): Oliver, Noah, Jack, William, Leo, Henry, Charlie, Thomas, Lachlan, Hamish, Angus, Harrison, Cooper, Mitchell, Archie, Hudson, Jarrah, Banjo, Fletcher, Riley, Bailey, Jayden, Liam, Samuel, Timothy, James, Arjun, Aarav, Wei, Minh, Ahmed, Luca, Mateo, Kai, Darcy, Ned, Alfie, Flynn, Isaac, Ethan.

Sample first names (female): Charlotte, Olivia, Isla, Amelia, Mia, Matilda, Ruby, Sienna, Chloe, Zoe, Grace, Ella, Sophie, Willow, Evie, Harper, Kirra, Talia, Indi, Matisse, Isabella, Susannah, Elizabeth, Ava, Lily, Sadie, Frankie, Priya, Mei, Linh, Fatima, Aaliyah, Layla, Georgia, Poppy, Maeve, Billie, Hazel, Imogen, Scarlett.

Sample surnames: Smith, Jones, Williams, Brown, Wilson, Taylor, Nguyen, Johnson, Martin, White, Anderson, Walker, Thompson, Ryan, Kelly, O'Brien, Murphy, Singh, Lee, Chen, Wang, Tran, Patel, Campbell, Mitchell, Robinson, Clarke, Harris, Lewis, Hughes, Young, King, Wright, Scott, Green, Baker, Hall, Edwards, Collins, Stewart, Morris, McDonald, Murray, Sullivan, Henderson, Kowalski, Papadopoulos, Rossi, Kaur, Ahmed.

### Casual Names

`casualNameRate` (3%) of children get a `PreferredName`:

- **Ages 0–8:** the `Little` form, for example *Little Timmy* (Timothy), *Little Jimmy* (James), *Little Susie* (Susannah), *Little Bella* (Isabella), *Little Lizzie* (Elizabeth), *Little Sammy* (Samuel).
- **Ages 9–17:** the Australian diminutive, for example *Tommo* (Thomas), *Jacko* (Jack), *Robbo* (Robert), *Danno* (Daniel), *Hazza* (Harrison), *Billy* (William), *Tilly* (Matilda), *Lottie* (Charlotte), *Benji* (Benjamin), *Seb* (Sebastian).

Children whose first name has no entry in `Diminutives.csv` don't get a casual name.

## Featured Children

A few hand-defined children are placed in the data so the presenters have reliable characters to search for on screen. They replace generated children in the same city and age, so totals don't change. Their attributes are fixed regardless of seed.

| PreferredName | Name | Age | City | Purpose |
| --- | --- | ---: | --- | --- |
| Little Timmy | Timothy Nguyen | 3 | Sydney, NSW | On the Bubble at 50.50. A real-time report can tip him either way in Chapters 6 and 7. |
| Tilly | Matilda Henderson | 9 | Ballarat, VIC | Target of her brother's 214 "naughty" reports from the story. Current score 88.00 (Big Bow). |
| (none) | Hamish Henderson | 7 | Ballarat, VIC | Tilly's younger brother and the serial reporter. Same household as Tilly. |
| Jacko | Jack O'Brien | 15 | Rockhampton, QLD | On the Naughty list in the coal shortage state. Current score 27.40 (A Stocking Full). |
| (none) | Kirra Walker | 0 | Hobart, TAS | Newborn with no history. Starting score 100.00, current score 97.80 (Sleigh-Grade). |

Featured children and their households get fixed GUIDs, the same for every seed and country, so demo scripts can reference them. Featured children are also the first rows in the Child file.

| Child | ChildId | HouseholdId |
| --- | --- | --- |
| Little Timmy | `00000000-0000-4000-8000-000000000001` | `00000000-0000-4000-8000-100000000001` |
| Tilly | `00000000-0000-4000-8000-000000000002` | `00000000-0000-4000-8000-100000000002` |
| Hamish | `00000000-0000-4000-8000-000000000003` | `00000000-0000-4000-8000-100000000002` |
| Jacko | `00000000-0000-4000-8000-000000000004` | `00000000-0000-4000-8000-100000000003` |
| Kirra | `00000000-0000-4000-8000-000000000005` | `00000000-0000-4000-8000-100000000004` |

## IDs

Every ID is a GUID: `CityId`, `HouseholdId`, `ChildId`, `WorkbenchId`, `ReportId`, and `DuplicateOfReportId`. Natural codes (`CountryCode`, `RegionCode`, `DepotCode`) stay as they are.

- **Format.** Lowercase, hyphenated, 36 characters, with the version 4 and RFC 4122 variant bits set (for example `3f2c9a1e-7b4d-4c8a-9e21-5d6f0a1b2c3d`). Azure SQL stores them as `uniqueidentifier`.
- **Deterministic.** The 128 bits come from a stateless hash of the master seed, the `countryCode`, the entity type, and the record's position. The same config gives the same GUIDs. A different `countryCode` gives different GUIDs, so several countries can share one database without collisions.
- **Order.** GUIDs carry no order. Files keep the generation order (for example, Child rows are featured children first, then household order), not GUID order.

## SQL Tables

All Azure SQL tables are created **without primary keys, foreign keys, unique constraints, or indexes** for the initial load. The loader adds them after the load completes (see [Downstream Load Requirements](#downstream-load-requirements)). The keys listed here are logical keys the generator guarantees.

- [sql/01-CreateTables.sql](sql/01-CreateTables.sql) creates the tables as heaps, plus the `etl.LoadProgress` load-tracking table.
- [sql/02-AddKeysAndIndexes.sql](sql/02-AddKeysAndIndexes.sql) adds the primary keys, unique, check, and foreign key constraints, and the nonclustered indexes after the load.

### Region

| Column | Type | Notes |
| --- | --- | --- |
| CountryCode | `char(2)` | Logical key, with RegionCode. `AU` |
| RegionCode | `varchar(3)` | Logical key, with CountryCode. `NSW` |
| RegionName | `nvarchar(50)` | `New South Wales` |
| RegionType | `varchar(20)` | `State` or `Territory` |
| DeliveryOrder | `tinyint` | 1–8 |
| TimeZone | `varchar(40)` | IANA name |
| UtcOffsetChristmasEve | `varchar(6)` | `+11:00` |
| RowVersion | `rowversion` | Set by SQL Server on every insert and update. Not in the CSV. |

### City

| Column | Type | Notes |
| --- | --- | --- |
| CityId | `uniqueidentifier` | Logical key |
| CountryCode | `char(2)` | References Region, with RegionCode |
| RegionCode | `varchar(3)` | References Region, with CountryCode |
| CityName | `nvarchar(60)` | |
| Latitude | `decimal(8,5)` | |
| Longitude | `decimal(8,5)` | |
| RowVersion | `rowversion` | Set by SQL Server on every insert and update. Not in the CSV. |

### Household

| Column | Type | Notes |
| --- | --- | --- |
| HouseholdId | `uniqueidentifier` | Logical key |
| FamilyName | `nvarchar(60)` | |
| StreetAddress | `nvarchar(120)` | |
| CityId | `uniqueidentifier` | References City |
| CountryCode | `char(2)` | |
| RegionCode | `varchar(3)` | |
| Postcode | `char(4)` | Leading zeros preserved (NT) |
| ChildCount | `tinyint` | 1–6 |
| RowVersion | `rowversion` | Set by SQL Server on every insert and update. Not in the CSV. |

### Child

A child's address, city, region (state), postcode, and country come from their household through `HouseholdId`.

The Fabric Copy job adds `CountryCode` to the Child table in bronze with a source query, so the silver notebook can filter children by country without depending on the Household table. The query loads every country, because a Copy job query can't take parameters. `RowVersion` from Child is the watermark column.

```sql
SELECT c.ChildId, c.HouseholdId, c.FirstName, c.LastName, c.PreferredName,
       c.DateOfBirth, c.Gender, h.CountryCode, c.RowVersion
FROM dbo.Child AS c
JOIN dbo.Household AS h ON h.HouseholdId = c.HouseholdId;
```

| Column | Type | Notes |
| --- | --- | --- |
| ChildId | `uniqueidentifier` | Logical key |
| HouseholdId | `uniqueidentifier` | References Household |
| FirstName | `nvarchar(60)` | |
| LastName | `nvarchar(60)` | |
| PreferredName | `nvarchar(60)` | Nullable |
| DateOfBirth | `date` | |
| Gender | `varchar(6)` | `Male` or `Female` |
| RowVersion | `rowversion` | Set by SQL Server on every insert and update. Not in the CSV. |

---

# Nice Scores

## Scale and Outcomes

Scores are `decimal(5,2)` from 0.00 to 100.00. The story's thresholds apply to both history and the current snapshot.

| Score | List | Outcome | Coal lumps |
| --- | --- | --- | ---: |
| 95.00–100.00 | Nice | Sleigh-Grade | 0 |
| 80.00–94.99 | Nice | Big Bow | 0 |
| 65.00–79.99 | Nice | Under the Tree | 0 |
| 50.00–64.99 | Nice | Stocking Stuffer | 0 |
| 35.00–49.99 | Naughty | A Single Lump | 1 |
| 20.00–34.99 | Naughty | A Stocking Full | 5 |
| 0.00–19.99 | Naughty | The Full Scuttle | 20 |

**On the Bubble:** `bubbleMin` ≤ score ≤ `bubbleMax` (45.00–55.00). Bubble children can be on either list.

## Behaviour by Age

The score model includes society's general expectations of behaviour at each age. Two- and three-year-olds and young teenagers are a handful. Primary school children are, on the whole, angels.

| Age at Christmas | Typical score | Variability (std dev) | Notes |
| ---: | ---: | ---: | --- |
| 0 | 96 | 2 | Mostly sleeps |
| 1 | 92 | 4 | |
| 2 | 74 | 10 | The terrible twos |
| 3 | 72 | 11 | The "threenager" |
| 4 | 78 | 9 | |
| 5 | 81 | 8 | |
| 6 | 83 | 8 | |
| 7 | 85 | 7 | Peak angel |
| 8 | 85 | 7 | Peak angel |
| 9 | 84 | 7 | |
| 10 | 83 | 8 | |
| 11 | 81 | 8 | |
| 12 | 78 | 9 | |
| 13 | 72 | 11 | Teenager |
| 14 | 69 | 12 | Teenager |
| 15 | 68 | 12 | Teenager |
| 16 | 71 | 11 | Mellowing |
| 17 | 75 | 10 | Nearly an adult |

Each child also has a persistent **temperament** value, drawn once from a standard normal distribution. It's why a naughty child tends to stay a bit naughty from year to year.

## Yearly Score Chain

Each year's starting score is the previous year's final score. A child with no previous year starts at `newbornStartingScore` (100.00).

### First Scored Christmas

A child aged *N* on `snapshotDate` must have exactly *N* history years, and children aged 0 must have none. To guarantee that, a child's **first scored Christmas** is the first year *Y* where the child's date of birth is on or before the month and day of `snapshotDate` in year *Y* (1 December by default).

In story terms, Santa gives newborns a grace period: a baby born in December after the 1st isn't scored until the following Christmas.

Examples with the default `snapshotDate` of 2026-12-01:

| Date of birth | Age on snapshotDate | First scored Christmas | History years |
| --- | ---: | ---: | --- |
| 2026-03-15 | 0 | 2026 | None |
| 2025-12-10 | 0 | 2026 | None |
| 2025-06-20 | 1 | 2025 | 2025 |
| 2024-12-10 | 1 | 2025 | 2025 |
| 2023-08-01 | 3 | 2023 | 2023, 2024, 2025 |

### Score Chain

For each Christmas year *Y*, from the earliest first scored Christmas up to `scoringYear`, for every child whose first scored Christmas is on or before *Y*:

```text
Start  = previous final score, or 100.00 if this is the child's first Christmas
Age    = child's age on 24 December of Y

Raw    = Start
       + ageExpectationShift × (TypicalScore[Age] − TypicalScore[Age − 1])
       + meanReversion × (TypicalScore[Age] − Start)
       + traitWeight × Temperament
       + Normal(0, Variability[Age])

Final  = Calibrate(Raw) within year Y
Delta  = Final − Start
```

### Calibration

Raw scores don't land on exact percentages, so each year's raw scores are converted to final scores by ranking:

1. Sort all children in the year by raw score. Break ties with a seeded random value.
2. Split the ranked list into bands using exact counts from the target distribution.
3. Within each band, spread children linearly across the band's score range by rank, rounded to 2 decimals.

Calibration keeps each child's relative position (age effects, temperament, and history still matter) while hitting exact list percentages. Because `Delta` is defined as `Final − Start`, the chain stays exactly consistent: every year's final score is that year's start plus that year's delta.

### Target Distribution for the Current Snapshot

With `coalRate = 0.06` and `bubbleRate = 0.10`:

| Band | Share | Notes |
| --- | ---: | --- |
| 0.00–19.99 | 0.5% | The Full Scuttle |
| 20.00–34.99 | 1.5% | A Stocking Full |
| 35.00–44.99 | 2.0% | A Single Lump |
| 45.00–49.99 | 2.0% | A Single Lump, On the Bubble |
| 50.00–55.00 | 8.0% | Stocking Stuffer, On the Bubble |
| 55.01–64.99 | 10.0% | Stocking Stuffer |
| 65.00–79.99 | 30.0% | Under the Tree |
| 80.00–94.99 | 33.5% | Big Bow |
| 95.00–100.00 | 12.5% | Sleigh-Grade |

Coal total: 0.5 + 1.5 + 2.0 + 2.0 = **6.0%**. Bubble total: 2.0 + 8.0 = **10.0%**.

If `coalRate` or `bubbleRate` changes, scale the bands proportionally: the coal bands sum to `coalRate`, the two bubble bands sum to `bubbleRate`, and the remaining bands are scaled to fill what's left. The 45.00–49.99 band is in both groups, so it scales with `coalRate` (2.0% × `coalRate` ÷ 0.06, capped at both rates). The 50.00–55.00 band takes the rest of `bubbleRate`.

### Historical Years

Historical years use the same shape. Each year's coal and bubble rates are drawn (seeded) from `historyCoalRateRange` and `historyBubbleRateRange`, so past years vary slightly.

### Expected Effects

- Babies cluster near the top, since they start at 100 and the age-0 typical score is high.
- Coal rates are noticeably higher for ages 2–3 and 13–15 than for ages 7–9.
- A child's scores are correlated from year to year, but not locked in. Some children turn things around.

## Great Scroll Archive (Cosmos DB)

The Cosmos DB container holds **one document per child**. Each document contains a `yearlyOutcomes` array with one entry per past scored Christmas (years before `scoringYear`). Children aged 0 have no history, so they have no rows and no document.

The generator writes CSV only: one row per child per past Christmas. The loader groups each child's rows into a single document. Rows are grouped by `ChildId` (in Child file order), then sorted by `Year`, and a child's rows never span part files (see [Part Files and the Manifest](#part-files-and-the-manifest)).

File: `cosmos/GreatScrollArchive/part-*.csv`

| Column | Type | Notes |
| --- | --- | --- |
| ChildId | text | GUID |
| Year | int | Christmas year |
| AgeAtChristmas | int | |
| StartingScore | decimal(5,2) | |
| FinalScore | decimal(5,2) | Starting score for the following year |
| ScoreDelta | decimal(6,2) | `FinalScore − StartingScore` |
| ListPlacement | text | `Nice` or `Naughty` |
| Outcome | text | Tier name or coal allocation name |
| CoalLumps | int | 0, 1, 5, or 20 |
| WasOnTheBubble | bool | `true`/`false` |
| SantasNotes | text | Nullable |

When `maxHistoryYears` is set, only the most recent *N* years per child are written. Scoring still runs over every year.

### Document Shape (Built by the Loader)

- Container: `GreatScrollArchive`, partition key `/childId`
- `id` and `childId`: the `ChildId` GUID, so reloads upsert the same document
- `countryCode`: from config (`AU`)
- `yearlyOutcomes`: the child's rows in `Year` order, with column names converted to camelCase
- Booleans as JSON `true`/`false`, scores as numbers, and empty `SantasNotes` as `null`

```json
{
  "id": "00000000-0000-4000-8000-000000000001",
  "childId": "00000000-0000-4000-8000-000000000001",
  "countryCode": "AU",
  "yearlyOutcomes": [
    {
      "year": 2023,
      "ageAtChristmas": 0,
      "startingScore": 100.00,
      "finalScore": 97.20,
      "scoreDelta": -2.80,
      "listPlacement": "Nice",
      "outcome": "Sleigh-Grade",
      "coalLumps": 0,
      "wasOnTheBubble": false,
      "santasNotes": "Excellent napping."
    }
  ]
}
```

### Santa's Notes

`santaNoteRate` of records get a short note, chosen from templates that match the outcome. Notes don't use pronouns, so they work for any child.

- Nice: "Shared the lollies without being asked." "Ate the vegetables without negotiating." "Helped with the dishes. Twice."
- Bubble: "Close call. Good finish to the year." "Hid the remote, then gave it back."
- Naughty: "Drew on the wall. Artistic, though." "Borrowed a sibling's lollies. Did not return them."
- Babies: "Excellent napping." "Very loud at 3am, but that's allowed."

`noteTranscriptionErrorRate` of notes include a transcription error (one swapped, dropped, or doubled letter, such as "Shared the lollies wihtout being asked."), because the digitization went "with varying degrees of success".

## Current Nice Score Snapshot

The current year's score as of `snapshotDate`, using the current-year target distribution.

The loader loads this file into a **Fabric Lakehouse table** named `CurrentNiceScore`. During the demo, real-time North Pole Hotline events increase or decrease each child's `CurrentScore` in that table, along with the fields that depend on it (`ScoreDeltaYearToDate`, `ListPlacement`, `ProjectedOutcome`, `CoalLumps`, `IsOnTheBubble`, and `ScoreAsOf`). This file is the starting point those events adjust.

Every child has exactly one row, including newborns (whose starting score is 100.00).

File: `lakehouse/CurrentNiceScore/part-*.csv`

| Column | Type | Notes |
| --- | --- | --- |
| ChildId | text | GUID |
| ScoringYear | int | 2026 |
| StartingScore | decimal(5,2) | Last year's `FinalScore`, or 100.00 |
| CurrentScore | decimal(5,2) | |
| ScoreDeltaYearToDate | decimal(6,2) | `CurrentScore − StartingScore` |
| ListPlacement | text | `Nice` or `Naughty` |
| ProjectedOutcome | text | Tier or coal allocation |
| CoalLumps | int | |
| IsOnTheBubble | bool | |
| AgeAtChristmasEve | int | Used for gift age ranges |
| ScoreAsOf | timestamp | `snapshotDate` at 00:00:00Z. Updated by real-time events. |

---

# Coal Supply

## Suppliers and Depots

There are three suppliers. Each has several depots. Default assignment:

- Each region has 1–3 suppliers.
- 6 of 8 regions (75%, meeting the at-least-70% requirement) have two or more suppliers.
- Within a region, every depot is in a different city.

| DepotCode | Supplier | City | Region |
| --- | --- | --- | --- |
| LS-NSW-NCL | Lumps & Sons Coal Co. | Newcastle | NSW |
| LS-NSW-WOL | Lumps & Sons Coal Co. | Wollongong | NSW |
| SH-NSW-SYD | Soot Happens Pty Ltd | Sydney | NSW |
| SC-NSW-WGA | Scuttlebutt Carbon Supply | Wagga Wagga | NSW |
| SH-VIC-MEL | Soot Happens Pty Ltd | Melbourne | VIC |
| SC-VIC-TRA | Scuttlebutt Carbon Supply | Traralgon | VIC |
| LS-QLD-ROK | Lumps & Sons Coal Co. | Rockhampton | QLD |
| SC-QLD-MKY | Scuttlebutt Carbon Supply | Mackay | QLD |
| LS-WA-PER | Lumps & Sons Coal Co. | Perth | WA |
| SH-WA-BUN | Soot Happens Pty Ltd | Bunbury | WA |
| LS-SA-ADL | Lumps & Sons Coal Co. | Adelaide | SA |
| SH-SA-PAG | Soot Happens Pty Ltd | Port Augusta | SA |
| SH-TAS-HBA | Soot Happens Pty Ltd | Hobart | TAS |
| SC-TAS-LST | Scuttlebutt Carbon Supply | Launceston | TAS |
| SC-ACT-BEL | Scuttlebutt Carbon Supply | Belconnen | ACT |
| LS-NT-DRW | Lumps & Sons Coal Co. | Darwin | NT |

Supplier depot counts: Lumps & Sons 6, Soot Happens 5, Scuttlebutt 5. The assignment is in config. If it's removed, the generator creates a random assignment that follows the same rules.

## Coal Demand

Demand comes from the current snapshot: for each region, the sum of `CoalLumps` across that region's Naughty children. With default settings, the average is about 0.215 lumps per child, or roughly 1.26 million lumps nationally.

## Supply Targets

Each region's supply available by Christmas Eve is:

```text
SupplyByChristmasEve = OnHand (latest week) + DailyProduction × days from latest week ending to christmasEve
```

The generator first picks a coverage ratio (supply ÷ demand) for each region, then works out the depot numbers that produce it:

| Region type | Coverage | Story finding |
| --- | --- | --- |
| Normal regions | 1.15–1.50 | Coal is plentiful overall |
| `shortageRegion` (QLD) | 0.55–0.70 | Queensland is short. Most of the shortfall is at `shortageDepot` (Rockhampton), so "one depot is short". |
| `overproductionRegion` (TAS) | 4.0–6.0 | Tasmania is drowning in coal and could supply Queensland |

Splitting region supply across depots:

1. Give each depot in the region a random weight between 0.5 and 2.0, so depots produce at different rates. In the shortage region, `shortageDepot` gets a weight of 0.2.
2. Depot supply = region supply × depot weight share.
3. Depot on-hand stock = 55–75% of depot supply. The rest comes from daily production.
4. Daily production = remaining supply ÷ days remaining.

## Weekly History

`weeksOfSpreadsheets` weekly files per supplier, with week-ending Fridays up to the last Friday on or before `snapshotDate`. Working backward from the latest week, earlier weeks have lower on-hand stock (production builds the pile), with daily production varying ±10% from week to week.

## Spreadsheet Formats

Each supplier writes one file per week, covering all of its depots. The files are generated as CSV. The load step converts them to Excel (`.xlsx`), then uploads them to the `coal-chute` container, in a folder named after the country (`coal-chute/AU/`). The Excel file has the same base name as the CSV file, for example `SootHappens_2026-11-27.xlsx`. Each country's files stay apart, and Fabric takes `CountryCode` from the folder name.

All three suppliers use the same Excel layout, so the files differ in their data, not in their structure:

- One sheet. The sheet name differs by supplier.
- The header is in row 1, and the data starts in row 2.
- No title rows, blank rows, merged cells, or formulas.
- The columns are in the same order as in the CSV file.
- Dates are written as **text cells**, exactly as they are in the CSV file. If they were Excel dates, Power Query would read all three formats as the same date type, and the date differences would disappear.
- Quantities are written as **number cells**, with the number of decimal places shown in each section below.

The differences that Fabric must handle are in the column names, units, date formats, and state names:

| Meaning | Lumps & Sons | Soot Happens | Scuttlebutt |
| --- | --- | --- | --- |
| Depot code | DepotCode | Depot ID | Site Code |
| Depot name | DepotName | Depot | Site |
| City | Town | Location | City |
| State | State (`TAS`) | State/Territory (`Tasmania`) | ST (`Tas`) |
| Week ending | WeekEnding (`2026-11-27`) | Week Ending (`27/11/2026`) | Week Of (`27 Nov 2026`) |
| On hand | LumpsOnHand (lumps) | Stock on Hand (t) (tonnes) | Scuttles Available (scuttles) |
| Daily production | LumpsPerDay (lumps) | Daily Output (t) (tonnes) | Scuttles/Day (scuttles) |

### Lumps & Sons Coal Co.

Traditional, tidy, measured in lumps.

| Column | Example |
| --- | --- |
| DepotCode | `LS-QLD-ROK` |
| DepotName | `Rockhampton Yard` |
| Town | `Rockhampton` |
| State | `QLD` |
| WeekEnding | `2026-11-27` |
| LumpsOnHand | `18400` |
| LumpsPerDay | `310` |

Excel: sheet `Stock`. Quantities are whole numbers (number format `0`).

### Soot Happens Pty Ltd

Measured in tonnes, with full state names and Australian date format.

| Column | Example |
| --- | --- |
| Depot ID | `SH-TAS-HBA` |
| Depot | `Hobart Works` |
| Location | `Hobart` |
| State/Territory | `Tasmania` |
| Week Ending | `27/11/2026` |
| Stock on Hand (t) | `312.45` |
| Daily Output (t) | `6.80` |

Excel: sheet `Weekly Report`. Quantities have two decimal places (number format `0.00`).

### Scuttlebutt Carbon Supply

Measured in scuttles. A depot is a "site". States are written in the common Australian short form where there is one (`Qld`, `Vic`, `Tas`). Other codes, such as `NSW` and `ACT`, stay as they are.

| Column | Example |
| --- | --- |
| Site Code | `SC-QLD-MKY` |
| Site | `Mackay Pit` |
| City | `Mackay` |
| ST | `Qld` |
| Week Of | `27 Nov 2026` |
| Scuttles Available | `920.5` |
| Scuttles/Day | `15.5` |

The "Week Of" column holds the week-ending date, which is confusing on purpose.

Excel: sheet `Sheet1`. Quantities have one decimal place (number format `0.0`).

### Incident File (Chapter 9)

When `includeIncidentFile` is true, the generator writes one extra Scuttlebutt file for the Friday after `snapshotDate` to `blob/coal-chute-incidents/AU/`. It has a brand-new column, `Reindeer Surcharge ($)`, inserted between `Scuttles Available` and `Scuttles/Day`. The surcharge has two decimal places (number format `0.00`). This file isn't part of the normal load. Nothing is built or broken live, so the presenters drop it into the `coal-chute/AU/` folder before recording Chapter 9. The failed dataflow run is then already in the Monitor hub.

## Validation Files

- `validation/CoalSupplyExpected.csv`: DepotCode, Supplier, City, CountryCode, RegionCode, WeekEnding, OnHandLumps, DailyProductionLumps. This is what a correct `SilverLakehouse.dbo.CoalInventory` table should contain after the dataflow and the cleansing notebook.
- `validation/CoalDemandExpected.csv`: CountryCode, RegionCode, NaughtyChildren, DemandLumps, SupplyByChristmasEveLumps, CoverageRatio.

---

# Gift Supply (Workshop API)

## Gift Tiers and Age Ranges

Four tiers (Sleigh-Grade, Big Bow, Under the Tree, Stocking Stuffer) by six age ranges of uneven size. Age is the child's age on Christmas Eve (`AgeAtChristmasEve`). A child who is 17 on `snapshotDate` and turns 18 before Christmas Eve is counted in `16-17`.

| AgeRange | Ages | Label |
| --- | --- | --- |
| 0-2 | 0–2 | Babies and Toddlers |
| 3-5 | 3–5 | Preschool |
| 6-8 | 6–8 | Early Primary |
| 9-12 | 9–12 | Upper Primary |
| 13-15 | 13–15 | Young Teens |
| 16-17 | 16–17 | Older Teens |

## Gift Demand

For each tier × age range: the number of Nice children in the current snapshot with that projected tier and age range. One gift per Nice child. With default settings that's about 5.5 million gifts.

## Supply Coverage

Supply by Christmas Eve = latest `GiftsOnHand` + latest `ProductionRatePerDay` × days from `snapshotDate` to `christmasEve`.

The coverage ratio (supply ÷ demand) for each cell is configured. The defaults plant the findings from the story's Chapter 8:

| Tier | 0-2 | 3-5 | 6-8 | 9-12 | 13-15 | 16-17 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Sleigh-Grade | 1.08 | 1.05 | **0.72** | 0.97 | 1.10 | 1.25 |
| Big Bow | 1.12 | 1.03 | 1.06 | 1.02 | **0.86** | 1.10 |
| Under the Tree | 1.04 | 1.15 | 1.08 | 1.05 | 1.03 | **1.45** |
| Stocking Stuffer | 1.10 | **1.70** | 1.06 | 1.12 | 1.00 | 1.08 |

- **Headline shortage:** Sleigh-Grade for ages 6–8. The elves need to speed up.
- **Secondary shortage:** Big Bow for ages 13–15.
- **Near miss:** Sleigh-Grade for ages 9–12 is just under target.
- **Headline over-production:** Stocking Stuffers for ages 3–5. Some elves can be reassigned.
- **Secondary over-production:** Under the Tree for ages 16–17.

## Workbenches

Each tier × age range cell has between 3 and 6 workbenches (`workbenchesPerCell`). Each workbench has a share of the cell's on-hand stock and production.

Each workbench fills the sleigh sack of one country, so it belongs to that country (`CountryCode`). Gift supply for a country is the production of its workbenches, which is compared with that country's demand. The pilot has only Australian workbenches.

File: `workshop-api/Workbench.csv` with columns WorkbenchId (GUID), CountryCode (`AU`), WorkbenchName (for example `Bench 07 - Tinsel Row`), GiftTier, AgeRange (clean values).

For each cell:

1. Cell supply target = demand × coverage.
2. On-hand stock = `onHandShareOfSupply` (70–85%) of supply. The rest comes from production.
3. Production rate per day = remaining supply ÷ days remaining.
4. Split on-hand stock and production across workbenches using random weights.
5. Elves assigned = `round(production rate ÷ giftsPerElfPerDay[tier])`, ±1, minimum 1.

## Daily Reports

Each workbench reports once a day for `reportDays` days, ending on `snapshotDate`. On-hand stock grows each day by that day's production. Daily production varies ±10% around the workbench rate. The final day's values match the supply targets above.

Each report includes the gifts on hand, the current production rate, and the number of elves working, which is everything the Elf Acceleration Report needs.

## Making It Messy

The WRAP API is the elves' own work, so the records it serves are messy on purpose. The mock API is an endpoint in the **North Pole Hotline web app**, which serves these records with paging. Callers filter by country with a `countryCode` query parameter (for example `GET /api/production?countryCode=AU&page=2`), and pages are counted within one country. This is where the Fabric pipeline's `CountryCode` parameter goes into a REST call: the Copy activity builds its relative URL from it. Each response holds one page of records (`apiPageSize`, 100 by default) in an envelope with `countryCode`, `page`, `pageSize`, `totalPages`, `totalRecords`, `nextLink`, and `records`. `nextLink` is the URL of the next page, and it is absent on the last page. Every record uses the same camelCase keys. A quantity that is a number is a JSON number, and any other quantity is a JSON string. `workshop-api/WorkshopApiRecords.csv` holds the raw values exactly as the API returns them, all as text:

| Column | Notes |
| --- | --- |
| ApiPage | Page number, using `apiPageSize` |
| ReportId | GUID |
| CountryCode | Clean (`AU`). The API filters on it, so the elves keep it tidy. |
| WorkbenchName | Clean, for example `Bench 07 - Tinsel Row`. Unique within a country. The API identifies a workbench by its name, not its `WorkbenchId`. |
| GiftTier | Clean |
| AgeRange | Raw |
| GiftsOnHand | Raw |
| ProductionRatePerDay | Raw |
| ElvesAssigned | Raw |
| ReportedAt | Clean, ISO 8601 UTC |
| ReportedBy | Elf name (Tinsel, Sprocket, Holly, Juniper, Nutmeg, Clove, Twinkle, Buttons, Snowdrop, Pudding) |

Problems introduced, matching the story's data quality table. The "heaps", negative, and text rates apply to each quantity field (`GiftsOnHand`, `ProductionRatePerDay`, `ElvesAssigned`) separately, so a record can have more than one problem.

| Problem | Rule | Examples |
| --- | --- | --- |
| Inconsistent age ranges | Every record picks one of three formats at random | `6-8`, `6 to 8`, `six-ish to eight` |
| Quantities as text | `quantityAsTextRate` | `"1200 gifts"`, `"350 per day"`, `"4 elves"`. A value of 1 uses the singular unit (`"1 elf"`). No commas. |
| "Heaps" | `heapsRate` | `heaps`. The real value can't be recovered. |
| Negative values | `negativeValueRate` | `-40` (an elf hit undo too many times). The true value with a minus sign. |
| Duplicates | `duplicateReportRate` | The same report repeated with a new ReportId and a different ReportedBy |

Tier names, timestamps, and workbench names are always clean, no quantity is empty, and every page uses the same JSON keys. Earlier versions of this plan also had misspelled tiers, mixed timestamps, empty values, quantities with commas or a `k`, more age range formats, and a JSON key that changed by page. They were removed on 2026-11-18, to keep the demo data focused.

Records are ordered by report date, then workbench, and duplicates sit near the originals.

`validation/WorkshopProductionClean.csv` holds the clean value for every record, with both `WorkbenchId` and `WorkbenchName`, along with `IsDuplicate`, `DuplicateOfReportId`, and `IssueCodes`, so the Demo 2 cleansing notebook can be checked. The issue codes are `AGE_RANGE_FORMAT`, `QUANTITY_AS_TEXT:<field>`, `HEAPS:<field>`, `NEGATIVE_VALUE:<field>`, and `DUPLICATE`.

`validation/GiftSupplyDemandExpected.csv` holds the expected demand, supply, coverage, and production gap for each country, tier, and age range: the answer key for Chapter 8.

---

# Real-Time Event Alignment

The North Pole Hotline event generator (Demo 3) is separate, but it must use this dataset's reference data:

- `ChildId` values from `Child`
- Sibling reporters from `Child`: children with the same `HouseholdId` as the child they report on. Some "sibling" reports should deliberately use a ChildId from a different household, so verification has something to reject.
- Starting scores from `CurrentNiceScore`. Events increase or decrease `CurrentScore` in the Lakehouse table, so event severities and trust weights should produce score changes that can move On the Bubble children across the 50.00 line.
- Featured children (for example, Hamish's 214 reports about Tilly)

Reporter IDs follow deterministic conventions, so no reporter table is needed:

| Reporter | ReporterId format |
| --- | --- |
| Scout Elf | `ELF-{CityId}-{n}` |
| Teacher | `TCH-{CityId}-{n}` |
| Parent | `PAR-{HouseholdId}-{1 or 2}` |
| Grandparent | `GPA-{HouseholdId}-{1 to 4}` |
| Sibling | `SIB-{ChildId}` |
| Self-report | `SELF-{ChildId}` |

---

# Validation Rules

The generator checks these at the end of the run, writes the results to `validation/Summary.md`, and exits with a non-zero code if any fail.

## Children and Families

- `Child` row count equals `totalChildren`.
- Children per region match `round(totalChildren × share)`, with the remainder in NSW.
- Every age from `minAge` to `maxAge` has at least 250,000 children (with default settings).
- The only-child share is 23% (±0.1%) nationally and in every city with at least 1,000 children.
- Every `ChildId`, `HouseholdId`, and `CityId` is a unique GUID. Every child's household exists.
- `Household.ChildCount` equals the number of children in the household.
- Twins share a household and a DateOfBirth. No other siblings are less than 9 months apart.
- The age span within a family is no more than 14 years.
- Featured children exist with their fixed attributes.

## Scores

- `CurrentNiceScore` has exactly one row per child.
- The share of children with `CurrentScore < 50.00` equals `coalRate` (rounded to the nearest child).
- The share of children with 45.00 ≤ `CurrentScore` ≤ 55.00 equals `bubbleRate` (rounded to the nearest child).
- Children with no history have `StartingScore` = 100.00.
- For every child with history, `CurrentNiceScore.StartingScore` equals their latest `GreatScrollArchive.FinalScore`.
- Within the history, every year's `StartingScore` equals the previous year's `FinalScore` (checked before `maxHistoryYears` trimming).
- `ListPlacement`, `Outcome`, `CoalLumps`, and the bubble flag match the score thresholds in every row.
- Each child's first history record is at their first scored Christmas.
- Every child aged *N* on `snapshotDate` has exactly *N* history rows (before `maxHistoryYears` trimming). Children aged 0 have none.
- Every history `ChildId` exists in `Child`.
- History rows are grouped by `ChildId` (in Child file order), then sorted by `Year`, and no child's rows span two part files.
- The number of distinct `ChildId` values in the history equals the number of children aged 1 or older (the expected Cosmos DB document count), which is under 6 million.
- The coal rate for ages 2–3 and 13–15 is higher than for ages 7–9.

## Coal

- Every region has 1–3 suppliers, at least 70% of regions have two or more, and depots within a region are in different cities.
- Every depot city exists in `City`.
- Coverage for QLD is within `shortageCoverage`, for TAS within `overproductionCoverage`, and for every other region within `normalCoverage`.
- `shortageDepot` has the lowest coverage of any depot.
- Converting each supplier file back to lumps reproduces `CoalSupplyExpected.csv`, within rounding.

## Gifts

- Every tier × age range has 3–6 workbenches and at least one elf per workbench.
- Gift demand per cell equals the count of Nice children in `CurrentNiceScore` for that cell.
- The coverage ratio for every cell is within ±0.01 of its configured value.
- After cleansing using `WorkshopProductionClean.csv`, the final-day totals reproduce the supply targets.

## Determinism

- Running twice with the same config produces identical file hashes in `manifest.json`.

---

# Downstream Load Requirements

The loader is out of scope for this plan, but the generator's output is designed around these requirements:

- **No constraints or indexes during the initial load.** Azure SQL tables are created as heaps with no primary keys, foreign keys, unique constraints, or indexes. After every part has loaded, a post-load step validates row counts against the manifest, then creates the keys and indexes.
- **Resumable at the part-file level.** Each part file loads inside a single transaction, and the same transaction writes a row to a load-tracking table (for example, `etl.LoadProgress` with the file path, SHA-256 hash, row count, and load time). After a failure or stop, the loader skips any part already recorded and retries the rest. A part that fails part-way rolls back completely, so it never leaves duplicate rows in the heap.
- **Format conversion is the loader's job.** The generator writes CSV only. The loader builds Cosmos DB documents (one per child), converts coal supplier files to `.xlsx` as described in [Spreadsheet Formats](#spreadsheet-formats), and loads `CurrentNiceScore` into a Lakehouse table.
- **Idempotent non-SQL destinations.** Cosmos DB loads upsert one document per child, with `id` set to the `ChildId`. Blob uploads overwrite by name. The Lakehouse load overwrites the table. Progress is tracked per part file, the same way.
- **Workshop API hosting.** The mock WRAP API is an endpoint in the North Pole Hotline web app. It reads `WorkshopApiRecords.csv` from the `workshop-api` blob container and serves it with paging, filtered by the `countryCode` query parameter. [Publish-WorkshopApiRecordFile.ps1](tools/Publish-WorkshopApiRecordFile.ps1) uploads the file and restarts the app.
- **Hash check.** The loader verifies each file's SHA-256 against the manifest before loading it, so it never mixes output from two different generator runs.

---

# Implementation Notes for the Generator

- Python 3.12, NumPy, and pandas or PyArrow for CSV writing. Exact versions pinned.
- Use vectorized NumPy operations for the children and scoring stages. With about 5.85 million children and 18 history years, per-row Python loops will be too slow.
- Run the score chain one year at a time, from the earliest first scored Christmas to `scoringYear`. Keep each year's final scores in a compact per-year array (for example, `int16` in hundredths of a point: about 18 years × 5.85 million children × 2 bytes ≈ 210 MB). Starting scores, deltas, outcomes, and bubble flags can all be derived from those arrays.
- Work with array positions internally and convert to GUID text only when writing files.
- Write the Great Scroll Archive after the chain finishes, in Child file order, one block of children at a time. That gives the child-grouped, sorted output the loader needs without holding 50 million full rows in memory. Generate Santa's notes from a per-child, per-year seed so they don't depend on write order.
- Stream large tables to part files instead of building them all in memory.
- Generation order: Region → City → children per city and age → households and families → names and addresses → featured children → score chain and history → current snapshot → coal → workshop → validation → manifest.
- Log progress per stage, with row counts and elapsed time.

---

# Open Questions

None. All questions are resolved.

## Resolved

| Question | Decision |
| --- | --- |
| Batch behaviour reports | Not needed. The generator does not produce this year's behaviour reports. `CurrentNiceScore` already reflects this year's behaviour up to `snapshotDate`, and real-time events adjust it from there. |
| Child total and region shares | Confirmed: 5,850,000 children aged 0–17, with the listed region shares. |
| Excel conversion | The generator is CSV only. The loader converts data into each destination's format. |
| Cosmos DB volume | One document per child, under 6 million documents (about 5.55 million). Children aged 0 have no document. |
| CurrentNiceScore destination | A Fabric Lakehouse table. Real-time events increase and decrease each child's current score. |
| Mock Workshop API hosting | An endpoint in the North Pole Hotline web app. It was an Azure Function App until 2026-11-18, when it moved into the web app to keep the Azure infrastructure simpler. |
