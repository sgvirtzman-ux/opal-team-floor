// The team floor's infrastructure (#4): storage for the pages and the snapshot, the reader's App Service
// app on a plan you already have, Key Vault and Application Insights. It creates no plan.
//
// infra/README.md has the commands. Two things aren't here because a template can't do them: turning on
// static website hosting (a storage data-plane setting) and uploading files. infra/deploy.py does both.

targetScope = 'resourceGroup'

@description('The resource ID of the existing App Service plan the reader runs on. Same subscription as this deployment; Basic tier or higher.')
param appServicePlanId string

@description('A short name the resources are named after.')
@minLength(3)
@maxLength(12)
param baseName string = 'teamfloor'

@description('The secret path the floor lives under. Whoever has it can see the floor. Letters and digits only; infra/README.md has a one-liner that makes one.')
@secure()
@minLength(24)
@maxLength(64)
param token string

@description('The Jira site: https://<name>.atlassian.net, no path.')
param jiraSite string

@description('The email of the read-only Jira service account.')
param jiraEmail string

@description('The Jira projects the factories work in, like PROJ and OPS.')
@minLength(1)
param jiraProjects string[]

@description('The stage field: its name, or cf[<id>].')
param jiraStageField string = 'Factory stage'

@description('The service account\'s API token. Needed the first time; leave it empty later to keep the one in Key Vault.')
@secure()
param jiraToken string = ''

@description('The key Jira Automation sends in x-api-key, at least 16 characters. Needed the first time; leave it empty later to keep the one in Key Vault.')
@secure()
param doorbellKey string = ''

@description('The object ID of whoever uploads the pages: a person, a group or a pipeline\'s service principal. Empty to give nobody upload rights here.')
param uploaderObjectId string = ''

@allowed(['User', 'Group', 'ServicePrincipal'])
param uploaderType string = 'User'

@description('Tags for every resource.')
param tags object = {}

var planParts = split(appServicePlanId, '/')

resource plan 'Microsoft.Web/serverfarms@2024-11-01' existing = {
  name: planParts[8]
  scope: resourceGroup(planParts[2], planParts[4])
}

// A module, so that the plan's own region and OS can decide the app's: an app has to be in its plan's
// region, and a resource's location can't be looked up in the template that declares it.
module resources 'resources.bicep' = {
  name: '${baseName}-resources'
  params: {
    location: plan.location
    linux: plan.properties.?reserved ?? false
    planId: appServicePlanId
    baseName: baseName
    token: token
    jiraSite: jiraSite
    jiraEmail: jiraEmail
    jiraProjects: jiraProjects
    jiraStageField: jiraStageField
    jiraToken: jiraToken
    doorbellKey: doorbellKey
    uploaderObjectId: uploaderObjectId
    uploaderType: uploaderType
    tags: tags
  }
}

@description('The storage account the pages and the snapshot are in.')
output storageAccount string = resources.outputs.storageAccount

@description('The static website\'s address. The floor is at <this><token>/floor.html.')
output siteUrl string = resources.outputs.siteUrl

@description('The reader\'s app.')
output readerApp string = resources.outputs.readerApp

@description('Where Jira Automation rings.')
output doorbellUrl string = resources.outputs.doorbellUrl

@description('Where a factory sends its heartbeat, with its own key. infra/deploy.py key issues one.')
output heartbeatUrl string = resources.outputs.heartbeatUrl

@description('The Key Vault holding the Jira token, the doorbell key and each factory\'s heartbeat key.')
output keyVault string = resources.outputs.keyVault

@description('The plan\'s OS, as this deployment read it.')
output planOs string = (plan.properties.?reserved ?? false) ? 'Linux' : 'Windows'

@description('How many instances the plan runs. The reader is meant to be one: see infra/README.md if this is more.')
output planInstances int = plan.?sku.?capacity ?? 1
