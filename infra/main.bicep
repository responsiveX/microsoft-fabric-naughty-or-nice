// North Pole DataWorks: the Azure sources that the Fabric workspace reads from.
//
//   Children's Registry   Azure SQL Database (serverless)    Copy job / Copy activity
//   Great Scroll Archive  Azure Cosmos DB for NoSQL          Mirroring
//   The Coal Chute        Blob Storage container             Copy activity, then Dataflow Gen2
//   WRAP (Workshop API)   Endpoint in the Hotline web app    Copy activity (REST)
//   North Pole Hotline    Event Hubs + sender web app        Eventstream
//
// Fabric connections aren't Azure resources, so this template can't create them. It grants the
// Fabric workspace identity access to each source and outputs the values the connections need.

targetScope = 'resourceGroup'

// General

@description('Region for every resource. Use the region of the Fabric capacity to avoid cross-region traffic.')
param location string = resourceGroup().location

@description('Name of the Entra admin: the user principal name of a user, or the display name of a group. It becomes the SQL Entra admin.')
param entraAdminLogin string

@description('Object ID of the Entra admin user or group. It gets the data roles that loading the data and running the scripts need.')
param entraAdminObjectId string

@description('Whether the Entra admin is a user or a group. Use a group when more than one person runs the sources.')
@allowed(['User', 'Group'])
param entraAdminPrincipalType string = 'User'

@description('Object ID of the service principal of the Fabric workspace identity.')
param fabricWorkspacePrincipalId string

@description('Name of the user-assigned identity of the Hotline web app, which also serves the Workshop API.')
param userAssignedIdentityName string

// Monitoring

param logAnalyticsWorkspaceName string
param applicationInsightsName string

@description('Days that the Log Analytics workspace keeps data. 30 days costs nothing extra.')
@minValue(30)
@maxValue(730)
param logAnalyticsRetentionInDays int = 30

// Children's Registry (Azure SQL)

param sqlServerName string
param sqlDatabaseName string

@description('Maximum vCores of the serverless database. Raise it for the initial 5.85 million child load, then lower it.')
@allowed([1, 2, 4, 6, 8, 10, 12, 14, 16])
param sqlDatabaseMaxVCores int = 2

@allowed(['Enabled', 'Disabled', 'SecuredByPerimeter'])
param sqlPublicNetworkAccess string = 'Enabled'

@description('Adds the "Allow Azure services" firewall rule. Fabric cloud connections need it while the server has a public endpoint.')
param sqlAllowAzureServices bool = true

@description('Client IP addresses that may connect to SQL, for example the machine that runs the loader.')
param sqlClientIpAddresses string[] = []

// Great Scroll Archive (Cosmos DB)

param cosmosAccountName string
param cosmosDatabaseName string = 'NorthPole'
param cosmosContainerName string = 'GreatScrollArchive'

@description('Autoscale maximum RU/s of the Great Scroll container. Raise it for the initial 5.55 million document load, then lower it.')
@minValue(1000)
param cosmosMaxAutoscaleThroughput int = 4000

// The Coal Chute and Workshop data (Blob Storage)

param storageAccountName string
param coalChuteContainerName string = 'coal-chute'
param workshopDataContainerName string = 'workshop-api'

// North Pole Hotline (Event Hubs)

param eventHubNamespaceName string
param eventHubName string = 'behaviour-reports'
param fabricConsumerGroupName string = 'MicrosoftFabric'

@description('Listen-only shared access policy for the Fabric Eventstream source.')
param fabricEventHubAuthorizationRuleName string = 'fabric-eventstream'

// North Pole Hotline sender (ASP.NET Core web app on an App Service plan). It also serves WRAP, the Workshop API.

@description('Deploys the Hotline web app, which also serves the Workshop API, and its App Service plan.')
param deployHotlineApp bool = true

@description('App Service plan of the Hotline sender. A dedicated plan keeps the background services running with Always On.')
param appServicePlanName string

@description('Region of the App Service plan and the Hotline web app. It can differ from location, because the subscription has App Service quota in some regions only.')
param appServiceLocation string = location

