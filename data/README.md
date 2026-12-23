# Naughty or Nice Demo Data Generator

This generator creates the demo data for the **North Pole DataWorks** session. It follows the rules in [GenerateDemoData.md](GenerateDemoData.md). The generator writes CSV files only. A separate loader converts them and loads them into Azure SQL, Cosmos DB, Blob Storage, the Workshop API, and the Fabric Lakehouse.

## Set Up

You need Python 3.12.

```powershell
cd data
py -3.12 -m venv .venv
.venv/Scripts/python -m pip install -r requirements.txt
```

The package versions are pinned in `requirements.txt`. Do not change them without a reason, because NumPy can change its random number algorithms between versions. A change of version can change the output.

## Run

Run the generator from the `data` folder:

```powershell
.venv/Scripts/python -m naughtyornice
```

With the default settings, a run takes about 4 minutes and writes about 8 GB to `data/output/`. The folder is in `.gitignore`.

The run does these steps:

1. It removes the old output folders (`sql`, `cosmos`, `blob`, `workshop-api`, `lakehouse`, `validation`, and `manifest.json`).
2. It generates every dataset.
3. It validates the result and writes `validation/Summary.md`.
4. It writes `manifest.json`.

If a validation check fails, the exit code is 1.

### Options

| Option | Effect |
| --- | --- |
| `--config PATH` | Use a different config file. The default is `data/config/generate-config.yaml`. |
| `--set SECTION.KEY=VALUE` | Override a config value. You can use this option more than one time. The value is read as YAML. |
| `--seed N` | Same as `--set generation.seed=N`. |
| `--total-children N` | Same as `--set children.totalChildren=N`. |
| `--output-directory PATH` | Same as `--set generation.outputDirectory=PATH`. A relative path starts at the repository root. |
| `--skip-validation` | Do not run the validation checks. |
| `--compare-manifest A B` | Compare two `manifest.json` files and exit. The run timestamp and the output directory are ignored. |

For a quick test, use a smaller dataset in a different folder:

```powershell
.venv/Scripts/python -m naughtyornice --total-children 300000 --output-directory data/output-small
```

Do not use fewer than about 200,000 children. In a smaller dataset, the featured children may not have a matching household. For example, Tilly and Hamish need a two-child household in Ballarat with children aged 9 and 7.

### Check Determinism

```powershell
.venv/Scripts/python -m naughtyornice --output-directory data/output-a
.venv/Scripts/python -m naughtyornice --output-directory data/output-b
.venv/Scripts/python -m naughtyornice --compare-manifest output-a/manifest.json output-b/manifest.json
```

## Files

| Path | Contents |
| --- | --- |
| `config/generate-config.yaml` | All settings, with the defaults from the plan |
| `reference/` | Committed reference lists: regions (states and territories), cities, first names, surnames, diminutives, and street names |
| `naughtyornice/geography.py` | Children per region, city, and age |
| `naughtyornice/families.py` | Groups children into households without changing the age distribution |
| `naughtyornice/people.py` | Dates of birth, genders, names, addresses, featured children, and IDs |
| `naughtyornice/sql.py` | `Region`, `City`, `Household`, and `Child` |
| `naughtyornice/scores.py` | The yearly score chain and the rank-based calibration |
| `naughtyornice/archive.py` | The Great Scroll Archive, Santa's notes, and `CurrentNiceScore` |
| `naughtyornice/coal.py` | Coal demand, depots, and supplier spreadsheets |
| `naughtyornice/workshop.py` | Gift demand, workbenches, and the messy Workshop API records |
| `naughtyornice/validation.py` | The end-of-run checks and `Summary.md` |
| `naughtyornice/output.py` | CSV writing, part files, and file hashes |
| `requirements.txt` | Pinned package versions |
| `tools/coal_csv_to_xlsx.py` | Converts the coal supplier CSV files to `.xlsx`, as defined in the plan. Builds the samples in `samples/coal-chute/`. It uses the same conversion as the `coal` loader (`northpoleloader/spreadsheets.py`). The generator does not use it. |
| `tools/Publish-WorkshopApiRecordFile.ps1` | Uploads `output/workshop-api/WorkshopApiRecords.csv` to the `workshop-api` container and restarts the North Pole Hotline web app, which serves the Workshop API. It changes nothing when the blob already has the same content. Run it with `-WhatIf` first. |

## Decisions That Add to the Plan

The plan does not specify these items. These are the decisions in the code:

