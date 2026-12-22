using './main.bicep'

// Fill in every value before you deploy. A placeholder left in place fails the deployment.
// Five names become part of a public host name, so they must be unique across Azure: the SQL
// server, the Cosmos DB account, the storage account, the Event Hubs namespace and the web app.
// A short suffix of your own, such as your initials and a number, keeps them unique. The naming
// rules of each resource type:
// https://learn.microsoft.com/azure/azure-resource-manager/management/resource-name-rules

// The region of your Fabric capacity, so that Fabric reads the sources in the same region.
param location = '<location>'
// The Entra admin, who loads the data and runs the scripts: a user (your own account) or, when
// more than one person runs the sources, a security group. For a user: the user principal name,
// the object ID and 'User'. For a group: the display name, the object ID and 'Group'.
param entraAdminLogin = '<entraAdminLogin>'
param entraAdminObjectId = '<entraAdminObjectId>'
param entraAdminPrincipalType = '<entraAdminPrincipalType>'
// The object ID of the service principal of the Fabric workspace identity, under Enterprise
// applications in Microsoft Entra ID. Not its application (client) ID.
param fabricWorkspacePrincipalId = '<fabricWorkspacePrincipalId>'
// Unique in the resource group.
param userAssignedIdentityName = '<userAssignedIdentityName>'

// Unique in the resource group.
param logAnalyticsWorkspaceName = '<logAnalyticsWorkspaceName>'
param applicationInsightsName = '<applicationInsightsName>'

// Unique across Azure. 1-63 lowercase letters, numbers and hyphens, not starting or ending with
// a hyphen.
param sqlServerName = '<sqlServerName>'
param sqlDatabaseName = 'northpole'
param sqlDatabaseMaxVCores = 2
// The public IP address of each machine that runs the loader or connects to SQL, or [] for none.
param sqlClientIpAddresses = ['<sqlClientIpAddresses>']

// Unique across Azure. 3-44 lowercase letters, numbers and hyphens.
param cosmosAccountName = '<cosmosAccountName>'
param cosmosMaxAutoscaleThroughput = 4000

// Unique across Azure. 3-24 lowercase letters and numbers, with no hyphens.
param storageAccountName = '<storageAccountName>'

// Unique across Azure. 6-50 letters, numbers and hyphens, starting with a letter and ending with
// a letter or number.
param eventHubNamespaceName = '<eventHubNamespaceName>'
param eventHubName = 'behaviour-reports'
param fabricConsumerGroupName = 'MicrosoftFabric'

param deployHotlineApp = true
// The region of the App Service plan and the web app. Use the region of location, unless your
// subscription has no App Service quota there.
param appServiceLocation = '<appServiceLocation>'
// Unique in the resource group.
param appServicePlanName = '<appServicePlanName>'
param appServicePlanSku = 'B1'
// Unique across Azure: it becomes the host name <hotlineAppName>.azurewebsites.net. 2-60
// letters, numbers and hyphens, not starting or ending with a hyphen.
param hotlineAppName = '<hotlineAppName>'
