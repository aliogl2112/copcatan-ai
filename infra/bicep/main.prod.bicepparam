using 'main.bicep'

// Üretim parametreleri (ADR-046). §5 hedefi: pikte ~150 analiz/sn, tek hata noktası yok (bölge içi zon yedekli).
param environmentName = 'prod'
param location = 'swedencentral'
param apiImage = readEnvironmentVariable('COPCATAN_API_IMAGE')
param sqlAdminGroupName = readEnvironmentVariable('COPCATAN_SQL_ADMIN_GROUP_NAME')
param sqlAdminGroupObjectId = readEnvironmentVariable('COPCATAN_SQL_ADMIN_GROUP_ID')
param sqlSkuName = 'GP_Gen5_8'
param redisSkuName = 'Balanced_B5'
param minReplicas = 3
param maxReplicas = 60
