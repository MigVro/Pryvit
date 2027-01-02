param location string

@description('Static Web Apps is offered in fewer regions than the other resources.')
param clientLocation string

@description('Region of the SQL server and database; not every region accepts new SQL servers.')
param sqlLocation string

@description('Full image name of the API. Leave empty until the first image is in the registry.')
param apiImage string

@description('Full image name of the worker. Leave empty until its SQL user exists.')
param workerImage string

@description('GitHub repository whose main branch may deploy the client, as GitHub puts it in the OIDC subject: owner@ownerId/name@repoId.')
param githubRepo string

@description('Object ID of the Entra user who administers the SQL server.')
param sqlAdminObjectId string

@description('Display name of that admin, usually the UPN.')
param sqlAdminLogin string

var databaseName = 'pryvit'
var acrPullRoleId = '7f951dda-4ed3-4680-a7ca-43fe172d538d'
var contributorRoleId = 'b24988ac-6180-42a0-ab88-20f7382dd24c'
var queueSenderRoleId = 'c6a89b2d-59bc-44d0-9896-0f6e12d7b80a'
var queueContributorRoleId = '974c5e8b-45b9-4653-ba55-5f855dd0fb88'
var blobContributorRoleId = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
var cognitiveUserRoleId = 'a97b65f3-24c7-4388-baec-2e87135dc908'
var speechUserRoleId = 'f2dc8367-1007-4938-bd23-fe263f013447'
var metricsPublisherRoleId = '3913510d-42f4-4e42-8a64-420c390055eb'
var openAiUserRoleId = '5e0bd9bd-7b93-4f28-af87-19fc36ad61bd'
// Writes the example sentences.
var sentenceModel = 'gpt-6-luna'
var sentenceModelVersion = '2026-09-22'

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

// Entra-only: shared keys are off, so the apps and the KEDA scaler use their managed identities.
resource storage 'Microsoft.Storage/storageAccounts@2025-01-01' = {
  name: 'stpryvit${uniqueString(resourceGroup().id)}'
  location: location
  kind: 'StorageV2'
  sku: {
    name: 'Standard_LRS'
  }
  properties: {
    allowSharedKeyAccess: false
    allowBlobPublicAccess: false
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
  }
}

resource queueService 'Microsoft.Storage/storageAccounts/queueServices@2025-01-01' = {
  parent: storage
  name: 'default'
}

resource wordsQueue 'Microsoft.Storage/storageAccounts/queueServices/queues@2025-01-01' = {
  parent: queueService
  name: 'words'
}

resource poisonQueue 'Microsoft.Storage/storageAccounts/queueServices/queues@2025-01-01' = {
  parent: queueService
  name: 'words-poison'
}

resource blobService 'Microsoft.Storage/storageAccounts/blobServices@2025-01-01' = {
  parent: storage
  name: 'default'
}

resource audioContainer 'Microsoft.Storage/storageAccounts/blobServices/containers@2025-01-01' = {
  parent: blobService
  name: 'audio'
}

// Free tiers; keys disabled, Entra needs the custom subdomain endpoint.
resource translator 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: 'pryvit-translator-${uniqueString(resourceGroup().id)}'
  location: location
  kind: 'TextTranslation'
  sku: {
    name: 'F0'
  }
  properties: {
    customSubDomainName: 'pryvit-translator-${uniqueString(resourceGroup().id)}'
    disableLocalAuth: true
  }
}

resource speech 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: 'pryvit-speech-${uniqueString(resourceGroup().id)}'
  location: location
  kind: 'SpeechServices'
  sku: {
    name: 'F0'
  }
  properties: {
    customSubDomainName: 'pryvit-speech-${uniqueString(resourceGroup().id)}'
    disableLocalAuth: true
  }
}

// No free tier: billed per token. The low capacity (thousands of tokens a minute) caps how fast money can go.
resource openAi 'Microsoft.CognitiveServices/accounts@2025-06-01' = {
  name: 'pryvit-openai-${uniqueString(resourceGroup().id)}'
  location: location
  kind: 'OpenAI'
  sku: {
    name: 'S0'
  }
  properties: {
    customSubDomainName: 'pryvit-openai-${uniqueString(resourceGroup().id)}'
    disableLocalAuth: true
  }
}

resource openAiModel 'Microsoft.CognitiveServices/accounts/deployments@2025-06-01' = {
  parent: openAi
  name: sentenceModel
  sku: {
    name: 'GlobalStandard'
    capacity: 10
  }
  properties: {
    model: {
      format: 'OpenAI'
      name: sentenceModel
      version: sentenceModelVersion
    }
  }
}

