// The club's offline map: one large file in cheap Azure storage that riders' phones read directly
// (deploy/offline-map, docs/OFFLINE-MAP.md). Deployed only by the offline-map workflow, run by hand.
param location string = resourceGroup().location

// platform.bicep tells the gateway this same address.
var name = 'bbgmaps${uniqueString(resourceGroup().id)}'

resource storage 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: name
  location: location
  kind: 'StorageV2'
  sku: { name: 'Standard_LRS' }
  properties: {
    accessTier: 'Hot'
    minimumTlsVersion: 'TLS1_2'
    supportsHttpsTrafficOnly: true
    allowBlobPublicAccess: true // the map is public OpenStreetMap data; nothing else goes in this account
  }

  resource blobs 'blobServices' = {
    name: 'default'
    properties: {
      // Reading only, from anywhere: the Android app has no web address of its own to allow.
      cors: {
        corsRules: [
          { allowedOrigins: ['*'], allowedMethods: ['GET', 'HEAD', 'OPTIONS'], allowedHeaders: ['*'], exposedHeaders: ['ETag', 'Content-Range', 'Content-Length'], maxAgeInSeconds: 86400 }
        ]
      }
    }

    resource map 'containers' = {
      name: 'map'
      properties: { publicAccess: 'Blob' }
    }
  }
}

output account string = storage.name
output url string = '${storage.properties.primaryEndpoints.blob}map/current.json'