@description('Basic or higher, because Always On is not available on Free or Shared plans.')
param appServicePlanSku string = 'B1'

param hotlineAppName string

@description('The .NET major version to use for the Linux App Service runtime (e.g., 8, 9, 10).')
param hotlineDotnetVersion int = 10

@description('ISO 3166-1 alpha-2 code of the country that the Hotline reports on.')
@minLength(2)
@maxLength(2)
param hotlineCountryCode string = 'AU'

@description('Shortest random delay between two background behaviour reports, in milliseconds.')
@minValue(1)
@maxValue(3600000)
param hotlineMinDelayMilliseconds int = 150

@description('Longest random delay between two background behaviour reports, in milliseconds. The defaults give about 3 reports each second.')
@minValue(1)
@maxValue(3600000)
param hotlineMaxDelayMilliseconds int = 500

@description('Whether background reports start when the app starts. Scenarios run either way.')
param hotlineBackgroundEnabled bool = true

// Built-in role definition IDs

var roles = {
  storageBlobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
  storageBlobDataReader: '2a2b9908-6ea1-4ae2-8e65-a410df84e7d1'
  eventHubsDataSender: '2b629674-e913-4c01-ae53-ef4638d8f975'
  eventHubsDataReceiver: 'a638d3c7-ab3a-418d-83e6-5f17a39d4fde'
}

var cosmosDataContributorRoleId = '00000000-0000-0000-0000-000000000002'
var sqlServerFqdn = '${sqlServerName}${environment().suffixes.sqlServerHostname}'
var eventHubNamespaceFqdn = '${eventHubNamespaceName}.servicebus.windows.net'

// ---------------------------------------------------------------------------
// Identity and monitoring
// ---------------------------------------------------------------------------

resource appIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: userAssignedIdentityName
  location: location
}

resource logAnalyticsWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logAnalyticsWorkspaceName
  location: location
  properties: {
    sku: {
      name: 'PerGB2018'
    }
    retentionInDays: logAnalyticsRetentionInDays
  }
}

resource applicationInsights 'Microsoft.Insights/components@2020-02-02' = {
  name: applicationInsightsName
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logAnalyticsWorkspace.id
    IngestionMode: 'LogAnalytics'
  }
}

// ---------------------------------------------------------------------------
// Children's Registry: Azure SQL Database
// ---------------------------------------------------------------------------

// Entra-only authentication: no SQL login or password exists. The Fabric workspace identity and the app
// identity become contained database users through grant_sql_access.sql.
resource sqlServer 'Microsoft.Sql/servers@2023-08-01' = {
  name: sqlServerName
  location: location
  properties: {
    version: '12.0'
    minimalTlsVersion: '1.2'
    publicNetworkAccess: sqlPublicNetworkAccess
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      login: entraAdminLogin
      sid: entraAdminObjectId
      principalType: entraAdminPrincipalType
      tenantId: tenant().tenantId
    }
  }
}

resource sqlAllowAzureServicesRule 'Microsoft.Sql/servers/firewallRules@2023-08-01' = if (sqlAllowAzureServices) {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

resource sqlClientRules 'Microsoft.Sql/servers/firewallRules@2023-08-01' = [
  for (ipAddress, index) in sqlClientIpAddresses: {
    parent: sqlServer
    name: 'client-${index}'
    properties: {
      startIpAddress: ipAddress
      endIpAddress: ipAddress
    }
  }
]

resource sqlDatabase 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: sqlServer
  name: sqlDatabaseName
  location: location
  sku: {
    name: 'GP_S_Gen5'
    tier: 'GeneralPurpose'
    family: 'Gen5'
    capacity: sqlDatabaseMaxVCores
  }
  properties: {
    autoPauseDelay: 60
    requestedBackupStorageRedundancy: 'Local'
  }
}

// ---------------------------------------------------------------------------
// Great Scroll Archive: Azure Cosmos DB for NoSQL
// ---------------------------------------------------------------------------

