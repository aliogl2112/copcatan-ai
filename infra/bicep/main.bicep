// çöpçatan.ai Azure altyapısı (F8, ADR-046). Kaynak grubu kapsamı; AB bölgesi.
// API sürümleri: Microsoft Learn Bicep şablon başvurusu, kararlı (preview olmayan) son sürüm, 2026-11-27 (docs/versions.md).
// Ağ: VNet + Container Apps ortamı (iş yükü profilleri) + SQL / Key Vault / Managed Redis yalnızca özel uç noktadan.
// Sırlar Key Vault'ta; uygulama kullanıcı atamalı yönetilen kimlikle okur. SQL kimlik doğrulaması yalnızca Entra.
targetScope = 'resourceGroup'

@description('Ortam adı: kaynak adlarına eklenir.')
@allowed(['staging', 'prod'])
param environmentName string

@description('AB bölgesi (§5).')
param location string = resourceGroup().location

@description('API imajı (kayıt defteri/ad:etiket@digest).')
param apiImage string

@description('SQL Entra yöneticisi: grup görünen adı ve nesne kimliği.')
param sqlAdminGroupName string
param sqlAdminGroupObjectId string

@description('SQL veritabanı SKU adı (ör. GP_S_Gen5_2 sunucusuz, GP_Gen5_4).')
param sqlSkuName string = 'GP_S_Gen5_2'

@description('Azure Managed Redis SKU (ör. Balanced_B1).')
param redisSkuName string = 'Balanced_B1'

@description('Yatay ölçekleme sınırları ve replika başına eşzamanlı istek (HTTP kuralı).')
@minValue(1)
param minReplicas int = 2
@minValue(1)
param maxReplicas int = 30
param concurrentRequestsPerReplica int = 50

@description('Kolon şifreleme KEK anahtar kimliği (Key Vault RSA anahtarı, ADR-013); ilk dağıtımdan sonra anahtar oluşturulunca girilir.')
param fieldEncryptionKekId string = ''

@description('Ek Key Vault sır eşlemeleri: { name, env, secret } (ör. Jwt, Envelope, ContextToken anahtarları). Değerler Key Vault içinde.')
param additionalSecrets array = []

@description('VNet adres alanı ve alt ağlar.')
param vnetAddressPrefix string = '10.40.0.0/16'
param acaSubnetPrefix string = '10.40.0.0/23'
param privateEndpointSubnetPrefix string = '10.40.2.0/24'

var suffix = '${environmentName}-${uniqueString(resourceGroup().id)}'
var tags = {
  app: 'copcatan-ai'
  env: environmentName
}

// Yerleşik roller (Microsoft Learn built-in roles, 2026-11-27).
var vaultReaderRoleId = '4633458b-17de-408a-b874-0445c86b69e6'
var vaultCryptoRoleId = '12338af0-0e69-4776-bea7-57ae8d297424'

resource logs 'Microsoft.OperationalInsights/workspaces@2026-03-01' = {
  name: 'log-copcatan-${suffix}'
  location: location
  tags: tags
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
  }
}

resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2024-11-30' = {
  name: 'id-copcatan-api-${suffix}'
  location: location
  tags: tags
}

// --- Ağ ---
resource vnet 'Microsoft.Network/virtualNetworks@2026-03-01' = {
  name: 'vnet-copcatan-${suffix}'
  location: location
  tags: tags
  properties: {
    addressSpace: { addressPrefixes: [vnetAddressPrefix] }
    subnets: [
      {
        name: 'aca'
        properties: {
          addressPrefix: acaSubnetPrefix
          delegations: [
            {
              name: 'aca'
              properties: { serviceName: 'Microsoft.App/environments' }
            }
          ]
        }
      }
      {
        name: 'private-endpoints'
        properties: {
          addressPrefix: privateEndpointSubnetPrefix
          privateEndpointNetworkPolicies: 'Disabled'
        }
      }
    ]
  }
}

var acaSubnetId = '${vnet.id}/subnets/aca'
var peSubnetId = '${vnet.id}/subnets/private-endpoints'

