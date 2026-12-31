// Everything BBG Motorrad runs on in Azure (deployed through main.bicep). Guide: docs/DEPLOY-AZURE.md
//
// Every service stays its own deployment: one Azure Container App each, all in one Container Apps
// environment. Only the gateway is reachable from the internet; the gateway and the services call each other
// by app name (http://bbgmotorrad-identity) inside the environment. Alongside them:
//   - Azure Database for PostgreSQL (one server; each service keeps its own schema and migrations)
//   - Azure Service Bus (one topic for the events, one subscription per consuming service), which the
//     services sign in to with their Azure identity, so no broker password exists
//   - the website as a Static Web App (free plan)
//   - a job that copies the data over from the previous database once (guide: "Moving day")

@description('Azure region for the services, the database and the broker.')
param location string = resourceGroup().location

@description('Region for the database, if the services\' region has no capacity for it on this subscription.')
param databaseLocation string = location

@secure()
@description('Password of the database\'s administrator (made by setup.sh, kept in the Key Vault).')
param databasePassword string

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

var stored = ['jwt-signing-key']

// Names that must be unique across Azure get a suffix made from this resource group.
var suffix = uniqueString(resourceGroup().id)
// The broker's name also depends on the region: Azure can hold a deleted namespace's name for a while.
var busName = '${prefix}-bus-${uniqueString(resourceGroup().id, location)}'
var databaseName = 'bbgmotorrad'
var databaseAdmin = 'bbgadmin'
var topicName = 'bbg.events'

// Keyword form (no URL escaping needed). B1ms allows about 50 connections, shared by eight services.
var databaseConnection = 'Host=${database.properties.fullyQualifiedDomainName};Database=${databaseName};Username=${databaseAdmin};Password=${databasePassword};SSL Mode=Require;GSS Encryption Mode=Disable;Maximum Pool Size=5'

// Which services receive events (a subscription each); the others only publish or don't use the broker.
var consumers = ['rides', 'registrations', 'notifications']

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
  // A service starting from zero takes up to a minute (measured 28 to 55 seconds); calls wait for it.
  { name: 'ServiceCalls__AttemptTimeoutSeconds', value: '75' }
  { name: 'ServiceCalls__TotalTimeoutSeconds', value: '100' }
]

