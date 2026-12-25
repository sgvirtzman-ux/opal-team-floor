// Everything main.bicep creates, in the plan's region.

param location string
param linux bool
param planId string
param baseName string
@secure()
param token string
param jiraSite string
param jiraEmail string
param jiraProjects string[]
param jiraStageField string
@secure()
param jiraToken string
@secure()
param doorbellKey string
param uploaderObjectId string
param uploaderType string
param tags object

var suffix = uniqueString(resourceGroup().id, baseName)
var compactName = toLower(replace(replace(baseName, '-', ''), '_', ''))
var readerName = '${baseName}-reader-${suffix}'

var roles = {
  blobDataContributor: 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
  keyVaultSecretsUser: '4633458b-17de-408a-b874-0445c86b69e6'
}

// ---- Storage: the pages and the snapshot ------------------------------------

resource storage 'Microsoft.Storage/storageAccounts@2024-01-01' = {
  name: take('${compactName}${suffix}', 24)
  location: location
  tags: tags
  sku: { name: 'Standard_LRS' }
  kind: 'StorageV2'
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    // No keys and no SAS: only Entra ID can write. The website endpoint serves files all the same.
    allowSharedKeyAccess: false
    allowBlobPublicAccess: false
    defaultToOAuthAuthentication: true
  }
}

resource blobs 'Microsoft.Storage/storageAccounts/blobServices@2024-01-01' = {
  parent: storage
  name: 'default'
  properties: {
    // Off, so a file under an old secret path is gone once it's deleted.
    deleteRetentionPolicy: { enabled: false }
    isVersioningEnabled: false
  }
}

// Private: the website endpoint serves a file to whoever knows its path, and nobody can list the paths.
resource web 'Microsoft.Storage/storageAccounts/blobServices/containers@2024-01-01' = {
  parent: blobs
  name: '$web'
  properties: { publicAccess: 'None' }
}

// ---- Key Vault: the Jira token, the doorbell key and, later, each factory's key --

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: take('${compactName}-${suffix}', 24)
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'standard' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7
  }
}

resource jiraTokenSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = if (!empty(jiraToken)) {
  parent: vault
  name: 'jira-token'
  properties: { value: jiraToken }
}

resource doorbellKeySecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = if (!empty(doorbellKey)) {
  parent: vault
  name: 'doorbell-key'
  properties: { value: doorbellKey }
}

// The same two, whether this deployment set them or an earlier one did.
resource jiraTokenRef 'Microsoft.KeyVault/vaults/secrets@2023-07-01' existing = {
  parent: vault
  name: 'jira-token'
}

resource doorbellKeyRef 'Microsoft.KeyVault/vaults/secrets@2023-07-01' existing = {
  parent: vault
  name: 'doorbell-key'
}

// ---- Logs -------------------------------------------------------------------------

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${baseName}-logs-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    // A lid on the bill: about 5 GB a month at most, which is what comes free.
    workspaceCapping: { dailyQuotaGb: json('0.16') }
  }
}

resource insights 'Microsoft.Insights/components@2020-02-02' = {
  name: '${baseName}-insights-${suffix}'
  location: location
  tags: tags
  kind: 'web'
  properties: {
    Application_Type: 'web'
    WorkspaceResourceId: logs.id
  }
}

// ---- The reader, on the plan that is already there ----------------------------------

resource reader 'Microsoft.Web/sites@2024-11-01' = {
  name: readerName
  location: location
  tags: tags
  kind: linux ? 'app,linux' : 'app'
  identity: { type: 'SystemAssigned' }
  properties: {
    serverFarmId: planId
    reserved: linux
    httpsOnly: true
    clientAffinityEnabled: false
    siteConfig: union(
      {
        // The minute tick runs in the process, so the process has to stay up.
        alwaysOn: true
        // One instance: honored only when the plan has per-app scaling on (infra/README.md).
        numberOfWorkers: 1
        healthCheckPath: '/health'
        http20Enabled: true
        minTlsVersion: '1.2'
        ftpsState: 'Disabled'
      },
      linux ? { linuxFxVersion: 'DOTNETCORE|10.0' } : { netFrameworkVersion: 'v10.0', use32BitWorkerProcess: false }
    )
  }
}

// No publishing passwords: code is deployed with an Entra ID sign-in.
resource noScmPassword 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-11-01' = {
  parent: reader
  name: 'scm'
  properties: { allow: false }
}

resource noFtpPassword 'Microsoft.Web/sites/basicPublishingCredentialsPolicies@2024-11-01' = {
  parent: reader
  name: 'ftp'
  properties: { allow: false }
}

// Written after the secrets and the roles below, so the Key Vault references have a chance to resolve the first time.
resource readerSettings 'Microsoft.Web/sites/config@2024-11-01' = {
  parent: reader
  name: 'appsettings'
  properties: {
    WEBSITE_RUN_FROM_PACKAGE: '1'
    APPLICATIONINSIGHTS_CONNECTION_STRING: insights.properties.ConnectionString
    Jira__Site: jiraSite
    Jira__Email: jiraEmail
    Jira__Projects: join(jiraProjects, ',')
    Jira__StageField: jiraStageField
    Jira__Token: '@Microsoft.KeyVault(VaultName=${vault.name};SecretName=${jiraTokenRef.name})'
    Doorbell__Key: '@Microsoft.KeyVault(VaultName=${vault.name};SecretName=${doorbellKeyRef.name})'
    // Not a secret, and not a reference: the reader reads each factory's heartbeat key from the vault itself.
    Factories__KeyVaultUrl: vault.properties.vaultUri
    Blob__AccountUrl: 'https://${storage.name}.blob.${environment().suffixes.storage}'
    Blob__Container: web.name
    Blob__Prefix: token
  }
  dependsOn: [jiraTokenSecret, doorbellKeySecret, readerReadsVault, readerWritesWeb]
}

// ---- Who may do what -------------------------------------------------------------------

resource readerWritesWeb 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: web
  name: guid(web.id, reader.id, roles.blobDataContributor)
  properties: {
    principalId: reader.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.blobDataContributor)
  }
}

// Secrets User is read-only, and on the whole vault: besides the two secrets above, the reader reads one
// secret per factory, its heartbeat key (#6), and those are made later, by infra/deploy.py key. The vault
// holds nothing that isn't the reader's.
resource readerReadsVault 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: vault
  name: guid(vault.id, reader.id, roles.keyVaultSecretsUser)
  properties: {
    principalId: reader.identity.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.keyVaultSecretsUser)
  }
}

resource uploaderWritesWeb 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(uploaderObjectId)) {
  scope: web
  name: guid(web.id, uploaderObjectId, roles.blobDataContributor)
  properties: {
    principalId: uploaderObjectId
    principalType: uploaderType
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', roles.blobDataContributor)
  }
}

output storageAccount string = storage.name
output siteUrl string = storage.properties.primaryEndpoints.web
output readerApp string = reader.name
output doorbellUrl string = 'https://${reader.properties.defaultHostName}/doorbell'
output heartbeatUrl string = 'https://${reader.properties.defaultHostName}/heartbeat'
output keyVault string = vault.name