// Özel DNS bölgeleri: Microsoft Learn "Azure Private Endpoint DNS" önerilen adları.
var privateZones = {
  sql: 'privatelink${environment().suffixes.sqlServerHostname}'
  vault: 'privatelink.vaultcore.azure.net'
  redis: 'privatelink.redis.azure.net'
}

resource zones 'Microsoft.Network/privateDnsZones@2024-06-01' = [for z in items(privateZones): {
  name: z.value
  location: 'global'
  tags: tags
}]

resource zoneLinks 'Microsoft.Network/privateDnsZones/virtualNetworkLinks@2024-06-01' = [for (z, i) in items(privateZones): {
  parent: zones[i]
  name: 'link-${environmentName}'
  location: 'global'
  properties: {
    registrationEnabled: false
    virtualNetwork: { id: vnet.id }
  }
}]

// --- Key Vault (RBAC, silme koruması, yalnızca özel uç nokta) ---
resource vault 'Microsoft.KeyVault/vaults@2026-05-15' = {
  name: take('kv-cc-${uniqueString(resourceGroup().id, environmentName)}', 24)
  location: location
  tags: tags
  properties: {
    tenantId: subscription().tenantId
    sku: { family: 'A', name: 'premium' }
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 90
    enablePurgeProtection: true
    publicNetworkAccess: 'Disabled'
    networkAcls: { defaultAction: 'Deny', bypass: 'None' }
  }
}

resource vaultSecretsUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: vault
  name: guid(vault.id, apiIdentity.id, vaultReaderRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', vaultReaderRoleId)
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// Kolon şifreleme KEK'i (RSA) için sarma/açma (ADR-013).
resource vaultCryptoUser 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: vault
  name: guid(vault.id, apiIdentity.id, vaultCryptoRoleId)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', vaultCryptoRoleId)
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

// --- Azure SQL (yalnızca Entra, TLS 1.2+, yalnızca özel uç nokta; TDE varsayılan açık) ---
resource sql 'Microsoft.Sql/servers@2025-01-01' = {
  name: 'sql-copcatan-${suffix}'
  location: location
  tags: tags
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Disabled'
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true
      login: sqlAdminGroupName
      sid: sqlAdminGroupObjectId
      tenantId: subscription().tenantId
      principalType: 'Group'
    }
  }
}

resource database 'Microsoft.Sql/servers/databases@2025-01-01' = {
  parent: sql
  name: 'copcatan'
  location: location
  tags: tags
  sku: { name: sqlSkuName }
  properties: {
    zoneRedundant: environmentName == 'prod'
    requestedBackupStorageRedundancy: 'Zone'
  }
}

// --- Azure Managed Redis (rate limit, kota, nonce; yalnızca TLS ve özel uç nokta) ---
resource redis 'Microsoft.Cache/redisEnterprise@2026-09-01' = {
  name: 'redis-copcatan-${suffix}'
  location: location
  tags: tags
  sku: { name: redisSkuName }
  properties: {
    minimumTlsVersion: '1.2'
    publicNetworkAccess: 'Disabled'
  }
}

resource redisDb 'Microsoft.Cache/redisEnterprise/databases@2026-09-01' = {
  parent: redis
  name: 'default'
  properties: {
    clientProtocol: 'Encrypted'
    // Uygulama şimdilik bağlantı dizesiyle bağlanır (Key Vault sırrı); Entra kimliğine geçiş ADR-046'da açık iş.
    accessKeysAuthentication: 'Enabled'
  }
}

// --- Özel uç noktalar ---
var endpoints = [
  { name: 'sql', id: sql.id, group: 'sqlServer', zone: 0 }
  { name: 'vault', id: vault.id, group: 'vault', zone: 1 }
  { name: 'redis', id: redis.id, group: 'redisEnterprise', zone: 2 }
]

resource privateEndpoints 'Microsoft.Network/privateEndpoints@2026-03-01' = [for e in endpoints: {
  name: 'pe-${e.name}-${suffix}'
  location: location
  tags: tags
  properties: {
    subnet: { id: peSubnetId }
    privateLinkServiceConnections: [
      {
        name: e.name
        properties: {
          privateLinkServiceId: e.id
          groupIds: [e.group]
        }
      }
    ]
  }
}]

