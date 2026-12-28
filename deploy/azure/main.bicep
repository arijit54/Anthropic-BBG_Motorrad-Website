// BBG Motorrad on Azure. Guide: docs/DEPLOY-AZURE.md
//
// deploy/azure/setup.sh makes the resource group, the Key Vault with the secrets, the identity the services
// use (it reads the vault and the broker), and the sign-in GitHub Actions deploys with.
// .github/workflows/azure.yml deploys this file on every push to main. Everything is in platform.bicep; this
// file only hands it the database password straight from the Key Vault, so the password never passes
// through GitHub.

param location string = resourceGroup().location
param databaseLocation string = location
param prefix string = 'bbgmotorrad'
param imageRepository string
param imageTag string
param keyVaultName string
param presentSecrets array
param websiteDomains array = []
param otherWebsiteOrigins array = ['https://bbgmotorrad.onrender.com']
param gatewayDomain string = ''
param gatewayCertificateName string = ''
param mapsCountryCodes string = 'in'

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

module platform 'platform.bicep' = {
  name: 'platform'
  params: {
    location: location
    databaseLocation: databaseLocation
    databasePassword: vault.getSecret('postgres-admin-password')
    prefix: prefix
    imageRepository: imageRepository
    imageTag: imageTag
    keyVaultName: keyVaultName
    presentSecrets: presentSecrets
    websiteDomains: websiteDomains
    otherWebsiteOrigins: otherWebsiteOrigins
    gatewayDomain: gatewayDomain
    gatewayCertificateName: gatewayCertificateName
    mapsCountryCodes: mapsCountryCodes
  }
}

output gatewayUrl string = platform.outputs.gatewayUrl
output gatewayAzureHost string = platform.outputs.gatewayAzureHost
output websiteName string = platform.outputs.websiteName
output websiteUrl string = platform.outputs.websiteUrl
output websiteAzureHost string = platform.outputs.websiteAzureHost
output databaseHost string = platform.outputs.databaseHost
output serviceBusNamespace string = platform.outputs.serviceBusNamespace
output importJobName string = platform.outputs.importJobName
