// Test values for test_targets.py. The names are made up, so the test does not depend on the values in
// infra/main.bicepparam.
using '../../../infra/main.bicep'

param entraAdminLogin = 'test-admins'
param entraAdminObjectId = '00000000-0000-0000-0000-000000000001'
param fabricWorkspacePrincipalId = '00000000-0000-0000-0000-000000000002'
param userAssignedIdentityName = 'uai-test'

param logAnalyticsWorkspaceName = 'log-test'
param applicationInsightsName = 'appi-test'

param sqlServerName = 'sqltest'
param sqlDatabaseName = 'testdb'

param cosmosAccountName = 'cosmos-test'

param storageAccountName = 'sttest'

param eventHubNamespaceName = 'evhns-test'

param appServicePlanName = 'asp-test'
param hotlineAppName = 'app-test-hotline'