resource dnsGroups 'Microsoft.Network/privateEndpoints/privateDnsZoneGroups@2026-03-01' = [for (e, i) in endpoints: {
  parent: privateEndpoints[i]
  name: 'default'
  properties: {
    privateDnsZoneConfigs: [
      {
        name: e.name
        properties: { privateDnsZoneId: zones[e.zone].id }
      }
    ]
  }
}]

// --- Container Apps ---
resource acaEnv 'Microsoft.App/managedEnvironments@2026-07-01' = {
  name: 'cae-copcatan-${suffix}'
  location: location
  tags: tags
  properties: {
    vnetConfiguration: {
      infrastructureSubnetId: acaSubnetId
      internal: false
    }
    workloadProfiles: [
      { name: 'Consumption', workloadProfileType: 'Consumption' }
    ]
    zoneRedundant: environmentName == 'prod'
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
  }
}

// Key Vault sır adları: yapılandırma anahtarı ':' yerine '--' (ör. Ai--ApiKey). Değerler elle/boru hattıyla girilir, burada yok.
var vaultSecrets = concat([
  { name: 'redis-connection', env: 'ConnectionStrings__Redis', secret: 'ConnectionStrings--Redis' }
  { name: 'ai-api-key', env: 'Ai__ApiKey', secret: 'Ai--ApiKey' }
], additionalSecrets)

// Döngü ifadeleri yalnızca değişken/özellik değeri olabilir; env listesi parçalardan birleştirilir.
var secretEnv = [for s in vaultSecrets: { name: s.env, secretRef: s.name }]
var kekEnv = empty(fieldEncryptionKekId) ? [] : [{ name: 'FieldEncryption__KeyVaultKeyId', value: fieldEncryptionKekId }]

var sqlConnection = 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=${database.name};Authentication=Active Directory Managed Identity;User Id=${apiIdentity.properties.clientId};Encrypt=True;TrustServerCertificate=False'

var baseEnv = [
  { name: 'ASPNETCORE_ENVIRONMENT', value: environmentName == 'prod' ? 'Production' : 'Staging' }
  { name: 'ConnectionStrings__Copcatan', value: sqlConnection }
  { name: 'AZURE_CLIENT_ID', value: apiIdentity.properties.clientId }
  { name: 'Network__TrustForwardedHeaders', value: 'true' }
]

resource api 'Microsoft.App/containerApps@2026-07-01' = {
  name: 'ca-copcatan-api-${environmentName}'
  location: location
  tags: tags
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${apiIdentity.id}': {} }
  }
  dependsOn: [vaultSecretsUser, vaultCryptoUser, dnsGroups]
  properties: {
    environmentId: acaEnv.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Multiple'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'http'
        allowInsecure: false
      }
      secrets: [for s in vaultSecrets: {
        name: s.name
        keyVaultUrl: '${vault.properties.vaultUri}secrets/${s.secret}'
        identity: apiIdentity.id
      }]
    }
    template: {
      containers: [
        {
          name: 'api'
          image: apiImage
          resources: { cpu: json('1.0'), memory: '2Gi' }
          env: concat(baseEnv, kekEnv, secretEnv)
          probes: [
            {
              type: 'Liveness'
              httpGet: { path: '/health/live', port: 8080 }
              periodSeconds: 10
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: { path: '/health/ready', port: 8080 }
              periodSeconds: 5
              failureThreshold: 3
            }
            {
              type: 'Startup'
              httpGet: { path: '/health/live', port: 8080 }
              periodSeconds: 5
              failureThreshold: 10
            }
          ]
        }
      ]
      scale: {
        minReplicas: minReplicas
        maxReplicas: maxReplicas
        rules: [
          {
            name: 'http-concurrency'
            http: { metadata: { concurrentRequests: string(concurrentRequestsPerReplica) } }
          }
          {
            name: 'cpu'
            custom: {
              type: 'cpu'
              metadata: { type: 'Utilization', value: '70' }
            }
          }
        ]
      }
    }
  }
}

output apiFqdn string = api.properties.configuration.ingress.fqdn
output apiIdentityClientId string = apiIdentity.properties.clientId
output keyVaultUri string = vault.properties.vaultUri
output sqlServerFqdn string = sql.properties.fullyQualifiedDomainName
