// One factory's heartbeat key (#6), as a Key Vault secret of its own, so that it can be revoked alone.
// infra/deploy.py key runs this; nothing else should need to. A revoked key is a disabled secret: the
// reader skips those. Writing the secret again issues a new key, and the old one stops working.

targetScope = 'resourceGroup'

@description('The vault main.bicep created: its keyVault output.')
param vaultName string

@description('The factory\'s name, as its jobs and heartbeats give it.')
@minLength(1)
@maxLength(40)
param factory string

@description('The secret\'s name: factory-key-<the name in hex>, which is where the reader looks. deploy.py works it out.')
@minLength(14)
@maxLength(127)
param secretName string

@description('The key. At least 16 characters.')
@secure()
@minLength(16)
param key string

@description('False revokes the key.')
param enabled bool = true

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: vaultName
}

resource factoryKey 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: secretName
  tags: { factory: factory }
  properties: {
    value: key
    contentType: 'team floor heartbeat key'
    attributes: { enabled: enabled }
  }
}
