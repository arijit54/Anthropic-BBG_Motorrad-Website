#!/usr/bin/env bash
# One-time Azure setup for BBG Motorrad. Guide: docs/DEPLOY-AZURE.md
#
# Run it in Azure Cloud Shell (Bash) at https://shell.azure.com:
#   curl -fsSLO https://raw.githubusercontent.com/arijit54/Anthropic-BBG_Motorrad-Website/main/deploy/azure/setup.sh
#   bash setup.sh
#
# It makes, in one resource group:
#   - a Key Vault with the secrets. It asks for the ones only you know (the sign-in key, e-mail, push keys,
#     and the old database's address to copy the data from) and makes the rest itself: the database
#     password and the service secrets. Nothing you type is shown or saved anywhere else.
#   - the identity the services use: it reads the vault and sends and receives on Service Bus (no broker
#     password exists)
#   - a sign-in for GitHub Actions (no password: GitHub proves it is this repository's main branch)
# and prints the five GitHub variables to add. Safe to run again: secrets already set are kept unless you
# type a new value, and what exists already is reused.
#
# Settings (optional): RG (default bbgmotorrad), LOCATION (default centralindia), REPO (owner/name).
set -euo pipefail

RG="${RG:-bbgmotorrad}"
LOCATION="${LOCATION:-centralindia}"
REPO="${REPO:-arijit54/Anthropic-BBG_Motorrad-Website}"
PREFIX=bbgmotorrad

say() { printf '\n\033[1m%s\033[0m\n' "$*"; }

az account show >/dev/null 2>&1 || az login --use-device-code >/dev/null
subscription="$(az account show --query id -o tsv)"
tenant="$(az account show --query tenantId -o tsv)"
say "Subscription: $(az account show --query name -o tsv) ($subscription)"

say "Registering the Azure services this needs (first time takes a few minutes)"
for ns in Microsoft.App Microsoft.OperationalInsights Microsoft.Web Microsoft.KeyVault Microsoft.ManagedIdentity \
  Microsoft.DBforPostgreSQL Microsoft.ServiceBus Microsoft.Storage; do
  az provider register --namespace "$ns" --wait >/dev/null
done

# A resource group made by an earlier run keeps its region.
existing_location="$(az group show --name "$RG" --query location -o tsv 2>/dev/null || true)"
LOCATION="${existing_location:-$LOCATION}"
say "Resource group $RG in $LOCATION"
az group create --name "$RG" --location "$LOCATION" --output none
rg_id="$(az group show --name "$RG" --query id -o tsv)"

# Key Vault names are worldwide; the subscription's first characters make this one ours.
vault="${PREFIX}-kv-${subscription:0:6}"
say "Key Vault $vault"
if ! az keyvault show --name "$vault" --resource-group "$RG" >/dev/null 2>&1; then
  az keyvault create --name "$vault" --resource-group "$RG" --location "$LOCATION" \
    --enable-rbac-authorization true --enabled-for-template-deployment true --output none
fi
# The deployment hands the database password from the vault to the database without GitHub seeing it.
az keyvault update --name "$vault" --resource-group "$RG" --enabled-for-template-deployment true --output none
vault_id="$(az keyvault show --name "$vault" --query id -o tsv)"

# Role assignments may already exist on a second run; that is fine.
grant() { az role assignment create --assignee-object-id "$1" --assignee-principal-type "$2" --role "$3" --scope "$4" --output none 2>/dev/null || true; }

me="$(az ad signed-in-user show --query id -o tsv)"
grant "$me" User "Key Vault Secrets Officer" "$vault_id"

say "Identity the services read the vault with"
az identity create --name "${PREFIX}-apps" --resource-group "$RG" --location "$LOCATION" --output none
apps_principal="$(az identity show --name "${PREFIX}-apps" --resource-group "$RG" --query principalId -o tsv)"
grant "$apps_principal" ServicePrincipal "Key Vault Secrets User" "$vault_id"
# Send, receive and keep its own subscription's rules up to date; the namespace is made by the deployment.
grant "$apps_principal" ServicePrincipal "Azure Service Bus Data Owner" "$rg_id"

say "Sign-in for GitHub Actions"
app_id="$(az ad app list --display-name "${PREFIX}-github" --query '[0].appId' -o tsv)"
if [ -z "$app_id" ]; then
  app_id="$(az ad app create --display-name "${PREFIX}-github" --query appId -o tsv)"
fi
sp_id="$(az ad sp show --id "$app_id" --query id -o tsv 2>/dev/null || az ad sp create --id "$app_id" --query id -o tsv)"
# GitHub names the repository with its permanent ids (owner@id/name@id), so nobody who later takes over the
# name can sign in. A sign-in made by an earlier run is corrected.
repo_subject="$(curl -fsSL "https://api.github.com/repos/${REPO}" |
  jq -er '"\(.owner.login)@\(.owner.id)/\(.name)@\(.id)"')" ||
  { echo "Could not look up $REPO on GitHub. Check the name (REPO=owner/name) and run this again."; exit 1; }
credential="{
  \"name\": \"main\",
  \"issuer\": \"https://token.actions.githubusercontent.com\",
  \"subject\": \"repo:${repo_subject}:ref:refs/heads/main\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"
