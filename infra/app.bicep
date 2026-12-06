param location string

@description('Static Web Apps is offered in fewer regions than the other resources.')
param clientLocation string

@description('Region of the SQL server and database; not every region accepts new SQL servers.')
param sqlLocation string

@description('Full image name of the API. Leave empty until the first image is in the registry.')
param apiImage string

@description('GitHub repository whose main branch may deploy the client, as GitHub puts it in the OIDC subject: owner@ownerId/name@repoId.')
param githubRepo string

@description('Object ID of the Entra user who administers the SQL server.')
param sqlAdminObjectId string

@description('Display name of that admin, usually the UPN.')
param sqlAdminLogin string

var databaseName = 'pryvit'
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'
var contributorRoleId = 'b24988ac-6180-42a0-ab88-20f7382dd24c'

resource registry 'Microsoft.ContainerRegistry/registries@2025-11-01' = {
  name: 'pryvit${uniqueString(resourceGroup().id)}'
  location: location
  sku: {
    name: 'Basic'
  }
  properties: {
    adminUserEnabled: false
  }
}

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-pryvit-api'
  location: location
}

resource acrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, apiIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
  }
}

resource logs 'Microsoft.OperationalInsights/workspaces@2025-02-01' = {
  name: 'log-pryvit'
  location: location
  properties: {
    retentionInDays: 30
    sku: {
      name: 'PerGB2018'
    }
  }
}

resource environment 'Microsoft.App/managedEnvironments@2025-01-01' = {
  name: 'cae-pryvit'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// Entra-only: no SQL logins or passwords; the API connects as its managed identity.
resource sqlServer 'Microsoft.Sql/servers@2025-01-01' = {
  // The region is in the name: a failed create in another region keeps the old name reserved.
  name: 'sql-pryvit-${uniqueString(resourceGroup().id, sqlLocation)}'
  location: sqlLocation
  properties: {
    minimalTlsVersion: '1.2'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      principalType: 'User'
      login: sqlAdminLogin
      sid: sqlAdminObjectId
      tenantId: tenant().tenantId
    }
  }
}

// Container Apps on the consumption plan have no fixed outbound IP; this rule admits all Azure IPs, not just ours.
resource allowAzure 'Microsoft.Sql/servers/firewallRules@2025-01-01' = {
  parent: sqlServer
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// The free offer: serverless, pauses when the monthly free amount is used up instead of billing.
resource database 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: sqlServer
  name: databaseName
  location: sqlLocation
  sku: {
    name: 'GP_S_Gen5_2'
    tier: 'GeneralPurpose'
  }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'
  }
}

resource api 'Microsoft.App/containerApps@2025-01-01' = if (!empty(apiImage)) {
  name: 'ca-pryvit-api'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${apiIdentity.id}': {}
    }
  }
  properties: {
    environmentId: environment.id
    configuration: {
      ingress: {
        external: true
        targetPort: 8080
      }
      registries: [
        {
          server: registry.properties.loginServer
          identity: apiIdentity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: apiImage
          env: [
            {
              name: 'ConnectionStrings__Pryvit'
              value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};Authentication=Active Directory Managed Identity;User Id=${apiIdentity.properties.clientId};Encrypt=True'
            }
          ]
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
        }
      ]
      scale: {
        minReplicas: 0
        maxReplicas: 1
      }
    }
  }
  dependsOn: [acrPull]
}

resource client 'Microsoft.Web/staticSites@2024-11-01' = {
  name: 'stapp-pryvit'
  location: clientLocation
  sku: {
    name: 'Free'
    tier: 'Free'
  }
  properties: {}
}

resource githubIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-pryvit-github'
  location: location
}

resource githubMain 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: githubIdentity
  name: 'github-main'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: 'repo:${githubRepo}:ref:refs/heads/main'
    audiences: ['api://AzureADTokenExchange']
  }
}

// Lets the GitHub workflow read the deployment token.
resource clientDeployer 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(client.id, githubIdentity.id, contributorRoleId)
  scope: client
  properties: {
    principalId: githubIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributorRoleId)
  }
}

output registryName string = registry.name
output registryServer string = registry.properties.loginServer
output apiHost string = api.?properties.configuration.ingress.fqdn ?? ''
output sqlServerHost string = sqlServer.properties.fullyQualifiedDomainName
output clientName string = client.name
output clientHost string = client.properties.defaultHostname
output githubClientId string = githubIdentity.properties.clientId
