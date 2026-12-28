// BBG Motorrad on Azure. Guide: docs/DEPLOY-AZURE.md
//
// Every service stays its own deployment: one Azure Container App each, all in one Container Apps
// environment. Only the gateway is reachable from the internet; the other services are internal and the
// gateway and the services call each other by app name (http://bbgmotorrad-identity) inside the environment.
// The website is an Azure Static Web App (free plan). The database (Neon) and the broker (CloudAMQP) stay
// where they are.
//
// deploy/azure/setup.sh creates the resource group, the Key Vault with the secrets, the identity the apps
// read the vault with, and the sign-in GitHub Actions deploys with. .github/workflows/azure.yml deploys this
// file on every push to main.

@description('Azure region for the services. Southeast Asia (Singapore) is next to the Neon and CloudAMQP servers.')
param location string = resourceGroup().location

@description('Region for the website. Static Web Apps offers only a few regions; East Asia (Hong Kong) is nearest.')
param websiteLocation string = 'eastasia'

@description('Start of every resource name; also the start of the apps\' addresses.')
param prefix string = 'bbgmotorrad'

@description('Image registry and the owner the images are pushed under, e.g. ghcr.io/arijit54.')
param imageRepository string

@description('Image tag to run: the commit the workflow built.')
param imageTag string

@description('Key Vault holding the secrets (made by setup.sh).')
param keyVaultName string

@description('Names of the secrets present in the Key Vault. The workflow lists them; optional settings are left out when their secret is missing.')
param presentSecrets array

@description('The website\'s own domains, e.g. [\'bbgmotorrad.com\', \'www.bbgmotorrad.com\']. Empty: only the Azure address.')
param websiteDomains array = []

@description('Other addresses the website is still served from, allowed to call the gateway (the Render static site, so the Home Screen apps and links people already have keep working).')
param otherWebsiteOrigins array = ['https://bbgmotorrad.onrender.com']

@description('Optional own domain for the gateway, e.g. api.bbgmotorrad.com, once bound with a managed certificate (guide: "Your own domain").')
param gatewayDomain string = ''

@description('Name of the gateway domain\'s managed certificate in the Container Apps environment.')
param gatewayCertificateName string = ''

@description('Place search keeps to these countries (ISO codes, comma separated); empty searches everywhere.')
param mapsCountryCodes string = 'in'

// ---- What every service needs -------------------------------------------------------------------------

// Key Vault secret name -> setting the app reads. Settings whose secret is missing are not set.
var secretSettings = {
  'database-url': 'DATABASE_URL'
  'rabbitmq-uri': 'RabbitMq__Uri'
  'jwt-signing-key': 'Jwt__SigningKey'
  'admin-email': 'Bootstrap__AdminEmails__0'
  'client-secret-registrations': 'ServiceAuth__ClientSecret'
  'client-secret-notifications': 'ServiceAuth__ClientSecret'
  'client-secret-tracking': 'ServiceAuth__ClientSecret'
  'client-secret-gear': 'ServiceAuth__ClientSecret'
  'email-provider': 'Email__Provider'
  'email-smtp-host': 'Email__SmtpHost'
  'email-smtp-port': 'Email__SmtpPort'
  'email-smtp-username': 'Email__SmtpUserName'
  'email-smtp-password': 'Email__SmtpPassword'
  'email-from-address': 'Email__FromAddress'
  'webpush-public-key': 'Push__WebPush__PublicKey'
  'webpush-private-key': 'Push__WebPush__PrivateKey'
  'webpush-subject': 'Push__WebPush__Subject'
  'apns-key-id': 'Push__Apns__KeyId'
  'apns-team-id': 'Push__Apns__TeamId'
  'apns-private-key': 'Push__Apns__PrivateKey'
  'fcm-project-id': 'Push__Fcm__ProjectId'
  'fcm-service-account-json': 'Push__Fcm__ServiceAccountJson'
}

// Identity checks each service's token request against that service's secret.
var identityClientSecrets = {
  'client-secret-registrations': 'ServiceClients__Clients__registrations_service'
  'client-secret-notifications': 'ServiceClients__Clients__notifications_service'
  'client-secret-tracking': 'ServiceClients__Clients__tracking_service'
  'client-secret-gear': 'ServiceClients__Clients__gear_service'
}

var stored = ['database-url', 'rabbitmq-uri', 'jwt-signing-key']

// Services inside the environment answer at http://<app name>.
var internal = {
  identity: 'http://${prefix}-identity/'
  members: 'http://${prefix}-members/'
  rides: 'http://${prefix}-rides/'
  registrations: 'http://${prefix}-registrations/'
  notifications: 'http://${prefix}-notifications/'
  tracking: 'http://${prefix}-tracking/'
  community: 'http://${prefix}-community/'
  gear: 'http://${prefix}-gear/'
}
var tokenEndpoint = '${internal.identity}internal/identity/token'

