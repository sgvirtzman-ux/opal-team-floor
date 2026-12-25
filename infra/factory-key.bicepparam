// The parameters for factory-key.bicep. infra/deploy.py key sets these environment variables and runs it,
// so the key is in no file and on no command line. Nothing here needs editing.
using './factory-key.bicep'

param vaultName = readEnvironmentVariable('FACTORY_KEY_VAULT')
param factory = readEnvironmentVariable('FACTORY_KEY_FACTORY')
param secretName = readEnvironmentVariable('FACTORY_KEY_SECRET')
param key = readEnvironmentVariable('FACTORY_KEY')
param enabled = bool(readEnvironmentVariable('FACTORY_KEY_ENABLED', 'true'))
