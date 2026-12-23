// Copy to infra/main.bicepparam (git-ignored) and fill in. The secrets come from environment variables,
// so they are in no file and no command line.
using './main.bicep'

param appServicePlanId = '/subscriptions/<subscription>/resourceGroups/<group>/providers/Microsoft.Web/serverfarms/<plan>'

param jiraSite = 'https://<name>.atlassian.net'
param jiraEmail = '<the read-only service account>'
param jiraProjects = ['PROJ', 'OPS']

// Your own object ID, to upload the pages: az ad signed-in-user show --query id -o tsv
param uploaderObjectId = ''

param token = readEnvironmentVariable('FLOOR_TOKEN')
param jiraToken = readEnvironmentVariable('JIRA_TOKEN', '')
param doorbellKey = readEnvironmentVariable('DOORBELL_KEY', '')