// Lets the admin try prompts from their own machine.
resource adminOpenAi 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(openAi.id, sqlAdminObjectId, openAiUserRoleId)
  scope: openAi
  properties: {
    principalId: sqlAdminObjectId
    principalType: 'User'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', openAiUserRoleId)
  }
}

resource apiQueueSender 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, apiIdentity.id, queueSenderRoleId)
  scope: storage
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', queueSenderRoleId)
  }
}

resource apiBlobs 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, apiIdentity.id, blobContributorRoleId)
  scope: storage
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobContributorRoleId)
  }
}

resource workerIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-pryvit-worker'
  location: location
}

resource workerAcrPull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, workerIdentity.id, acrPullRoleId)
  scope: registry
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPullRoleId)
  }
}

// Contributor, not Message Processor: the worker also sends to words-poison and creates the queues if missing.
resource workerQueues 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, workerIdentity.id, queueContributorRoleId)
  scope: storage
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', queueContributorRoleId)
  }
}

resource workerBlobs 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(storage.id, workerIdentity.id, blobContributorRoleId)
  scope: storage
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobContributorRoleId)
  }
}

resource workerTranslator 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(translator.id, workerIdentity.id, cognitiveUserRoleId)
  scope: translator
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveUserRoleId)
  }
}

// The drill sentences are translated when a card is answered.
resource apiTranslator 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(translator.id, apiIdentity.id, cognitiveUserRoleId)
  scope: translator
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', cognitiveUserRoleId)
  }
}

resource workerOpenAi 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(openAi.id, workerIdentity.id, openAiUserRoleId)
  scope: openAi
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', openAiUserRoleId)
  }
}

// The case drills' sentences are spoken on first play.
resource apiSpeech 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(speech.id, apiIdentity.id, speechUserRoleId)
  scope: speech
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', speechUserRoleId)
  }
}

resource workerSpeech 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(speech.id, workerIdentity.id, speechUserRoleId)
  scope: speech
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', speechUserRoleId)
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
    // Ingestion stops for the rest of the day at the cap; about 3 GB a month at most.
    workspaceCapping: {
      dailyQuotaGb: json('0.1')
    }
  }
}

// Stored in the workspace above, so telemetry counts against its daily cap.
// Entra-only: the connection string names the endpoint, but cannot send without the role below.
resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: 'appi-pryvit'
  location: location
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
    DisableLocalAuth: true
  }
}

resource apiTelemetry 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(insights.id, apiIdentity.id, metricsPublisherRoleId)
  scope: insights
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', metricsPublisherRoleId)
  }
}

resource workerTelemetry 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(insights.id, workerIdentity.id, metricsPublisherRoleId)
  scope: insights
  properties: {
    principalId: workerIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', metricsPublisherRoleId)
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
              value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};Authentication=Active Directory Managed Identity;User Id=${apiIdentity.properties.clientId};Encrypt=True;Connect Timeout=60'
            }
            // DefaultAzureCredential picks the managed identity named here.
            {
              name: 'AZURE_CLIENT_ID'
              value: apiIdentity.properties.clientId
            }
            {
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              value: insights.properties.ConnectionString
            }
            {
              name: 'Storage__Queues__serviceUri'
              value: storage.properties.primaryEndpoints.queue
            }
            {
              name: 'Storage__Blobs__serviceUri'
              value: storage.properties.primaryEndpoints.blob
            }
            {
              name: 'Speech__Region'
              value: speech.location
            }
            {
              name: 'Speech__ResourceId'
              value: speech.id
            }
            {
              name: 'Translator__Endpoint'
              value: translator.properties.endpoints.TextTranslation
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
  dependsOn: [acrPull, apiTelemetry, apiSpeech, apiTranslator]
}