// Fabric mirroring requires continuous backup. It connects with a read-write account key or with
// Entra ID (OAuth), not with a managed identity, so local (key) authentication stays enabled.
resource cosmosAccount 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' = {
  name: cosmosAccountName
  location: location
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    locations: [
      {
        locationName: location
        failoverPriority: 0
        isZoneRedundant: false
      }
    ]
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
    backupPolicy: {
      type: 'Continuous'
      continuousModeProperties: {
        tier: 'Continuous7Days'
      }
    }
    publicNetworkAccess: 'Enabled'
    minimalTlsVersion: 'Tls12'
    disableLocalAuth: false
  }
}

resource cosmosDatabase 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-11-15' = {
  parent: cosmosAccount
  name: cosmosDatabaseName
  properties: {
    resource: {
      id: cosmosDatabaseName
    }
  }
}

// One document per child, id = childId. Mirroring reads the change feed, not the index, so only the
// partition key is indexed. That keeps the RU cost of the 5.55 million document load down.
resource cosmosContainer 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: cosmosDatabase
  name: cosmosContainerName
  properties: {
    resource: {
      id: cosmosContainerName
      partitionKey: {
        paths: ['/childId']
        kind: 'Hash'
        version: 2
      }
      indexingPolicy: {
        indexingMode: 'consistent'
        automatic: true
        includedPaths: [
          { path: '/childId/?' }
        ]
        excludedPaths: [
          { path: '/*' }
        ]
      }
    }
    options: {
      autoscaleSettings: {
        maxThroughput: cosmosMaxAutoscaleThroughput
      }
    }
  }
}

// The permissions Fabric mirroring needs for Entra ID (OAuth) connections.
resource cosmosMirroringRole 'Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions@2024-11-15' = {
  parent: cosmosAccount
  name: guid(cosmosAccount.id, 'fabric-mirroring-reader')
  properties: {
    roleName: 'Fabric Mirroring Reader'
    type: 'CustomRole'
    assignableScopes: [
      cosmosAccount.id
    ]
    permissions: [
      {
        dataActions: [
          'Microsoft.DocumentDB/databaseAccounts/readMetadata'
          'Microsoft.DocumentDB/databaseAccounts/readAnalytics'
        ]
      }
    ]
  }
}

// Admins load the documents and can set up mirroring with their own Entra account.
resource cosmosDataContributorForAdmins 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = {
  parent: cosmosAccount
  name: guid(cosmosAccount.id, entraAdminObjectId, cosmosDataContributorRoleId)
  properties: {
    roleDefinitionId: '${cosmosAccount.id}/sqlRoleDefinitions/${cosmosDataContributorRoleId}'
    principalId: entraAdminObjectId
    scope: cosmosAccount.id
  }
}

resource cosmosMirroringReaderForAdmins 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = {
  parent: cosmosAccount
  name: guid(cosmosAccount.id, entraAdminObjectId, 'fabric-mirroring-reader')
  properties: {
    roleDefinitionId: cosmosMirroringRole.id
    principalId: entraAdminObjectId
    scope: cosmosAccount.id
  }
}

// ---------------------------------------------------------------------------
// The Coal Chute and Workshop data: Blob Storage
// ---------------------------------------------------------------------------

resource storageAccount 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: storageAccountName
  location: location
  sku: {
    name: 'Standard_LRS'
  }
  kind: 'StorageV2'
  properties: {
    minimumTlsVersion: 'TLS1_2'
    allowBlobPublicAccess: false
    supportsHttpsTrafficOnly: true
  }
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2023-05-01' = {
  parent: storageAccount
  name: 'default'
}

// Coal supplier spreadsheets, one folder for each country (coal-chute/AU/).
resource coalChuteContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: coalChuteContainerName
  properties: {
    publicAccess: 'None'
  }
}

// WorkshopApiRecords.csv, which the Workshop API serves.
resource workshopDataContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2023-05-01' = {
  parent: blobService
  name: workshopDataContainerName
  properties: {
    publicAccess: 'None'
  }
}

