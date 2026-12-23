# Infrastructure

[main.bicep](main.bicep) deploys the Azure sources that the North Pole DataWorks Fabric workspace reads from. It is a resource group deployment into `<resourceGroupName>`, with one parameter file.

| Story name | Azure resource | Fabric reads it with | Post |
| --- | --- | --- | --- |
| Children's Registry | Azure SQL Database, serverless, Entra-only authentication | Copy job | [Day 3](https://www.responsivex.com/insights/data-analytics/fabric-copy-job-incremental-load-azure-sql) |
| Great Scroll Archive | Azure Cosmos DB for NoSQL, continuous backup, container partitioned on `/childId` | Mirroring | [Day 4](https://www.responsivex.com/insights/data-analytics/fabric-mirroring-azure-cosmos-db-onelake-shortcuts) |
| The Coal Chute | Blob Storage container `coal-chute` | Copy activity, which moves the spreadsheets into the bronze Lakehouse for the Dataflow Gen2 | [Day 6](https://www.responsivex.com/insights/data-analytics/fabric-dataflow-gen2-excel-spreadsheets) |
| WRAP (Workshop API) | An endpoint in the North Pole Hotline web app, with its records in the `workshop-api` container | Copy activity (REST) | [Day 5](https://www.responsivex.com/insights/data-analytics/fabric-pipelines-copy-activity-rest-api-orchestration) |
| North Pole Hotline | Event Hubs hub `behaviour-reports` with a `MicrosoftFabric` consumer group, and an ASP.NET Core web app on an App Service plan that sends the reports | Eventstream | [Day 9](https://www.responsivex.com/insights/data-analytics/fabric-eventstream-eventhouse-kql-azure-event-hubs) |

The template doesn't create the Fabric connections or the Fabric items that use them. They aren't Azure resources, and this repository doesn't hold them. The template grants access to the Fabric workspace identity and outputs the values that the connections need (see [Outputs](#outputs)). The blog series builds the connections and the items: the **Post** column names the post for each source, and the [series page](https://www.responsivex.com/insights/series/12-days-of-fabric) lists each post as it goes live.

## Parameter file

[main.bicepparam](main.bicepparam) names every resource. The data loader in [data/](../data/) reads the same file to find its destinations.

Set `fabricWorkspacePrincipalId` to the object ID of the service principal of the Fabric workspace identity. It is required.

`deployHotlineApp = true` deploys the App Service plan, the Hotline web app, and its diagnostic settings. With `false`, the template skips them and the `hotline*` and `workshopApiBaseUrl` outputs are empty. `appServiceLocation` puts the plan and the app in a different region from the other resources, for a subscription that has App Service quota in some regions only.

The Hotline web app also serves WRAP, the Workshop API, at `/api/production`. There is no separate app for it. The Workshop API reads `WorkshopApiRecords.csv` from the `workshop-api` container, which the `WorkshopApi__RecordsContainerUri` app setting names. Upload the file before you start the app, and restart the app after each new upload.

No endpoint of the web app needs authentication, and that includes the Hotline's control endpoints under `/api`. Anyone who can reach the app can start and stop scenarios and background reports, so turn the app off when you don't need it. The Workshop API endpoint, `/api/production`, is read-only, and its data is synthetic.

To stage the Chapter 9 outage, set the `WorkshopApi__OutageMessage` app setting by hand. While it has a value, the Workshop API returns 503 with that message. The template doesn't set it. A deployment replaces every app setting, so it also clears the outage. A change to an app setting restarts the app, which clears the Hotline's scenario state.

The App Service plan of the Hotline sender runs one instance. Don't scale it out: each instance runs its own timers, so two instances send twice the events.

The parameter file doesn't contain secrets. The SQL server has no SQL login. Its admin is the Entra admin in `entraAdminLogin` and `entraAdminObjectId`: a user or a security group, as `entraAdminPrincipalType` says. Use a group when more than one person loads the data or runs the scripts, because the server has only one Entra admin.

### Monitoring

The template creates a Log Analytics workspace (`logAnalyticsWorkspaceName`) and a workspace-based Application Insights instance (`applicationInsightsName`) in the same resource group. The Hotline web app sends telemetry to Application Insights, and its diagnostic settings send logs and metrics to the workspace.

## Deploy

1. Sign in to the subscription that holds the resource group. Sign in to its tenant first if your CLI uses a different one:

   ```powershell
   az login --tenant <tenant-id>
   az account set --subscription <subscription-name-or-id>
   ```

2. Deploy the template into `<resourceGroupName>`:

   ```powershell
   az deployment group create `
     --resource-group <resourceGroupName> `
     --parameters infra/main.bicepparam
   ```

   This command deploys the template only. To deploy the template and also publish the Hotline web app, use `azd up` with [azure.yaml](../azure.yaml) instead, as the README at the root of the repository describes.

3. Grant SQL access to the app identity and the Fabric workspace identity. Run [grant_sql_access.sql](grant_sql_access.sql) as the Entra admin, or as a member of the admin group. The script header shows the `sqlcmd` command and its variables.

4. To load data from your machine, add your IP address to `sqlClientIpAddresses` and deploy again.

## Load sizing

The initial load is large: 5.85 million children in SQL and about 5.55 million documents in Cosmos DB. Before the load, raise `sqlDatabaseMaxVCores` and `cosmosMaxAutoscaleThroughput`, then lower them again after it. The Great Scroll container indexes only `/childId`, because mirroring reads the change feed and doesn't need the index.

## Access

| Principal | Resource | Role |
| --- | --- | --- |
| Entra admin | SQL server | Entra admin |
| Entra admin | Storage account | Storage Blob Data Contributor |
| Entra admin | Cosmos DB account | Cosmos DB Built-in Data Contributor, Fabric Mirroring Reader |
| Entra admin | Event hub | Azure Event Hubs Data Sender |
| App identity | `workshop-api` container | Storage Blob Data Reader (the Workshop API reads its records) |
| App identity | Event hub | Azure Event Hubs Data Sender |
| App identity | SQL database | `db_datareader` (from the grant script) |
| Fabric workspace identity | `coal-chute` container | Storage Blob Data Contributor (the Copy activity deletes each file after it copies it) |
| Fabric workspace identity | Fabric consumer group | Azure Event Hubs Data Receiver |
| Fabric workspace identity | SQL database | `db_datareader` (from the grant script) |

Fabric mirroring for Cosmos DB connects with a read-write account key, or with a Microsoft Entra identity that has the Fabric Mirroring Reader role (`readMetadata` and `readAnalytics`). That identity can be the Fabric workspace identity, which post 4 recommends for production, or an Entra user. The template gives the Entra admin that role, but not the workspace identity. To give it, or a built-in Cosmos DB data role, to another user or group, run [Grant-CosmosDbAccess.ps1](Grant-CosmosDbAccess.ps1). Run it with `-WhatIf` first to see what it would grant.

The `fabric-eventstream` shared access policy on the event hub has Listen rights only. Use it if the Eventstream source connects with a shared access key.

## Outputs

| Output | Used by |
| --- | --- |
| `sqlServerFqdn`, `sqlDatabaseName` | Azure SQL connection |
| `cosmosAccountEndpoint`, `cosmosDatabaseName`, `cosmosContainerName` | Cosmos DB mirroring connection |
| `storageBlobEndpoint`, `coalChuteContainerName` | Coal Chute Blob Storage connection (pipeline Copy activity) |
| `workshopApiBaseUrl` | Workshop API REST connection (the Hotline web app's `/api` URL) |
| `hotlineAppName`, `hotlineDefaultHostName` | Deploying the Hotline sender and calling its scenario endpoints |
| `eventHubNamespaceFqdn`, `eventHubName`, `fabricConsumerGroupName`, `fabricEventHubAuthorizationRuleName` | Eventstream source |
| `appIdentityName`, `appIdentityPrincipalId` | [grant_sql_access.sql](grant_sql_access.sql) |

To read them from the latest deployment of the template:

```powershell
az deployment group list `
  --resource-group <resourceGroupName> `
  --query "sort_by([?properties.outputs.sqlServerFqdn], &properties.timestamp)[-1].properties.outputs"
```