if az ad app federated-credential list --id "$app_id" --query "[?name=='main'].name" -o tsv | grep -q .; then
  az ad app federated-credential update --id "$app_id" --federated-credential-id main --output none --parameters "$credential"
else
  az ad app federated-credential create --id "$app_id" --output none --parameters "$credential"
fi
grant "$sp_id" ServicePrincipal "Contributor" "$rg_id"         # deploy the apps and the website
grant "$sp_id" ServicePrincipal "Key Vault Reader" "$vault_id" # see which secrets exist (not their values)

# ---- Secrets ------------------------------------------------------------------------------------------

has() { az keyvault secret show --vault-name "$vault" --name "$1" --query id -o tsv >/dev/null 2>&1; }

# The role given above can take a minute to apply; retry until the vault accepts the secret.
put() {
  local name="$1"; shift
  for _ in $(seq 1 20); do
    if az keyvault secret set --vault-name "$vault" --name "$name" "$@" --output none 2>/dev/null; then return 0; fi
    sleep 10
  done
  az keyvault secret set --vault-name "$vault" --name "$name" "$@" --output none
}

# ask NAME "question" [visible]: a typed value replaces the secret; Enter keeps it (or leaves it unset).
ask() {
  local name="$1" question="$2" visible="${3:-}" value=""
  local note="Enter to skip"; has "$name" && note="already set, Enter to keep it"
  if [ -n "$visible" ]; then read -r -p "$question ($note): " value
  else read -r -s -p "$question ($note, typing is hidden): " value; echo; fi
  [ -n "$value" ] && put "$name" --value "$value"
  return 0
}

# ask_file NAME "question": the contents of a file uploaded to Cloud Shell (keys that span several lines).
ask_file() {
  local name="$1" question="$2" path=""
  local note="Enter to skip"; has "$name" && note="already set, Enter to keep it"
  read -r -p "$question: path of the uploaded file ($note): " path
  if [ -n "$path" ]; then
    [ -f "$path" ] || { echo "No file at $path; skipped."; return 0; }
    put "$name" --file "$path"
  fi
  return 0
}

# require NAME: ask again until the secret exists.
require() { while ! has "$1"; do echo "This one is needed."; ask "$@"; done; }

# generate NAME: a new random value, kept on later runs.
generate() { has "$1" || put "$1" --value "$(openssl rand -hex 32)"; }

say "Secrets. Copy them from the Render dashboard (environment group bbgmotorrad-secrets)"
echo "To copy the club's data into Azure on moving day: the current database URL (DATABASE_URL on Render, postgresql://...)."
ask import-database-url "Current database URL"
ask admin-email "Admin e-mails, separated by commas (all of Bootstrap__AdminEmails__0, __1, ...)" visible; require admin-email "Admin e-mails, separated by commas" visible
echo "Sign-in key (Jwt__SigningKey): copy Render's value to keep everyone signed in; Enter makes a new one (everyone signs in once more)."
ask jwt-signing-key "Sign-in key"
generate jwt-signing-key
for s in registrations notifications tracking gear; do generate "client-secret-$s"; done
# Azure wants upper and lower case letters and digits in the database password; this has all three, URL-safe.
has postgres-admin-password || put postgres-admin-password --value "Bbg$(openssl rand -hex 24)Z"

say "SOS alerts on the website and iPhone (Push__WebPush__*; Enter to skip)"
ask webpush-public-key "Public key" visible
ask webpush-private-key "Private key"
ask webpush-subject "Subject (mailto:...)" visible

say "SOS alerts in the Android app (Firebase; Enter to skip)"
ask fcm-project-id "Firebase project id (Push__Fcm__ProjectId)" visible
ask_file fcm-service-account-json "Firebase service account JSON (Push__Fcm__ServiceAccountJson)"

say "SOS alerts in the native iPhone app (APNs; Enter to skip)"
ask apns-key-id "Key ID (Push__Apns__KeyId)" visible
ask apns-team-id "Team ID (Push__Apns__TeamId)" visible
ask_file apns-private-key "The .p8 key (Push__Apns__PrivateKey)"

say "Sending e-mail (Email__*; Enter to skip: e-mails are only written to the log)"
ask email-provider "Provider (Smtp)" visible
ask email-smtp-host "SMTP host" visible
ask email-smtp-port "SMTP port" visible
ask email-smtp-username "SMTP user name" visible
ask email-smtp-password "SMTP password"
ask email-from-address "From address" visible

say "Image download token (GitHub classic token with only read:packages; see the guide)"
ask ghcr-token "GitHub token"

# ---- What to add in GitHub ----------------------------------------------------------------------------

say "Done. Add these in GitHub: Settings > Secrets and variables > Actions > Variables > New repository variable"
cat <<EOF

  AZURE_CLIENT_ID        $app_id
  AZURE_TENANT_ID        $tenant
  AZURE_SUBSCRIPTION_ID  $subscription
  AZURE_RESOURCE_GROUP   $RG
  AZURE_KEY_VAULT        $vault

They are names, not passwords: the sign-in only works from this repository's main branch.
Then run the "Azure" workflow (Actions > Azure > Run workflow).
EOF