var websiteOrigins = concat(map(websiteDomains, d => 'https://${d}'), ['https://${website.properties.defaultHostname}'], otherWebsiteOrigins)
var websiteUrl = empty(websiteDomains) ? 'https://${website.properties.defaultHostname}' : 'https://${websiteDomains[0]}'

var shared = [
  { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
  { name: 'PORT', value: '8080' }
  { name: 'DOTNET_gcServer', value: '0' } // small memory footprint on 0.5 GB replicas
  { name: 'Database__MigrateOnStartup', value: 'true' }
  // A service starting from zero takes a few seconds; calls wait for it instead of failing after 5.
  { name: 'ServiceCalls__AttemptTimeoutSeconds', value: '45' }
  { name: 'ServiceCalls__TotalTimeoutSeconds', value: '60' }
]

var services = [
  {
    name: 'gateway'
    external: true
    queue: ''
    secrets: ['jwt-signing-key']
    env: [
      // Container Apps wakes each service on its own requests and the broker wakes the consumers
      // (scale rules below), so the gateway does not need to keep everything awake.
      { name: 'WakeUp__Enabled', value: 'false' }
      { name: 'ForwardedHeaders__TrustedNetworks__0', value: '0.0.0.0/0' }
      { name: 'ForwardedHeaders__TrustedNetworks__1', value: '::/0' }
      { name: 'ReverseProxy__Clusters__identity__Destinations__d1__Address', value: internal.identity }
      { name: 'ReverseProxy__Clusters__members__Destinations__d1__Address', value: internal.members }
      { name: 'ReverseProxy__Clusters__rides__Destinations__d1__Address', value: internal.rides }
      { name: 'ReverseProxy__Clusters__registrations__Destinations__d1__Address', value: internal.registrations }
      { name: 'ReverseProxy__Clusters__notifications__Destinations__d1__Address', value: internal.notifications }
      { name: 'ReverseProxy__Clusters__tracking__Destinations__d1__Address', value: internal.tracking }
      { name: 'ReverseProxy__Clusters__community__Destinations__d1__Address', value: internal.community }
      { name: 'ReverseProxy__Clusters__gear__Destinations__d1__Address', value: internal.gear }
    ]
  }
  {
    name: 'identity'
    external: false
    queue: ''
    secrets: concat(stored, ['admin-email'])
    env: [
      { name: 'Services__Members', value: internal.members }
      { name: 'Services__Registrations', value: internal.registrations }
      { name: 'Services__Notifications', value: internal.notifications }
      { name: 'Services__Tracking', value: internal.tracking }
      { name: 'Services__Community', value: internal.community }
      { name: 'Services__Gear', value: internal.gear }
    ]
  }
  {
    name: 'members'
    external: false
    queue: ''
    secrets: stored
    env: []
  }
  {
    name: 'rides'
    external: false
    queue: 'bbg.rides'
    secrets: stored
    env: [
      { name: 'Maps__CountryCodes', value: mapsCountryCodes }
    ]
  }
  {
    name: 'registrations'
    external: false
    queue: 'bbg.registrations'
    secrets: concat(stored, ['client-secret-registrations'])
    env: [
      { name: 'Services__Rides', value: internal.rides }
      { name: 'Services__Members', value: internal.members }
      { name: 'ServiceAuth__TokenEndpoint', value: tokenEndpoint }
      { name: 'ServiceAuth__ClientId', value: 'registrations-service' }
    ]
  }
  {
    name: 'notifications'
    external: false
    queue: 'bbg.notifications'
    secrets: concat(stored, [
      'client-secret-notifications'
      'email-provider'
      'email-smtp-host'
      'email-smtp-port'
      'email-smtp-username'
      'email-smtp-password'
      'email-from-address'
      'webpush-public-key'
      'webpush-private-key'
      'webpush-subject'
      'apns-key-id'
      'apns-team-id'
      'apns-private-key'
      'fcm-project-id'
      'fcm-service-account-json'
    ])
    env: [
      { name: 'Services__Members', value: internal.members }
      { name: 'ServiceAuth__TokenEndpoint', value: tokenEndpoint }
      { name: 'ServiceAuth__ClientId', value: 'notifications-service' }
    ]
  }
  {
    name: 'tracking'
    external: false
    queue: ''
    secrets: concat(stored, ['client-secret-tracking'])
    env: [
      { name: 'Services__Rides', value: internal.rides }
      { name: 'Services__Registrations', value: internal.registrations }
      { name: 'ServiceAuth__TokenEndpoint', value: tokenEndpoint }
      { name: 'ServiceAuth__ClientId', value: 'tracking-service' }
    ]
  }
  {
    name: 'community'
    external: false
    queue: ''
    secrets: stored
    env: []
  }
  {
    name: 'gear'
    external: false
    queue: ''
    secrets: concat(stored, ['client-secret-gear'])
    env: [
      { name: 'Services__Members', value: internal.members }
      { name: 'ServiceAuth__TokenEndpoint', value: tokenEndpoint }
      { name: 'ServiceAuth__ClientId', value: 'gear-service' }
    ]
  }
]

// ---- Resources ----------------------------------------------------------------------------------------

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' existing = {
  name: keyVaultName
}