// Admins upload the spreadsheets and the Workshop records.
resource storageContributorForAdmins 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storageAccount.id, entraAdminObjectId, roles.storageBlobDataContributor)
  scope: storageAccount
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: entraAdminObjectId
    principalType: entraAdminPrincipalType
  }
}

// The Workshop API, in the Hotline web app, reads its records.
resource workshopDataReaderForAppIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(workshopDataContainer.id, appIdentity.id, roles.storageBlobDataReader)
  scope: workshopDataContainer
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataReader)
    principalId: appIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// The ingestion pipeline moves the spreadsheets into the bronze Lakehouse: a Copy activity reads
// each file and then deletes it from the container, so the workspace needs write access.
resource coalChuteContributorForFabricWorkspace 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(coalChuteContainer.id, fabricWorkspacePrincipalId, roles.storageBlobDataContributor)
  scope: coalChuteContainer
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.storageBlobDataContributor)
    principalId: fabricWorkspacePrincipalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// North Pole Hotline: Event Hubs
// ---------------------------------------------------------------------------

resource eventHubNamespace 'Microsoft.EventHub/namespaces@2024-01-01' = {
  name: eventHubNamespaceName
  location: location
  sku: {
    name: 'Standard'
    tier: 'Standard'
    capacity: 1
  }
  properties: {
    minimumTlsVersion: '1.2'
    isAutoInflateEnabled: false
    disableLocalAuth: false
  }
}

resource eventHub 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = {
  parent: eventHubNamespace
  name: eventHubName
  properties: {
    messageRetentionInDays: 7
    partitionCount: 2
  }
}

resource fabricConsumerGroup 'Microsoft.EventHub/namespaces/eventhubs/consumergroups@2024-01-01' = {
  parent: eventHub
  name: fabricConsumerGroupName
}

// Listen-only key for the Eventstream source, if it connects with a shared access key.
resource fabricEventHubAuthorizationRule 'Microsoft.EventHub/namespaces/eventhubs/authorizationRules@2024-01-01' = {
  parent: eventHub
  name: fabricEventHubAuthorizationRuleName
  properties: {
    rights: ['Listen']
  }
}

// Admins can send test reports.
resource eventHubSenderForAdmins 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(eventHub.id, entraAdminObjectId, roles.eventHubsDataSender)
  scope: eventHub
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.eventHubsDataSender)
    principalId: entraAdminObjectId
    principalType: entraAdminPrincipalType
  }
}

// The Hotline sender publishes behaviour reports.
resource eventHubSenderForAppIdentity 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(eventHub.id, appIdentity.id, roles.eventHubsDataSender)
  scope: eventHub
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.eventHubsDataSender)
    principalId: appIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Eventstream reads from the Fabric consumer group.
resource eventHubReceiverForFabricWorkspace 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(fabricConsumerGroup.id, fabricWorkspacePrincipalId, roles.eventHubsDataReceiver)
  scope: fabricConsumerGroup
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.eventHubsDataReceiver)
    principalId: fabricWorkspacePrincipalId
    principalType: 'ServicePrincipal'
  }
}

// ---------------------------------------------------------------------------
// North Pole Hotline sender: ASP.NET Core web app on an App Service plan
// ---------------------------------------------------------------------------

// The sender keeps scenario state in memory and runs its timers as hosted services with no
// distributed lock, so the plan runs exactly one instance. A second instance doubles the event rate.
resource appServicePlan 'Microsoft.Web/serverfarms@2024-04-01' = if (deployHotlineApp) {
  name: appServicePlanName
  location: appServiceLocation
  kind: 'linux'
  sku: {
    name: appServicePlanSku
    capacity: 1
  }
  properties: {
    reserved: true
  }
}

