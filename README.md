# Santa's Naughty or Nice List

This repository holds the code of the North Pole DataWorks demo from Festive Tech Calendar 2026. The demo builds Santa's Naughty or Nice List in Microsoft Fabric from five Azure data sources. All the data is synthetic.

It holds the Azure side of the demo: the infrastructure, the data generator and loader, and the Hotline web app. It also holds parts of the Fabric workspace that work in your own workspace: the notebooks, the queries of the spreadsheet dataflow, a SQL script that creates the tables, stored procedures and views of the gold warehouse, a KQL script for the real-time database, and the semantic model and reports, with placeholders for your warehouse. It does not hold the other Fabric workspace items (pipelines, lakehouses, the warehouse itself, the Copy job, the mirrored database and the other real-time items). Those items refer to the connections and resources of our own Fabric workspace, so a copy of them would not work in another workspace. The video and the blog series show how we built them.

## Watch the Video and Read the Posts

- **The video:** [Microsoft Fabric End to End: Building Santa's Naughty or Nice List](https://www.youtube.com/watch?v=TIFeBbe3RyQ) (1:01:40) shows the whole demo.
- **The blog series:** [12 Days of Fabric](https://www.responsivex.com/insights/series/12-days-of-fabric) on the responsiveX site goes further into each part of the platform, one post a day. New posts go live each day until December 24, 2026, with a bonus post on January 5, 2027. The series page lists every post as it goes live.

| Day | Post |
| --- | --- |
| 1 | [Microsoft Fabric End-to-End Tutorial: Building Santa's Naughty or Nice List](https://www.responsivex.com/insights/data-analytics/building-santas-naughty-or-nice-list) |
| 2 | [What Is Microsoft Fabric? Workspaces, Lakehouses, Warehouses and the Medallion Architecture](https://www.responsivex.com/insights/data-analytics/what-is-microsoft-fabric) |
| 3 | [Incremental Loads from Azure SQL with Microsoft Fabric Copy Job](https://www.responsivex.com/insights/data-analytics/fabric-copy-job-incremental-load-azure-sql) |
| 4 | [Fabric Mirroring for Azure Cosmos DB, Plus OneLake Shortcuts](https://www.responsivex.com/insights/data-analytics/fabric-mirroring-azure-cosmos-db-onelake-shortcuts) |
| 5 | [REST APIs with the Copy Activity, and Orchestrating It All with Pipelines](https://www.responsivex.com/insights/data-analytics/fabric-pipelines-copy-activity-rest-api-orchestration) |
| 6 | [Taming Messy Spreadsheets: Combine Excel Files with Different Columns in Dataflow Gen2](https://www.responsivex.com/insights/data-analytics/fabric-dataflow-gen2-excel-spreadsheets) |
| 7 | [Data Cleansing with PySpark Notebooks: Quarantine Tables, Duplicates and Unit Conversion](https://www.responsivex.com/insights/data-analytics/fabric-pyspark-notebook-data-cleansing) |
| 8 | [Flattening Nested JSON and Scoring Business Rules into a Fabric Warehouse](https://www.responsivex.com/insights/data-analytics/fabric-flatten-nested-json-warehouse-business-rules) |
| 9 | [Microsoft Fabric Real-Time Intelligence: Eventstream, Eventhouse, and KQL](https://www.responsivex.com/insights/data-analytics/fabric-eventstream-eventhouse-kql-azure-event-hubs) |

## What the Repository Contains

| Folder | Contents |
| --- | --- |
| [infra/](infra/) | The Bicep template that deploys the Azure sources, and the SQL script that grants access to them. See [infra/README.md](infra/README.md). |
| [data/](data/) | The Python generator that creates the demo data, and the loader that loads it into Azure and Fabric. See [data/README.md](data/README.md). |
| [apps/Hotline/](apps/Hotline/) | The North Pole Hotline, an ASP.NET Core web app. It sends behaviour reports to Event Hubs and serves the Workshop API. |
| [dataflows/](dataflows/) | The Power Query M queries of the Dataflow Gen2 that loads the supplier spreadsheets, one `.pq` file for each query. See [Import the Dataflow Queries](#import-the-dataflow-queries). |
| [notebooks/](notebooks/) | The PySpark notebooks of the Fabric workspace, to import into your own workspace. See [Import the Notebooks](#import-the-notebooks). |
| [warehouse/](warehouse/) | `create_gold_warehouse_objects.sql`, which creates the tables, stored procedures and views of the gold warehouse. See [Create the Gold Warehouse Objects](#create-the-gold-warehouse-objects). |
| [powerbi/](powerbi/) | The semantic model and the two Power BI reports, in the format of Fabric Git integration. See [Add the Semantic Model and Reports](#add-the-semantic-model-and-reports). |
| [kql/](kql/) | `HotlineKqlDatabase.kql`, which creates the tables and functions of the Hotline's KQL database. See [Create the KQL Database Objects](#create-the-kql-database-objects). |
| [azure.yaml](azure.yaml) | The Azure Developer CLI (azd) project, which deploys the template and the web app. |

## Before You Start

The template deploys into your own Azure subscription and Microsoft Entra tenant, and grants access to your own Fabric workspace. You need these before you deploy.

**An Azure subscription where you can assign roles.** The template gives each identity its roles, so you need Owner, or Contributor and User Access Administrator, on the subscription or the resource group.

**App Service quota** for one Basic (B1) Linux plan, in the region that you set in `appServiceLocation`. Check it in the Azure portal, under **Subscriptions** > **Usage + quotas**. A quota increase can take days, so request it early.

**An Entra admin: your own account, or a security group.** The template makes the admin the Entra admin of the SQL server, and gives it the data roles on Cosmos DB, Blob Storage and Event Hubs. You then load the data, run the scripts and run the web app locally with your own sign-in. Set the admin with three parameters in `infra/main.bicepparam`: `entraAdminLogin`, `entraAdminObjectId` and `entraAdminPrincipalType`.

When you work through the series on your own, use your own account. Read its values:

```powershell
az ad signed-in-user show --query "{entraAdminLogin:userPrincipalName, entraAdminObjectId:id}" --output table
```

Then set `entraAdminPrincipalType = 'User'`.

When more than one person runs the sources, use a security group, because the SQL server has only one Entra admin. Create the group, add each person, and read its values. If your tenant doesn't let you create groups, ask your Entra admin.

```powershell
az ad group create --display-name <group name> --mail-nickname <group name without spaces>
az ad group member add --group <group name> --member-id (az ad signed-in-user show --query id --output tsv)
az ad group show --group <group name> --query "{entraAdminLogin:displayName, entraAdminObjectId:id}" --output table
```

Then set `entraAdminPrincipalType = 'Group'`.

**A Fabric workspace with a workspace identity.** The template grants the workspace identity access to the sources, so the identity must exist before you deploy.

1. Create the workspace, as the [Day 2 post](https://www.responsivex.com/insights/data-analytics/what-is-microsoft-fabric) describes. Put it on a Fabric capacity; a trial capacity is enough. The template doesn't need the lakehouses yet.
2. As a workspace admin, open the **Workspace settings**, select **Workspace identity**, and select **+ Workspace identity**.
3. Find the service principal of the workspace identity in Microsoft Entra ID. It has the name of the workspace. Put its object ID in `fabricWorkspacePrincipalId`. Take the object ID, not the application (client) ID:

   ```powershell
   az ad sp list --display-name "<workspace name>" --query "[].{name:displayName, objectId:id, applicationId:appId}" --output table
   ```

   If the list shows more than one service principal with that name, take the one whose application ID or object ID matches the ID on the **Workspace identity** page.

**These tools:**

- The [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) and the [Azure Developer CLI](https://learn.microsoft.com/azure/developer/azure-developer-cli/install-azd).
- The .NET SDK version in [apps/Hotline/global.json](apps/Hotline/global.json).
- Python 3.12, for the data generator and the loader.
- PowerShell 7, for the scripts in `infra/` and `data/tools/`.
- The Microsoft ODBC Driver 18 for SQL Server, for the `sql` command of the loader.
- `sqlcmd` or SQL Server Management Studio, to run [infra/grant_sql_access.sql](infra/grant_sql_access.sql).

## Replace the Placeholders

The values of our Azure environment are not in this repository. Placeholders such as `<storageAccountName>` take their place. Most placeholders have the name of a parameter in [infra/main.bicepparam](infra/main.bicepparam). Replace them with the values of your environment before you deploy or run the code.

| File | What to replace |
| --- | --- |
| `infra/main.bicepparam` | The resource names, the location, the IP addresses, the Entra admin, and the object ID of the Fabric workspace identity. |
| `apps/Hotline/src/NorthPole.Hotline.Web.Api/appsettings.Development.json` | The Event Hubs namespace, the storage account, the SQL server and the SQL database, for a local run of the web app. Take the values from `infra/main.bicepparam`. |

Choose your own resource names. Five of them become part of a public host name, so they must be unique across Azure: the SQL server, the Cosmos DB account, the storage account, the Event Hubs namespace and the web app. A short suffix of your own, such as your initials and a number, keeps them unique. The comments in `infra/main.bicepparam` give the rules for each name, and Microsoft lists the [naming rules of every resource type](https://learn.microsoft.com/azure/azure-resource-manager/management/resource-name-rules).

Set `location` to the region of your Fabric capacity, so that Fabric reads the sources in the same region. In `sqlClientIpAddresses`, put the public IP address of each machine that runs the loader, runs the web app locally, or runs the integration tests, or `[]` if none does. A placeholder left in place fails the deployment.

## Set Up the Demo

1. Get what [Before You Start](#before-you-start) lists, then replace the placeholders, as [Replace the Placeholders](#replace-the-placeholders) describes.
2. Deploy the Azure resources and the Hotline web app with `azd up`, as [Deploy with azd](#deploy-with-azd) describes.
3. Grant SQL access to the app identity and the Fabric workspace identity with [infra/grant_sql_access.sql](infra/grant_sql_access.sql). [infra/README.md](infra/README.md#deploy) describes this step.
4. Generate the demo data and load it, as [data/README.md](data/README.md) describes. The `lakehouse` command of the loader needs a Fabric workspace with a lakehouse, which this repository does not create. Skip that command if you have none.
5. Upload the Workshop API records with [data/tools/Publish-WorkshopApiRecordFile.ps1](data/tools/Publish-WorkshopApiRecordFile.ps1). With `-HotlineAppName`, the script also restarts the web app, so the Workshop API serves the new records.

### Deploy with azd

`azd up` deploys [infra/main.bicep](infra/main.bicep) with [infra/main.bicepparam](infra/main.bicepparam) into one resource group. Then it builds the web app in `apps/Hotline/src/NorthPole.Hotline.Web.Api` and publishes it to the App Service web app that the template creates. azd finds the web app by its `azd-service-name` tag.

It needs the Azure Developer CLI, the Azure CLI (to create the resource group) and the .NET SDK, which [Before You Start](#before-you-start) lists.

Keep `deployHotlineApp = true` in `infra/main.bicepparam`. With `false`, the template doesn't create the web app, and azd has no target for the app.

Run these commands from the root of the repository:

```powershell
# Sign in. Add --tenant-id <tenant-id> (azd) and --tenant <tenant-id> (az) for a different tenant.
azd auth login
az login

# Create the resource group, if it doesn't exist.
az group create --subscription <subscription-id> --name <resourceGroupName> --location <location>

# Create an azd environment that points at the subscription and the resource group.
azd env new <environmentName>
azd env set AZURE_SUBSCRIPTION_ID <subscription-id>
azd env set AZURE_LOCATION <location>
azd env set AZURE_RESOURCE_GROUP <resourceGroupName>

# Deploy the template, then build and publish the web app.
azd up
```

azd keeps the environment in the `.azure` folder, which `.gitignore` excludes. After a change to the web app only, run `azd deploy` to publish the app without a new deployment of the template.

`azd up` deploys the same template as the `az deployment group create` command in [infra/README.md](infra/README.md#deploy). A deployment replaces every app setting, so it also clears the `WorkshopApi__OutageMessage` setting of the Chapter 9 outage.

## Import the Dataflow Queries

The files in [dataflows/Dataflow_ExcelCoalChute/](dataflows/Dataflow_ExcelCoalChute/) are the queries of `Dataflow_ExcelCoalChute`, the Dataflow Gen2 that combines the three suppliers' coal spreadsheets into one bronze table. They go with the [Day 6 post](https://www.responsivex.com/insights/data-analytics/fabric-dataflow-gen2-excel-spreadsheets), Taming Messy Spreadsheets: Combine Excel Files with Different Columns in Dataflow Gen2, which explains each query. Use them when you get to step 4 of that post, not during the setup.

| File | What it does |
| --- | --- |
| `WorkspaceId.pq` | Reads the ID of your workspace from the variable library |
| `BronzeLakehouseId.pq` | Reads the ID of `BronzeLakehouse` from the variable library |
| `CoalColumnMap.pq` | The column map: each bronze column, and its name in each supplier's spreadsheet |
| `CoalIgnoredColumns.pq` | The spreadsheet columns to drop, such as `Notes` |
| `fnReadCoalSheet.pq` | A function that reads one spreadsheet, renames its columns with the map, and stops the refresh on a column it doesn't know or a column that's missing |
| `CoalChute.pq` | Reads every spreadsheet in the Inbox, adds the country, supplier, file name, unit and load time, and combines them |

Before you start, finish steps 1 to 3 of the Day 6 post. The queries need:

- The variables `WorkspaceId` and `BronzeLakehouseId` in `VariableLibrary_EnvironmentConfig`. If your variable library has another name, change it in `WorkspaceId.pq` and `BronzeLakehouseId.pq`.
- The spreadsheets in the `CoalChute/Inbox` folder of `BronzeLakehouse`, in a folder for each country, such as `CoalChute/Inbox/AU/SootHappens_2026-11-27.xlsx`. The sample spreadsheets are in [data/samples/coal-chute/](data/samples/coal-chute/), and the loader's `coal` command uploads them (see [data/README.md](data/README.md)).

Then build the dataflow:

1. In your workspace, create a Dataflow Gen2 named `Dataflow_ExcelCoalChute`.
2. Add the queries in the order of the table above. For each file, add a blank query, open the **Advanced editor**, replace its text with the content of the file, and select **OK**. Then rename the query to the file name without `.pq`. The queries call each other by name, so the names must match exactly.
3. When the editor asks how to connect to the Inbox, sign in with your organizational account.
4. Give `CoalChute` a data destination, as step 8 of the Day 6 post describes: `BronzeLakehouse`, table `dbo.CoalChute`, with **Navigate using full hierarchy** turned on, **Use automatic settings** turned off, and **Append** as the update method. The other queries have no destination.
5. Save and run the dataflow.

The column names in `CoalColumnMap.pq` match the sample spreadsheets. If a supplier adds a column, the refresh stops with a message that names it: add the column to `CoalColumnMap.pq`, or to `CoalIgnoredColumns.pq` to drop it.

## Import the Notebooks

The notebooks in [notebooks/](notebooks/) are the PySpark notebooks of our Fabric workspace, exported without their links to our workspace and lakehouses. They go with the [Day 7 post](https://www.responsivex.com/insights/data-analytics/fabric-pyspark-notebook-data-cleansing), Data Cleansing with PySpark Notebooks, and the [Day 8 post](https://www.responsivex.com/insights/data-analytics/fabric-flatten-nested-json-warehouse-business-rules), Flattening Nested JSON and Scoring Business Rules into a Fabric Warehouse. Import them when you get to those posts, not during the setup. They use the storage items that the [Day 2 post](https://www.responsivex.com/insights/data-analytics/what-is-microsoft-fabric) creates (`BronzeLakehouse`, `SilverLakehouse` and `GoldWarehouse`), and the bronze tables that the earlier posts load.

1. Import the `.ipynb` files into your Fabric workspace from the workspace toolbar. You can import more than one file at a time.
2. Open each notebook. Its first cell says which lakehouse to attach as the default lakehouse. Add that lakehouse to the notebook, and pin it to make it the default. Microsoft's [notebook documentation](https://learn.microsoft.com/fabric/data-engineering/how-to-use-notebook) shows both steps.

The notebooks find the lakehouses and the warehouse by name. If you gave them other names, change the names in the notebooks.

## Create the Gold Warehouse Objects

The notebooks that load gold write to tables that must already exist in `GoldWarehouse`, and the pipeline empties them with stored procedures before each load. [warehouse/create_gold_warehouse_objects.sql](warehouse/create_gold_warehouse_objects.sql) creates them all, with the views that the reports use. It goes with the [Day 8 post](https://www.responsivex.com/insights/data-analytics/fabric-flatten-nested-json-warehouse-business-rules), Flattening Nested JSON and Scoring Business Rules into a Fabric Warehouse.

1. Open `GoldWarehouse` in your Fabric workspace, and select **New SQL query**.
2. Paste the script, and select **Run**. The editor runs each batch between the `GO` lines on its own.

The script is idempotent: it creates only the tables that are missing, keeps the data in existing ones, and creates or updates every stored procedure and view.

## Create the KQL Database Objects

The real-time posts read the behaviour reports with KQL functions in `HotlineKqlDatabase`. [kql/HotlineKqlDatabase.kql](kql/HotlineKqlDatabase.kql) creates the tables and every function in one command. It goes with the [Day 9 post](https://www.responsivex.com/insights/data-analytics/fabric-eventstream-eventhouse-kql-azure-event-hubs), Microsoft Fabric Real-Time Intelligence: Eventstream, Eventhouse, and KQL.

1. In `HotlineKqlDatabase`, create the OneLake shortcuts to the `SilverLakehouse` tables `Child`, `CurrentNiceScore`, `Household`, `Region` and `ScoreBand`, as the Day 9 post shows.
2. Open a KQL queryset of `HotlineKqlDatabase`, paste the script, place the cursor in it, and select **Run**.

The script is idempotent: it creates only the tables that are missing, keeps the data in existing ones, and creates or updates every function.

## Add the Semantic Model and Reports

The folders in [powerbi/](powerbi/) are the semantic model and the two Power BI reports from the Day 12 post, From Data to Decisions: Supply vs. Demand Views and Power BI on Fabric. They're in the format that Fabric Git integration uses, with the model in TMDL and the reports in PBIR:

| Folder | What it is |
| --- | --- |
| `SemanticModel_NiceList.SemanticModel` | The semantic model. It reads `GoldWarehouse` in Direct Lake mode, including the supply and demand views, and has the measures that the reports use |
| `Report_MrsClausDashboard.Report` | The Mrs. Claus Dashboard: toy production, coal coverage, the coal to reorder, and a second page, Christmas Eve Flight Ops |
| `Report_ChildHistory.Report` | The drill-through report: every Christmas of one child in the Great Scroll |

Before you start, the model needs data to read:

- The tables, stored procedures and views in `GoldWarehouse` (see [Create the Gold Warehouse Objects](#create-the-gold-warehouse-objects)).
- The Nice List and the gift and coal supply loaded into gold, by the pipeline from the Day 8 post with the supply branches that the Day 12 post adds.

Then add the items to your workspace:

1. Open `powerbi/SemanticModel_NiceList.SemanticModel/definition/expressions.tmdl`, and replace the two placeholders:
   - `<goldWarehouseSqlEndpoint>`: the SQL connection string of `GoldWarehouse`. In the warehouse, open **Settings** > **SQL endpoint**, and copy the connection string.
   - `<goldWarehouseId>`: the ID of `GoldWarehouse`. Open the warehouse, and copy the ID from the browser address, after `/datawarehouses/`.
2. Connect your workspace to a Git repository in **Workspace settings** > **Git integration**, if it isn't connected yet.
3. Copy the three folders into the folder of that repository that the workspace syncs, and commit and push them.
4. In the workspace, select **Source control** > **Updates** > **Update all**. Fabric creates the semantic model and the two reports.
5. Open `Report_MrsClausDashboard`. To see a child's history, right-click a child in a table, and select **Drill through** > **Child History**.

The reports find the model by its folder name (`../SemanticModel_NiceList.SemanticModel` in each `definition.pbir`), so keep the three folders side by side. If your warehouse has another name, the model still works: it finds the warehouse by the endpoint and ID, not by name.

## Run the Scenarios

The Hotline web app sends a steady flow of background reports, and runs scripted scenarios on request, such as the sibling spree and the bubble flip that the real-time posts use. Its control endpoints are under `/api`, and the Workshop API is at `/api/production`:

| Request | What it does |
| --- | --- |
| `GET /api/status` | Shows the background reports, the child pool, the reports sent to Event Hubs, the scenarios and the Workshop records. |
| `POST /api/scenarios/siblingSpree` | Starts the sibling spree. `DELETE` stops it. |
| `POST /api/scenarios/bubbleFlip` | Starts the bubble flip. `DELETE` stops it. |
| `GET /api/background` | Shows whether the background reports run, and the delay between them. |
| `POST /api/background/start`, `POST /api/background/stop` | Starts or stops the background reports. |
| `PUT /api/background/rate` | Changes the delay between background reports. |
| `POST /api/pool/refresh` | Reloads the children that the reports are about, for example after a new load of the registry. |
| `GET /api/production?countryCode=AU` | Reads a page of Workshop API records. |

Send them in any of these ways:

- **The Swagger page** of the web app, at `/swagger`, in a browser.
- **[Hotline.http](apps/Hotline/src/NorthPole.Hotline.Web.Api/Hotline.http)**, in Visual Studio, JetBrains Rider, or Visual Studio Code with the REST Client extension.
- **[Hotline.postman_collection.json](apps/Hotline/src/NorthPole.Hotline.Web.Api/Hotline.postman_collection.json)**, in Postman.

`Hotline.http` and the Postman collection send to a local run, at `https://localhost:7243`. To send to the web app in Azure, set their `baseUrl` variable to `https://<hotlineAppName>.azurewebsites.net`, the `hotlineDefaultHostName` output of the deployment.

The endpoints need no sign-in: anyone who can reach the web app can start and stop scenarios. Stop the web app when you don't need it, as [Costs and Cleanup](#costs-and-cleanup) shows.

## Run the Web App Locally

The web app runs in Azure, where Fabric reaches it. You can also run it on your own machine, to explore or debug it. Fabric keeps using the web app in Azure: the Copy activity of the [Day 5 post](https://www.responsivex.com/insights/data-analytics/fabric-pipelines-copy-activity-rest-api-orchestration) calls the Workshop API at its public URL, which can't reach your machine.

> [!WARNING]
> A local run sends its reports to the same event hub as the web app in Azure. While both run, the Eventstream gets the reports of both, so it gets twice the background reports, and a scenario runs beside the other app's reports. Stop the web app in Azure while you run it locally:
>
> ```powershell
> az webapp stop --name <hotlineAppName> --resource-group <resourceGroupName>
> ```
>
> Start it again with `az webapp start` and the same parameters. A local run starts with its background reports turned off (`Hotline:BackgroundEnabled` is `false` in `appsettings.Development.json`), so it sends only the scenarios that you start, until you send `POST /api/background/start`.

1. Replace the placeholders in [appsettings.Development.json](apps/Hotline/src/NorthPole.Hotline.Web.Api/appsettings.Development.json) with the values from `infra/main.bicepparam`: the Event Hubs namespace, the storage account, the SQL server and the SQL database. The file holds no keys or passwords: the app signs in with Microsoft Entra ID.
2. Add the public IP address of your machine to `sqlClientIpAddresses`, and deploy the template again (`azd provision`).
3. Sign in to the Azure CLI as the Entra admin, or as a member of the admin group (`az login`). The app uses that sign-in, through `DefaultAzureCredential`, to read the registry, read the Workshop records and send the reports.
4. Upload the Workshop API records, as step 5 of [Set Up the Demo](#set-up-the-demo) shows, if you haven't yet.
5. Trust the .NET development certificate, once on each machine: `dotnet dev-certs https --trust`.
6. Start the app from the `apps/Hotline` folder, so that `dotnet` reads its `global.json`:

   ```powershell
   cd apps/Hotline
   dotnet run --project src/NorthPole.Hotline.Web.Api --launch-profile https
   ```

The app listens on `https://localhost:7243`. Open `https://localhost:7243/swagger`, or send the requests in `Hotline.http`, as [Run the Scenarios](#run-the-scenarios) shows.

## Run the Tests

The Hotline tests need the .NET SDK version in [apps/Hotline/global.json](apps/Hotline/global.json). Run them from the `apps/Hotline` folder, so that `dotnet test` reads that file:

```powershell
cd apps/Hotline
dotnet test
```

The unit tests need no Azure resources, and neither do the endpoint tests in the integration test project: they use mocks. To run only the unit tests, use `dotnet test --project test/NorthPole.Hotline.Testing.Unit.MsTest`.

A few integration tests use your Azure resources. They are skipped unless these environment variables are set:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__Registry` | The `Registry` connection string from `appsettings.Development.json`. |
| `EventHub__FullyQualifiedNamespace` | `<eventHubNamespaceName>.servicebus.windows.net` |
| `EventHub__Name` | `behaviour-reports` |
| `WorkshopApi__RecordsContainerUri` | `https://<storageAccountName>.blob.core.windows.net/workshop-api` |
| `WorkshopRecordsCsvPath` | The full path of a generated `WorkshopApiRecords.csv`, which the generator writes to `data/output/workshop-api/`. |

For example, in PowerShell: `$env:EventHub__Name = 'behaviour-reports'`. These tests sign in with your Azure CLI sign-in, so they need the same access as a local run: the Entra admin, and your IP address in `sqlClientIpAddresses`. The Event Hubs test sends real reports to the event hub, so they reach the Eventstream.

The Python tests are in `data/tests`. [data/README.md](data/README.md#tests) shows how to run them.

## Costs and Cleanup

The Azure resources cost money while they exist, even when nothing uses them:

- The App Service plan (Basic B1) of the web app.
- The Event Hubs namespace (Standard, one throughput unit).
- The Cosmos DB container. Autoscale never goes below a tenth of `cosmosMaxAutoscaleThroughput`, so it costs something every hour.
- Log Analytics and Application Insights, for the data that they take in.
- Blob Storage, for the files.

The SQL database is serverless: it pauses after an hour without connections, and then you pay for its storage only. The Fabric capacity is billed on its own: a trial capacity costs nothing, and you can pause a paid (F SKU) capacity when you don't use it.

Stop the web app when you don't need it. A stopped app sends no reports, and nobody can call its endpoints. The App Service plan still costs money while the app is stopped.

```powershell
az webapp stop --name <hotlineAppName> --resource-group <resourceGroupName>
az webapp start --name <hotlineAppName> --resource-group <resourceGroupName>
```

When you're done with the demo, delete the resource group. That deletes every resource that the template created, with all the data in them:

```powershell
az group delete --name <resourceGroupName>
```

## License

The code in this repository is available under the [MIT License](LICENSE).