// Made by setup.sh, which also lets it read the vault's secrets.
resource appsIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: '${prefix}-apps'
}

resource logs 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: '${prefix}-logs'
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30
    workspaceCapping: { dailyQuotaGb: json('0.15') } // well inside the 5 GB a month Azure gives free
  }
}

resource environment 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: '${prefix}-env'
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logs.properties.customerId
        sharedKey: logs.listKeys().primarySharedKey
      }
    }
    workloadProfiles: [
      { name: 'Consumption', workloadProfileType: 'Consumption' }
    ]
  }
}

resource website 'Microsoft.Web/staticSites@2023-12-01' = {
  name: prefix
  location: websiteLocation
  sku: { name: 'Free', tier: 'Free' }
  properties: {}
}

var hasRegistryToken = contains(presentSecrets, 'ghcr-token')

resource apps 'Microsoft.App/containerApps@2024-03-01' = [for s in services: {
  name: '${prefix}-${s.name}'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${appsIdentity.id}': {} }
  }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: s.external
        targetPort: 8080
        transport: 'auto' // HTTP/1.1, HTTP/2 and WebSockets (the live map)
        allowInsecure: !s.external // inside the environment the services call each other over plain http
        customDomains: s.external && !empty(gatewayDomain) && !empty(gatewayCertificateName)
          ? [
              {
                name: gatewayDomain
                bindingType: 'SniEnabled'
                certificateId: resourceId('Microsoft.App/managedEnvironments/managedCertificates', environment.name, gatewayCertificateName)
              }
            ]
          : []
      }
      registries: hasRegistryToken
        ? [{ server: split(imageRepository, '/')[0], username: split(imageRepository, '/')[1], passwordSecretRef: 'ghcr-token' }]
        : []
      secrets: map(
        filter(concat(s.secrets, s.name == 'identity' ? objectKeys(identityClientSecrets) : [], hasRegistryToken ? ['ghcr-token'] : []), n => contains(presentSecrets, n)),
        n => { name: n, keyVaultUrl: '${vault.properties.vaultUri}secrets/${n}', identity: appsIdentity.id }
      )
    }
    template: {
      containers: [
        {
          name: s.name
          image: '${imageRepository}/${prefix}-${s.name}:${imageTag}'
          resources: { cpu: json('0.25'), memory: '0.5Gi' } // the smallest size
          env: concat(
            shared,
            s.env,
            // Settings that depend on the website's Azure address, known once it exists.
            s.name == 'gateway' ? map(range(0, length(websiteOrigins)), i => { name: 'Cors__AllowedOrigins__${i}', value: websiteOrigins[i] }) : [],
            s.name == 'identity' ? [{ name: 'AccountLinks__WebsiteUrl', value: websiteUrl }] : [],
            map(filter(s.secrets, n => contains(presentSecrets, n)), n => { name: secretSettings[n], secretRef: n }),
            s.name == 'identity'
              ? map(filter(objectKeys(identityClientSecrets), n => contains(presentSecrets, n)), n => { name: identityClientSecrets[n], secretRef: n })
              : []
          )
          probes: [
            {
              type: 'Startup' // database migrations run at start; give them time
              httpGet: { path: '/health/live', port: 8080 }
              initialDelaySeconds: 5
              periodSeconds: 10
              failureThreshold: 10
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health/live', port: 8080 }
              periodSeconds: 30
            }
          ]
        }
      ]
      // Every service stops when idle (nothing to pay) and starts on its next request. One replica each:
      // the live map keeps its riders in memory, and the club's traffic fits one.
      scale: {
        minReplicas: 0
        maxReplicas: 1
        rules: concat(
          [{ name: 'http', http: { metadata: { concurrentRequests: '50' } } }],
          !empty(s.queue) && contains(presentSecrets, 'rabbitmq-uri')
            ? [
                {
                  // A message waiting in this service's queue (a registration, an SOS) starts it too.
                  name: 'queue'
                  custom: {
                    type: 'rabbitmq'
                    metadata: { queueName: s.queue, mode: 'QueueLength', value: '1' }
                    auth: [{ secretRef: 'rabbitmq-uri', triggerParameter: 'host' }]
                  }
                }
              ]
            : []
        )
      }
    }
  }
}]

output gatewayUrl string = empty(gatewayDomain) ? 'https://${apps[0].properties.configuration.ingress.fqdn}/' : 'https://${gatewayDomain}/'
output gatewayAzureHost string = apps[0].properties.configuration.ingress.fqdn
output websiteName string = website.name
output websiteUrl string = websiteUrl
output websiteAzureHost string = website.properties.defaultHostname