resource hotlineApp 'Microsoft.Web/sites@2024-04-01' = if (deployHotlineApp) {
  name: hotlineAppName
  location: appServiceLocation
  // azd deploy finds the web app of the hotline service in azure.yaml by this tag.
  tags: {
    'azd-service-name': 'hotline'
  }
  kind: 'app,linux'
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${appIdentity.id}': {}
    }
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: {
      alwaysOn: true
      linuxFxVersion: 'DOTNETCORE|${hotlineDotnetVersion}.0'
      healthCheckPath: '/healthz'
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      appSettings: [
        {
          name: 'AZURE_CLIENT_ID'
          value: appIdentity.properties.clientId
        }
        {
          name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
          value: applicationInsights.properties.ConnectionString
        }
        {
          name: 'EventHub__FullyQualifiedNamespace'
          value: eventHubNamespaceFqdn
        }
        {
          name: 'EventHub__Name'
          value: eventHub.name
        }
        {
          name: 'Hotline__CountryCode'
          value: hotlineCountryCode
        }
        {
          name: 'Hotline__MinDelayMilliseconds'
          value: string(hotlineMinDelayMilliseconds)
        }
        {
          name: 'Hotline__MaxDelayMilliseconds'
          value: string(hotlineMaxDelayMilliseconds)
        }
        {
          name: 'Hotline__BackgroundEnabled'
          value: string(hotlineBackgroundEnabled)
        }
        // The Workshop API reads WorkshopApiRecords.csv from this container. WorkshopApi__OutageMessage
        // is not set here, because the normal state is no outage. It is set by hand for the Chapter 9
        // outage. This list replaces every app setting, so a deployment also clears it.
        {
          name: 'WorkshopApi__RecordsContainerUri'
          value: '${storageAccount.properties.primaryEndpoints.blob}${workshopDataContainer.name}'
        }
      ]
      // Reads Child and Household to pick reporters, including siblings from the same household.
      connectionStrings: [
        {
          name: 'Registry'
          type: 'SQLAzure'
          connectionString: 'Server=tcp:${sqlServerFqdn},1433;Database=${sqlDatabase.name};Authentication=Active Directory Managed Identity;User Id=${appIdentity.properties.clientId};Encrypt=True;TrustServerCertificate=False;Application Name=NorthPole.Hotline;'
        }
      ]
    }
  }
}

resource hotlineDiagnosticSettings 'Microsoft.Insights/diagnosticSettings@2021-05-01-preview' = if (deployHotlineApp) {
  scope: hotlineApp
  name: 'ds-hotline'
  properties: {
    workspaceId: logAnalyticsWorkspace.id
    logs: [
      {
        categoryGroup: 'allLogs'
        enabled: true
      }
    ]
    metrics: [
      {
        category: 'AllMetrics'
        enabled: true
      }
    ]
  }
}

// ---------------------------------------------------------------------------
// Outputs: the values that the Fabric connections and the SQL grant script need
// ---------------------------------------------------------------------------

output appIdentityName string = appIdentity.name
output appIdentityPrincipalId string = appIdentity.properties.principalId
output appIdentityClientId string = appIdentity.properties.clientId

output sqlServerFqdn string = sqlServerFqdn
output sqlDatabaseName string = sqlDatabase.name

output cosmosAccountName string = cosmosAccount.name
output cosmosAccountEndpoint string = cosmosAccount.properties.documentEndpoint
output cosmosDatabaseName string = cosmosDatabase.name
output cosmosContainerName string = cosmosContainer.name

output storageBlobEndpoint string = storageAccount.properties.primaryEndpoints.blob
output coalChuteContainerName string = coalChuteContainer.name
output workshopDataContainerName string = workshopDataContainer.name

output eventHubNamespaceFqdn string = eventHubNamespaceFqdn
output eventHubName string = eventHub.name
output fabricConsumerGroupName string = fabricConsumerGroup.name
output fabricEventHubAuthorizationRuleName string = fabricEventHubAuthorizationRule.name

output hotlineAppName string = deployHotlineApp ? hotlineApp.name : ''
output hotlineDefaultHostName string = deployHotlineApp ? hotlineApp!.properties.defaultHostName : ''
// The Workshop API is an endpoint in the Hotline web app.
output workshopApiBaseUrl string = deployHotlineApp ? 'https://${hotlineApp!.properties.defaultHostName}/api' : ''