- **Score chain: age expectation shift.** With only the plan's formula, children keep their high baby scores into the terrible twos, so ages 2 to 3 get *less* coal than ages 7 to 9. The validation rule then fails. The setting `scores.ageExpectationShift` (default `1.0`, now also in the plan) adds the change in typical score from last year's age to this year's age. Set it to `0` to remove it.
- **Week-ending day.** Weekly files end on Fridays, so the latest file is `2026-11-27` and the incident file is `2026-12-04`. To change the day, set `generation.weekEndingDay`.
- **Ages on Christmas Eve.** A child who is 17 on 1 December and has a birthday before 25 December is 18 on Christmas Eve. `AgeAtChristmasEve` shows 18. For the score model, this age uses the age-17 behaviour. For gifts, it uses the `16-17` age range.
- **Featured children.** Their names, ages, cities, and dates of birth are fixed. Their dates of birth are set relative to `snapshotDate`. Little Timmy, Jacko, and Kirra replace only children, and Tilly and Hamish replace a two-child household. Their temperaments are fixed so that their histories fit their stories. Fixed current scores are Timmy 50.50, Tilly 88.00, Jacko 27.40, and Kirra 97.80. Each featured child changes rank with the child whose score is nearest to the target, so the band counts stay exact.
- **Depot coverage.** The rule "the shortage depot has the lowest coverage" compares each depot's supply with an equal share of its region's demand.
- **Coal history.** If subtracting a week of production would make an earlier week's stock less than 15% of the latest week's stock, the earlier stock is set to 85 to 93% of the next week's stock instead.
- **Workshop API problems.** The Workshop API records have only five problems: age ranges in three formats (`6-8`, `6 to 8`, and `six-ish to eight`), quantities as text with a unit, `heaps`, negative values, and duplicates. A quantity as text has no commas, for example `1200 gifts` or `350 per day`. A value of 1 uses the singular unit, for example `1 elf` or `1 gift`. A negative value is the true value with a minus sign. Duplicate records copy the raw values of the original record, but have a new `ReportId` and a different `ReportedBy`. Tier names, timestamps, and workbench names are always clean, and no quantity is empty.
- **Workbench names in the API.** `WorkshopApiRecords.csv` identifies the workbench by `WorkbenchName`, for example `Bench 07 - Tinsel Row`, and has no `WorkbenchId`. Each name is unique within a country. `validation/WorkshopProductionClean.csv` has both columns.
- **Extra config.** The config file also contains the tables from the plan (age weights, behaviour by age, sibling age gaps, depots, and gift coverage) and some smaller settings (for example `unitAddressRate` and `babyNoteMaxAge`), so you can change them without a code change.

# Loader

The loader (`northpoleloader`) loads the generator's output into the Azure resources that [infra/main.bicep](../infra/main.bicep) deploys. Each destination is a separate command, so you can load one destination at a time, in any order, and run a command again as often as you need.

This README also refers to items of the Fabric workspace that this repository doesn't hold. The blog series builds them, and the [series page](https://www.responsivex.com/insights/series/12-days-of-fabric) lists each post as it goes live:

- The workspace, `BronzeLakehouse` and `SilverLakehouse`: the [Day 2 post](https://www.responsivex.com/insights/data-analytics/what-is-microsoft-fabric).
- The Copy job that copies the Children's Registry to bronze: the [Day 3 post](https://www.responsivex.com/insights/data-analytics/fabric-copy-job-incremental-load-azure-sql).
- `Pipeline_IngestCoalChute` and its dataflow, which load the coal spreadsheets into `BronzeLakehouse.dbo.CoalChute`: the [Day 6 post](https://www.responsivex.com/insights/data-analytics/fabric-dataflow-gen2-excel-spreadsheets).
- The silver notebooks and their `FullRefresh` parameter: the [Day 7 post](https://www.responsivex.com/insights/data-analytics/fabric-pyspark-notebook-data-cleansing). The notebooks are in [notebooks/](../notebooks/).

| Command | Loads | Into |
| --- | --- | --- |
| `check` | Nothing. Signs in to every destination and reads it. Needs no generator output. | |
| `cosmos` | `cosmos/GreatScrollArchive/part-*.csv`, one document per child | The `GreatScrollArchive` container in Cosmos DB |
| `cosmos --delete` | Nothing. Deletes the documents of the children in an output folder, such as a trial run. | The `GreatScrollArchive` container in Cosmos DB |
| `coal` | `blob/coal-chute/AU/*.csv`, converted to `.xlsx` | `coal-chute/AU/` in Blob Storage |
| `coal --incident` | `blob/coal-chute-incidents/AU/*.csv` (the Chapter 9 file), converted to `.xlsx` | `coal-chute/AU/` in Blob Storage |
| `sql` | `sql/Region.csv`, `sql/City.csv`, `sql/Household/part-*.csv`, `sql/Child/part-*.csv` | The Children's Registry tables in Azure SQL Database |
| `lakehouse` | `lakehouse/CurrentNiceScore/part-*.csv` | `SilverLakehouse.dbo.CurrentNiceScore` in the Fabric workspace `North Pole DataWorks` |
| `all` | Every command above, in order, except `coal --incident` | |
| `status` | Nothing. Shows which part files each command has loaded. | |

## Set Up the Loader

Install the loader's packages into the generator's venv:

```powershell
cd data
.venv/Scripts/python -m pip install -r requirements-loader.txt
```

The `sql` command also needs the Microsoft ODBC Driver 18 for SQL Server (`winget install Microsoft.msodbcsql.18`), and your IP address in `sqlClientIpAddresses` in the parameter file.

The `lakehouse` command needs the Contributor role (or higher) in the Fabric workspace. It finds the workspace and lakehouse by name. Use `--workspace` and `--lakehouse` for other names, or pass their IDs.

The loader signs in with your Azure CLI sign-in (`DefaultAzureCredential`). Before you load, check that the CLI uses the right subscription:

```powershell
az account show --query "{subscription:name, tenant:tenantId}" -o table
```

The loader reads the resource names from the infra parameter file, `infra/main.bicepparam`, and builds the endpoints from them the same way `infra/main.bicep` does. The Cosmos DB database and container names and the coal container name come from the template's defaults. Use `--parameter-file` for a different parameter file.

Only `cosmos --max-throughput` needs the resource group of the Azure resources. Give it with `--resource-group`, or set the `NORTHPOLE_RESOURCE_GROUP` environment variable once:

```powershell
$env:NORTHPOLE_RESOURCE_GROUP = '<resourceGroupName>'
```

## Run the Loader

Run the loader from the `data` folder. Run `check` first, before the generator if you like. It signs in to Cosmos DB, Blob Storage, Azure SQL, and the Fabric lakehouse, and reads each one, so a missing role, firewall rule, package, or resource name shows up in seconds. It writes nothing, so the first load still tests the write permissions.

```powershell
.venv/Scripts/python -m northpoleloader check              # Sign in to every destination. Writes nothing.
.venv/Scripts/python -m northpoleloader all --dry-run      # After the generator: check and convert every file.
.venv/Scripts/python -m northpoleloader cosmos --max-throughput 40000 --concurrency 200   # Load the Great Scroll Archive.
.venv/Scripts/python -m northpoleloader coal --dry-run     # Check and convert the coal files. Uploads nothing.
.venv/Scripts/python -m northpoleloader coal               # Upload the weekly coal spreadsheets.
.venv/Scripts/python -m northpoleloader coal --incident    # Before Chapter 9: upload the incident file.
.venv/Scripts/python -m northpoleloader sql --dry-run      # Check the registry files and row counts. Writes nothing.
.venv/Scripts/python -m northpoleloader sql                # Load the registry, then add the keys and indexes.
.venv/Scripts/python -m northpoleloader lakehouse          # Write SilverLakehouse.dbo.CurrentNiceScore.
.venv/Scripts/python -m northpoleloader status             # Show what is loaded.
```

## How a Rerun Works

- **The manifest decides what loads.** The loader reads `manifest.json`, not the folder listing. It checks each file's SHA-256 against the manifest before it loads the file, so it never mixes the output of two generator runs.
- **Part files are the unit of work.** The loader records each part file after the whole file has loaded, in `output/.loader/progress.json`. A rerun skips the recorded files and loads the rest. If you stop a run, run the same command again to continue.
- **Progress is per target.** The record is kept for each destination instance, for example each Cosmos DB endpoint and container. Progress against one environment doesn't count for another.
- **New generator output loads again.** A file with a new SHA-256 doesn't match its old record, so it loads again. Use `--force` to load every part again.
- **Loads overwrite, they don't delete.** Cosmos DB documents are upserted with `id` = `ChildId`, so a reload overwrites the same documents. If a new generator run has fewer children, the extra documents from the earlier run stay in the container.
- **Coal files upload once.** `Pipeline_IngestCoalChute` moves the files out of `coal-chute`, and the dataflow appends their rows to `BronzeLakehouse.dbo.CoalChute`. So a rerun of `coal` doesn't upload a file again because the container is empty. It uploads only the files that aren't recorded. To reset the demo, clear the bronze table, then run `coal --force`.
- **SQL progress is in the database.** The `sql` command loads each part file in one transaction, and the same transaction records the part in `etl.LoadProgress`. A part that fails rolls back completely, so a rerun never adds duplicate rows. When every part is loaded, the command checks each table's row count against the manifest, then runs [02-AddKeysAndIndexes.sql](sql/02-AddKeysAndIndexes.sql). If a count is wrong, it stops before the keys.
- **A new generator run needs `sql --reset`.** If `etl.LoadProgress` has a part with a different SHA-256, the database holds another generator run, and the command stops. `sql --reset` drops the four registry tables, clears their `etl.LoadProgress` rows, and loads everything again. The database keeps counting `RowVersion` up, so the Copy job copies every reloaded row again, and rows of the earlier run stay in bronze and silver. Reset them as [Rebuilding the SQL Database](#rebuilding-the-sql-database) describes.
- **`CurrentNiceScore` loads in one commit.** The `lakehouse` command writes every part file in one Delta overwrite commit, at the path `Tables/dbo/CurrentNiceScore`, so the table changes all at once or not at all. The commit records each part's SHA-256. The real-time flow updates the table in place, so a rerun skips the load when the table already holds this generator run. `--force` overwrites it and discards those updates. A table that something else wrote last is overwritten.

## Rebuilding the SQL Database

After `sql --reset`, or after the SQL database is created again, reset bronze and silver together. A new database starts `RowVersion` at a low value, and bronze still holds the old rows with higher values, so silver would keep the old rows.

1. Remove the rows from the bronze registry tables.
2. Reset or recreate the Copy job, so that it does a full copy.
3. Run the silver notebooks with `FullRefresh` set to true.

A run with `FullRefresh` set to true also removes the silver rows that are no longer in bronze. Incremental runs don't remove them, because `RowVersion` doesn't record deletes.

## Cosmos DB Speed

The container's throughput limits the load more than the loader does. Each upsert of a 2–5 KB document costs about 10–20 RU, so at the template's default of 4,000 RU/s the 5.55 million documents take 4–8 hours. `--max-throughput 40000` raises the container's autoscale maximum for the run and sets it back afterwards, also when the run fails or you stop it. It changes the throughput with the Azure CLI, so it needs a control plane role, such as Contributor, on the Cosmos DB account. If setting it back fails, the loader prints the command to run.

Autoscale bills each hour at the highest RU/s used in that hour. A redeploy of the template also resets the throughput to `cosmosMaxAutoscaleThroughput`. With more RU/s, raise `--concurrency` (default 50) too: one request takes tens of milliseconds, so 50 requests in flight send only about 1,000 documents a second.

## Try It Small First

A trial run with 100,000 children tests the whole path against the real Azure resources in minutes. It writes 0.12 GB. Keep it in `data/output/trial`: git ignores that folder, and a full generator run doesn't delete it.

```powershell
.venv/Scripts/python -m northpoleloader check
.venv/Scripts/python -m naughtyornice --total-children 100000 --output-directory data/output/trial
.venv/Scripts/python -m northpoleloader all --output-directory output/trial
```

The loaders log their rate (rows or documents a second). Multiply the trial times by about 58 to estimate the full run.

Before the full load, remove the trial data:

| Destination | What to do |
| --- | --- |
| Cosmos DB | `cosmos --delete --output-directory output/trial`. Upserts never delete, so the trial documents would otherwise stay. |
| Coal Chute | Nothing, if `Pipeline_IngestCoalChute` hasn't run. If it ran, clear `BronzeLakehouse.dbo.CoalChute`, then run `coal --force` after the full generator run. |
| Azure SQL | `sql --reset` on the full output. |
| Lakehouse | Nothing. The full load overwrites the table, because the hashes are different. |

## Expected Times

Measured on a 32-core workstation with the 100,000-child trial. The Azure times are estimates: the network and the size of each Azure resource set them, so the trial run gives the real numbers for your setup.

| Step | 100,000 children (measured) | 5.85 million children (estimate) |
| --- | --- | --- |
| Generator | 6.5 s, 0.12 GB | About 4–7 minutes, 7–8 GB |
| `check` | — | Under a minute, plus up to a minute if the serverless database is paused |
| `all --dry-run` | 5 s | 3–5 minutes |
| `cosmos` at 4,000 RU/s | — (about 6 minutes) | 4–8 hours |
| `cosmos --max-throughput 40000 --concurrency 200` | — | 30–90 minutes |
| `coal` | — | Under a minute (19 small files) |
| `sql` | 4.3 s into LocalDB (60,000 rows a second, keys 1.8 s) | 10–30 minutes: 5–15 to load 8.9 million rows over the internet, 5–15 to add the keys on 2 vCores |
| `lakehouse` | 0.4 s to a local Delta table (600,000 rows a second) | 1–5 minutes, most of it the upload to OneLake |

The registry has 8 regions, 66 cities, about 3.08 million households, and 5.85 million children. The Great Scroll Archive has about 50 million rows, as 5.55 million documents.

## Tests

The loader tests need no Azure resources. They use fakes for the Azure clients, a local Delta table for the lakehouse, and LocalDB for SQL (the SQL tests are skipped without LocalDB and the ODBC Driver 18).

```powershell
.venv/Scripts/python -m pip install -r requirements-test.txt
.venv/Scripts/python -m pytest tests
```
