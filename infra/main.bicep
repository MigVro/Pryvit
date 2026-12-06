targetScope = 'subscription'

@description('Monthly budget in the billing currency of the subscription.')
param budgetAmount int = 10

@description('First day of the month the budget starts, as YYYY-MM-DD.')
param budgetStartDate string = '2026-11-01'

// Passed at deploy time so the address stays out of this public repo.
@description('Email address that receives the budget alerts.')
param alertEmail string

param location string = 'germanywestcentral'
// West Europe rejected the subscription; the edge serves the files, so the region only holds metadata.
param clientLocation string = 'eastus2'
// Germany West Central refused new SQL servers (RegionDoesNotAllowProvisioning).
param sqlLocation string = 'swedencentral'
param resourceGroupName string = 'rg-pryvit'

@description('Full image name of the API. Leave empty until the first image is in the registry.')
param apiImage string = ''

@description('Full image name of the worker. Leave empty until its SQL user exists.')
param workerImage string = ''

param githubRepo string = 'MigVro@187547748/Pryvit@1447254846'

// Passed at deploy time, like alertEmail: the UPN contains a personal address.
@description('Object ID of the Entra user who administers the SQL server.')
param sqlAdminObjectId string
@description('Display name of that admin, usually the UPN.')
param sqlAdminLogin string

resource appGroup 'Microsoft.Resources/resourceGroups@2023-07-01' = {
  name: resourceGroupName
  location: location
}

module app 'app.bicep' = {
  name: 'pryvit-app'
  scope: appGroup
  params: {
    location: location
    clientLocation: clientLocation
    sqlLocation: sqlLocation
    apiImage: apiImage
    workerImage: workerImage
    githubRepo: githubRepo
    sqlAdminObjectId: sqlAdminObjectId
    sqlAdminLogin: sqlAdminLogin
  }
}

output registryName string = app.outputs.registryName
output registryServer string = app.outputs.registryServer
output apiHost string = app.outputs.apiHost
output sqlServerHost string = app.outputs.sqlServerHost
output clientName string = app.outputs.clientName
output clientHost string = app.outputs.clientHost
output githubClientId string = app.outputs.githubClientId

resource budget 'Microsoft.Consumption/budgets@2026-06-01' = {
  name: 'pryvit-monthly'
  properties: {
    category: 'Cost'
    amount: budgetAmount
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: budgetStartDate
    }
    notifications: {
      actual50: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 50
        thresholdType: 'Actual'
        contactEmails: [alertEmail]
      }
      actual100: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Actual'
        contactEmails: [alertEmail]
        contactGroups: [app.outputs.budgetActionGroupId]
      }
      forecast100: {
        enabled: true
        operator: 'GreaterThan'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [alertEmail]
      }
    }
  }
}