var services = [
  {
    name: 'gateway'
    external: true
    consumes: false
    secrets: ['jwt-signing-key']
    env: [
      // The first request after a quiet spell starts every service at once, not one after another. While the club
      // uses the site this repeats before the services' 5-minute cooldown (scale, below), so they stay awake together.
      { name: 'WakeUp__Enabled', value: 'true' }
      { name: 'WakeUp__IntervalMinutes', value: '3' }
      // Riders' phones download the offline map from here once the offline-map workflow has run (offline-map.bicep).
      { name: 'OfflineMap__Url', value: 'https://bbgmaps${uniqueString(resourceGroup().id)}.blob.${az.environment().suffixes.storage}/map/current.json' }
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
    consumes: false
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
    consumes: false
    secrets: stored
    env: []
  }
  {
    name: 'rides'
    external: false
    consumes: true
    secrets: stored
    env: [
      { name: 'Maps__CountryCodes', value: mapsCountryCodes }
    ]
  }
  {
    name: 'registrations'
    external: false
    consumes: true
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
    consumes: true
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
    consumes: false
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
    consumes: false
    secrets: stored
    env: []
  }
  {
    name: 'gear'
    external: false
    consumes: false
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

// ---- Database ------------------------------------------------------------------------------------------

resource database 'Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01' = {
  name: '${prefix}-db-${suffix}'
  location: databaseLocation
  sku: { name: 'Standard_B1ms', tier: 'Burstable' } // the size Azure's free account includes for 12 months
  properties: {
    version: '17'
    administratorLogin: databaseAdmin
    administratorLoginPassword: databasePassword
    storage: { storageSizeGB: 32, autoGrow: 'Disabled' }
    backup: { backupRetentionDays: 7, geoRedundantBackup: 'Disabled' }
    highAvailability: { mode: 'Disabled' }
    network: { publicNetworkAccess: 'Enabled' }
    authConfig: { passwordAuth: 'Enabled', activeDirectoryAuth: 'Disabled' }
  }

  resource db 'databases' = {
    name: databaseName
    properties: { charset: 'UTF8', collation: 'en_US.utf8' }
  }

  // Only from inside Azure (the services and the copy job); everyone else is refused before the password.
  resource azureOnly 'firewallRules' = {
    name: 'AllowAllAzureServicesAndResourcesWithinAzureIps'
    properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
  }
}

// ---- Broker --------------------------------------------------------------------------------------------

resource bus 'Microsoft.ServiceBus/namespaces@2024-01-01' = {
  name: busName
  location: location
  sku: { name: 'Standard', tier: 'Standard' } // topics need Standard
  properties: {
    disableLocalAuth: true // no keys: the services sign in with their Azure identity (setup.sh gives it the role)
    minimumTlsVersion: '1.2'
  }

  resource topic 'topics' = {
    name: topicName
    properties: {
      requiresDuplicateDetection: true // the outbox may send a message twice; the broker keeps one
      duplicateDetectionHistoryTimeWindow: 'PT10M'
      defaultMessageTimeToLive: 'P14D'
    }

    // Each consuming service keeps its own rules in step with the events it handles (at start).
    resource subscriptions 'subscriptions' = [for c in consumers: {
      name: c
      properties: {
        maxDeliveryCount: 10
        lockDuration: 'PT1M'
        deadLetteringOnMessageExpiration: true
      }
    }]
  }
}

// ---- Services ------------------------------------------------------------------------------------------

resource apps 'Microsoft.App/containerApps@2025-01-01' = [for s in services: {
  name: '${prefix}-${s.name}'
  location: location
  dependsOn: [
    database::db
    bus::topic::subscriptions // the consumers' scale rules watch these
  ]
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
      secrets: concat(map(
        filter(concat(s.secrets, s.name == 'identity' ? objectKeys(identityClientSecrets) : [], hasRegistryToken ? ['ghcr-token'] : []), n => contains(presentSecrets, n)),
        n => { name: n, keyVaultUrl: '${vault.properties.vaultUri}secrets/${n}', identity: appsIdentity.id }
      ), s.name == 'gateway' ? [] : [{ name: 'database-url', value: databaseConnection }])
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
            s.name == 'gateway'
              ? []
              : [
                  { name: 'DATABASE_URL', secretRef: 'database-url' }
                  { name: 'ServiceBus__FullyQualifiedNamespace', value: '${bus.name}.servicebus.windows.net' }
                  { name: 'ServiceBus__ManagedIdentityClientId', value: appsIdentity.properties.clientId }
                  { name: 'ServiceBus__TopicName', value: topicName }
                ],
            s.consumes ? [{ name: 'ServiceBus__SubscriptionName', value: s.name }] : [],
            map(filter(s.secrets, n => contains(presentSecrets, n)), n => { name: secretSettings[n], secretRef: n }),
            s.name == 'identity'
              ? map(filter(objectKeys(identityClientSecrets), n => contains(presentSecrets, n)), n => { name: identityClientSecrets[n], secretRef: n })
              : []
          )
          probes: [
            {
              type: 'Startup' // database migrations run at start; give them time
              httpGet: { path: '/health/live', port: 8080 }
              // Asked every second, so a service gets its first request as soon as it is ready; it has 4 minutes.
              initialDelaySeconds: 1
              periodSeconds: 1
              timeoutSeconds: 3
              failureThreshold: 240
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
        cooldownPeriod: s.name == 'notifications' ? 900 : 300 // it re-sends an unanswered SOS for 10 minutes (SosRinger)
        rules: concat(
          [{ name: 'http', http: { metadata: { concurrentRequests: '50' } } }],
          s.consumes
            ? [
                {
                  // A message waiting in this service's subscription (a registration, an SOS) starts it too.
                  name: 'events'
                  custom: {
                    type: 'azure-servicebus'
                    metadata: { namespace: bus.name, topicName: topicName, subscriptionName: s.name, messageCount: '1' }
                    identity: appsIdentity.id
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

// ---- Moving day: copy the data over from the previous database (Neon) once -------------------------------

var hasImportSource = contains(presentSecrets, 'import-database-url')

resource importJob 'Microsoft.App/jobs@2025-01-01' = if (hasImportSource) {
  name: '${prefix}-import'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${appsIdentity.id}': {} }
  }
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      manualTriggerConfig: { parallelism: 1, replicaCompletionCount: 1 }
      replicaTimeout: 3600
      replicaRetryLimit: 0
      secrets: [
        { name: 'source', keyVaultUrl: '${vault.properties.vaultUri}secrets/import-database-url', identity: appsIdentity.id }
        { name: 'target', value: 'postgresql://${databaseAdmin}:${databasePassword}@${database.properties.fullyQualifiedDomainName}:5432/${databaseName}?sslmode=require' }
      ]
    }
    template: {
      containers: [
        {
          name: 'import'
          image: 'docker.io/library/postgres:18' // pg_dump must be at least as new as the source (Neon runs 18)
          resources: { cpu: json('0.5'), memory: '1Gi' }
          env: [
            { name: 'SOURCE_URL', secretRef: 'source' }
            { name: 'TARGET_URL', secretRef: 'target' }
          ]
          command: ['/bin/bash', '-c', loadTextContent('import-database.sh')]
        }
      ]
    }
  }
}

output databaseHost string = database.properties.fullyQualifiedDomainName
output serviceBusNamespace string = bus.name
output importJobName string = hasImportSource ? importJob.name : ''