// No ingress: it only reads the queue. KEDA starts a replica when words has messages and stops it when idle.
resource worker 'Microsoft.App/containerApps@2025-01-01' = if (!empty(workerImage)) {
  name: 'ca-pryvit-worker'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${workerIdentity.id}': {}
    }
  }
  properties: {
    environmentId: environment.id
    configuration: {
      registries: [
        {
          server: registry.properties.loginServer
          identity: workerIdentity.id
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'worker'
          image: workerImage
          env: [
            {
              name: 'ConnectionStrings__Pryvit'
              value: 'Server=tcp:${sqlServer.properties.fullyQualifiedDomainName},1433;Database=${databaseName};Authentication=Active Directory Managed Identity;User Id=${workerIdentity.properties.clientId};Encrypt=True;Connect Timeout=60'
            }
            {
              name: 'AZURE_CLIENT_ID'
              value: workerIdentity.properties.clientId
            }
            {
              name: 'APPLICATIONINSIGHTS_CONNECTION_STRING'
              value: insights.properties.ConnectionString
            }
            {
              name: 'Storage__Queues__serviceUri'
              value: storage.properties.primaryEndpoints.queue
            }
            {
              name: 'Storage__Blobs__serviceUri'
              value: storage.properties.primaryEndpoints.blob
            }
            // Names the worker in Application Insights; the API gets its name from Container Apps.
            {
              name: 'OTEL_SERVICE_NAME'
              value: 'ca-pryvit-worker'
            }
            {
              name: 'Translator__Endpoint'
              value: translator.properties.endpoints.TextTranslation
            }
            {
              name: 'OpenAi__Endpoint'
              value: openAi.properties.endpoint
            }
            {
              name: 'OpenAi__SentenceModel'
              value: openAiModel.name
            }
            {
              name: 'Speech__Region'
              value: speech.location
            }
            {
              name: 'Speech__ResourceId'
              value: speech.id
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
        rules: [
          {
            name: 'words-queue'
            custom: {
              type: 'azure-queue'
              metadata: {
                accountName: storage.name
                queueName: 'words'
                queueLength: '1'
              }
              identity: workerIdentity.id
            }
          }
        ]
      }
    }
  }
  dependsOn: [workerAcrPull, workerQueues, workerTelemetry]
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

// Stops the API and the worker when the budget's actual-cost alert fires; restart by hand with the containerApps/start action.
resource budgetStopper 'Microsoft.Logic/workflows@2019-05-01' = {
  name: 'logic-pryvit-budget-stop'
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    definition: {
      '$schema': 'https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#'
      contentVersion: '1.0.0.0'
      triggers: {
        manual: {
          type: 'Request'
          kind: 'Http'
        }
      }
      actions: {
        stopApi: {
          type: 'Http'
          runAfter: {}
          inputs: {
            method: 'POST'
            uri: '${az.environment().resourceManager}${substring(resourceId('Microsoft.App/containerApps', 'ca-pryvit-api'), 1)}/stop?api-version=2025-01-01'
            authentication: {
              type: 'ManagedServiceIdentity'
              audience: az.environment().resourceManager
            }
          }
        }
        stopWorker: {
          type: 'Http'
          runAfter: {}
          inputs: {
            method: 'POST'
            uri: '${az.environment().resourceManager}${substring(resourceId('Microsoft.App/containerApps', 'ca-pryvit-worker'), 1)}/stop?api-version=2025-01-01'
            authentication: {
              type: 'ManagedServiceIdentity'
              audience: az.environment().resourceManager
            }
          }
        }
      }
    }
  }
}

resource budgetStopperOnApi 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(apiImage)) {
  name: guid(resourceId('Microsoft.App/containerApps', 'ca-pryvit-api'), budgetStopper.id, contributorRoleId)
  scope: api
  properties: {
    principalId: budgetStopper.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributorRoleId)
  }
}

resource budgetStopperOnWorker 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(workerImage)) {
  name: guid(resourceId('Microsoft.App/containerApps', 'ca-pryvit-worker'), budgetStopper.id, contributorRoleId)
  scope: worker
  properties: {
    principalId: budgetStopper.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', contributorRoleId)
  }
}

resource budgetActions 'Microsoft.Insights/actionGroups@2024-10-01-preview' = {
  name: 'ag-pryvit-budget'
  location: 'global'
  properties: {
    enabled: true
    groupShortName: 'pryvitbudget'
    logicAppReceivers: [
      {
        name: 'stop-api'
        resourceId: budgetStopper.id
        callbackUrl: listCallbackUrl('${budgetStopper.id}/triggers/manual', '2019-05-01').value
        useCommonAlertSchema: true
      }
    ]
  }
}

output openAiEndpoint string = openAi.properties.endpoint
output registryName string = registry.name
output registryServer string = registry.properties.loginServer
output apiHost string = api.?properties.configuration.ingress.fqdn ?? ''
output sqlServerHost string = sqlServer.properties.fullyQualifiedDomainName
output clientName string = client.name
output clientHost string = client.properties.defaultHostname
output githubClientId string = githubIdentity.properties.clientId
output budgetActionGroupId string = budgetActions.id
