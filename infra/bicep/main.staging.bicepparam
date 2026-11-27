using 'main.bicep'

// Staging parametreleri (ADR-046). Gizli değer yok; sırlar Key Vault'ta.
param environmentName = 'staging'
param location = 'swedencentral'
param apiImage = readEnvironmentVariable('COPCATAN_API_IMAGE')
param sqlAdminGroupName = readEnvironmentVariable('COPCATAN_SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('COPCATAN_SQL_ADMIN_GROUP_ID')
param sqlSkuName = 'GP_S_Gen5_2'
param redisSkuName = 'Balanced_B1'
param minReplicas = 1
param maxReplicas = 10
