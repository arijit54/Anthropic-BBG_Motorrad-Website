# Putting BBG Motorrad online with Azure

This moves all of BBG Motorrad to Microsoft Azure:

- the website, the gateway and the eight services, from Render
- the database, from Neon
- the message broker, from CloudAMQP

On moving day the club's data (accounts, rides, registrations, photos, gear) is copied across, so everyone
finds everything where they left it.

Everything is done in a browser. Azure's Cloud Shell runs the one-time setup, and GitHub Actions deploys every
push to `main` from then on.

| What | Where on Azure |
|---|---|
| The website | **Static Web Apps**, Free plan, with HTTPS and your own domain |
| The gateway and the eight services | **Container Apps**: one app each, in one environment. Only the gateway is on the internet |
| The database | **Azure Database for PostgreSQL** (Flexible Server, Burstable B1ms). Each service keeps its own schema and migrations, as before |
| The message broker | **Azure Service Bus** (Standard): one topic for the events and one subscription per consuming service (Rides, Registrations, Notifications) |
| Secrets (sign-in key, e-mail, push keys, database password) | **Key Vault**, never in GitHub |
| Logs | **Log Analytics**, capped at 0.15 GB a day (inside the 5 GB a month Azure gives free) |
| Images | GitHub's container registry (ghcr.io), free, so no Azure registry to pay for |

The design doesn't change:

- Every service is still deployed on its own, and the services still talk to each other over REST.
- The broker still carries only registrations and notifications, through each service's outbox.
- The services sign in to Service Bus with their Azure identity, so there is no broker password to keep or
  leak.
- The database only accepts connections from inside Azure.

Docker compose and the server setup (`deploy/server/`) keep using RabbitMQ. A service uses Service Bus only
when `ServiceBus__FullyQualifiedNamespace` is set, as it is on Azure.

## What it costs

| Part | Cost |
|---|---|
| Website (Static Web Apps Free) | free |
| Gateway and services (Container Apps) | free up to about 200 service-hours a month: 180,000 vCPU-seconds and 360,000 GiB-seconds. All nine wake together, run while anyone uses the site, and stop about 5 minutes after the last request (Notifications after 15). Past that, roughly 2–3 US cents per busy service per hour |
| Database (PostgreSQL B1ms, 32 GB) | free for the first 12 months on a new Azure free account. After that, about 15–20 US dollars a month |
| Broker (Service Bus Standard) | about 10 US dollars a month. Topics, which give each service its own subscription, need Standard; Basic has only queues |
| Key Vault, logs | a few cents |

So expect about **10 US dollars a month in the first year** and **25–30 after**. Step 1 sets a budget alert,
so nothing surprises you.

## What changes compared with Render

- **Waking up is somewhat faster:** about 30–60 seconds, instead of 1–2 minutes. The first visit after a quiet
  spell starts every service at once, and they stay awake together while anyone uses the site. An SOS sent
  while everything sleeps is stored at once and goes out when the services are awake.
- **SOS and registrations don't wait for a visitor.** A message waiting in a service's subscription starts
  that service, even when nobody has the site open.
- **No sleeping database.** Neon's free database also paused when idle.
- **Everyone stays signed in** if you copy Render's sign-in key (`Jwt__SigningKey`) when the setup asks for it.

## Step 1: an Azure account and a budget alert, about 10 minutes

1. Open [azure.microsoft.com/free](https://azure.microsoft.com/free) and sign up with a Microsoft account.
   - Azure asks for a card to check who you are.
   - The free account includes the database for 12 months.
   - When the 30-day trial ends, move to **Pay-As-You-Go** when Azure asks, or the services stop.
2. In the [Azure portal](https://portal.azure.com), search for **Budgets** and choose **Add**:
   - Name it `bbgmotorrad` and set the amount to **15** (US dollars a month).
   - Add alerts at 80% and 100% to your e-mail.

## Step 2: a GitHub token for the images, about 2 minutes

The images go to GitHub's registry. Azure needs a read-only token to download them.

1. In GitHub open **Settings → Developer settings → Personal access tokens → Tokens (classic) →
   Generate new token (classic)**.
2. Fill it in:
   - Note: `bbgmotorrad azure`
   - Expiration: **No expiration**
   - Tick only **read:packages**
3. Generate it and keep the page open; step 3 asks for it. Don't paste it anywhere else.

## Step 3: the one-time setup in Cloud Shell, about 10 minutes

1. Open [shell.azure.com](https://shell.azure.com) and choose **Bash**. If it asks about storage, choose
   **No storage account required**.
2. Have these ready from the Render dashboard (environment group **bbgmotorrad-secrets**, plus the
   **bbgmotorrad-notifications** service for e-mail):
   - `DATABASE_URL`: the current (Neon) database. It's only used to copy the data on moving day.
   - `Bootstrap__AdminEmails__0`, and `__1`, `__2`... if you have several admins: enter them together, separated by commas
   - `Jwt__SigningKey`, from any service's **Environment** page
   - `Push__WebPush__PublicKey`, `Push__WebPush__PrivateKey` and `Push__WebPush__Subject`
   - The `Email__*` settings, `Push__Fcm__ProjectId` and the `Push__Apns__*` settings, if you set them.
     For the Firebase service account JSON and the APNs `.p8` key, upload the file first with Cloud Shell's
     **Manage files → Upload**, then give its name when asked.
3. Paste:

   ```bash
   curl -fsSLO https://raw.githubusercontent.com/arijit54/Anthropic-BBG_Motorrad-Website/main/deploy/azure/setup.sh
   bash setup.sh
   ```

   Passwords and keys are hidden while you type, and Enter skips anything you don't use. In the resource group
   `bbgmotorrad`, in Central India, the script makes:
   - the Key Vault, with your values plus a database password and the services' secrets it generates itself
   - the services' identity, allowed to read the vault and to use Service Bus
   - a sign-in for GitHub Actions, without a password. GitHub proves the run comes from this repository's `main`
     branch, and the sign-in can change only this resource group.
4. At the end it prints five lines like `AZURE_CLIENT_ID  1a2b...`. Keep them for step 4.

Running the script again is safe. It keeps secrets already set unless you type a new value.

## Step 4: tell GitHub, then deploy, about 20 minutes

1. In the repository open **Settings → Secrets and variables → Actions → Variables** and add the five lines as
   **repository variables**: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`,
   `AZURE_RESOURCE_GROUP` and `AZURE_KEY_VAULT`. They are names, not passwords.
2. Add the footer's contact details as variables too, with the same values as on Render's `bbgmotorrad`
   static site. Leave out any you don't use:
   - `CLUB_EMAIL`, `CLUB_PHONE`, `CLUB_WHATSAPP`
   - `CLUB_INSTAGRAM`, `CLUB_FACEBOOK`, `CLUB_YOUTUBE`
   - `ACCOUNT_EMAILS` (`true` once e-mail works)
3. Open **Actions → Azure → Run workflow**. The first run takes about 20 minutes, most of it creating the
   database. It builds the nine images, creates everything in Azure and uploads the website.
4. When it's green, open the run. Its summary lists:
   - the **website** address, `https://<name>.azurestaticapps.net`
   - the **gateway** address, `https://bbgmotorrad-gateway.<...>.azurecontainerapps.io/`

The Azure site now works, but with an empty database: it's a dress rehearsal, so sign up and click around if
you like. Render keeps running on Neon and CloudAMQP, untouched. From now on every push to `main` deploys to
Azure by itself.

## Step 5: moving day, about 30 minutes

Pick a quiet hour. Then:

1. **Stop the old services.** In Render, open each of the nine web services (the gateway and the eight
   services) and choose **Settings → Suspend**. Keep the `bbgmotorrad` static site. Nothing new can reach Neon
   from now on.
2. **Copy the data.** Open **Actions → Azure – copy the data in → Run workflow** and type `COPY`.
   - The workflow replaces everything in the Azure database with Neon's data, then restarts the services.
   - Neon is only read.
   - The log lists each service's schema and how many tables it copied.
3. **Check:** open the Azure website, sign in, and look at the rides and the gallery.
4. **Point the old address at Azure.** The iPhone Home Screen app and old links open
   `bbgmotorrad.onrender.com`. Render's static site is free and never sleeps, so keep it and point it at Azure:
   - In Render open the **bbgmotorrad** static site → **Environment**.
   - Set `GATEWAY_URL` to the Azure gateway address, with the trailing `/`, and save. It redeploys by itself.
   - Set the same address in `render.yaml`, or a later Blueprint sync puts the old one back.
   - The Azure gateway already accepts calls from that address.
5. **The Android app.** `.github/workflows/android-apk.yml` builds for the Azure gateway unless a repository
   variable `GATEWAY_URL` says otherwise, so if you have that variable, change it too. Then run
   **Actions → android-apk** with a version higher than the latest release. Riders get it through the in-app
   update, which comes from GitHub and so works while Render is off.

If something is wrong, resume Render's services and set the static site's `GATEWAY_URL` back. Neon still has
everything as it was before moving day. Once a week or two has gone well:

- delete Render's nine services, and the static site too if everyone uses the new address
- delete the Neon project and the CloudAMQP instance
- delete the `import-database-url` secret: `az keyvault secret delete --vault-name <AZURE_KEY_VAULT> --name import-database-url`.
  The next deployment then removes the copy job.

## Your own domain (optional)

**The website.**

1. Add the repository variable `WEBSITE_DOMAINS` = `www.bbgmotorrad.com,bbgmotorrad.com` and run **Actions →
   Azure**. The first is used in links the services send; the gateway accepts calls from all of them.
2. At the domain's DNS (GoDaddy), add a `CNAME` record named `www` with the Static Web App's Azure address
   (`<name>.azurestaticapps.net`).
3. A few minutes later, in Cloud Shell (the certificate is free and automatic):

   ```bash
   az staticwebapp hostname set -g bbgmotorrad -n bbgmotorrad --hostname www.bbgmotorrad.com
   ```

4. In GoDaddy, forward the bare `bbgmotorrad.com` to `https://www.bbgmotorrad.com` (permanent, no masking).

**The gateway (`api.bbgmotorrad.com`), in Cloud Shell.**

1. Add the domain to the gateway and see which DNS records to create:

   ```bash
   az containerapp hostname add -g bbgmotorrad -n bbgmotorrad-gateway --hostname api.bbgmotorrad.com
   ```

   Create the `CNAME` (to the gateway's Azure address) and the `asuid.api` `TXT` record it asks for.
2. Once the records are in place, get a free certificate:

   ```bash
   az containerapp hostname bind -g bbgmotorrad -n bbgmotorrad-gateway --hostname api.bbgmotorrad.com \
     --environment bbgmotorrad-env --validation-method CNAME
   az containerapp env certificate list -g bbgmotorrad -n bbgmotorrad-env --managed-certificates-only --query '[].name' -o tsv
   ```

3. Straight away, add the repository variables `GATEWAY_DOMAIN` (`api.bbgmotorrad.com`) and
   `GATEWAY_CERTIFICATE` (the name printed above). Until they are set, each deployment removes the domain again.
4. `GATEWAY_URL` can then be `https://api.bbgmotorrad.com/`. That's what the app is built for when no variable
   is set, so a future move needs only a DNS change.

## Changing a secret later

In Cloud Shell, either run `bash setup.sh` again, or set a single secret:

```bash
az keyvault secret set --vault-name <AZURE_KEY_VAULT> --name email-smtp-password --value '...'
```

Then run **Actions → Azure → Run workflow**. Services pick up a changed value within 30 minutes by
themselves. A setting that was skipped before, such as e-mail, takes effect only after that workflow run.

| Key Vault secret | Setting |
|---|---|
| `jwt-signing-key`, `admin-email` | `Jwt__SigningKey`, `Bootstrap__AdminEmails__0` (several admins separated by commas) |
| | Riders added to `admin-email` after they signed up become captains when Identity next starts; they sign out and in again to see it. To remove a captain, use **Manage riders** in the app; they stay a rider even while still on the list |
| `postgres-admin-password` | the database password (made by the setup; the deployment hands it to the database and the services) |
| `client-secret-registrations`, `-notifications`, `-tracking`, `-gear` | each service's `ServiceAuth__ClientSecret` (made by the setup) |
| `email-provider`, `email-smtp-host`, `email-smtp-port`, `email-smtp-username`, `email-smtp-password`, `email-from-address` | `Email__*` |
| `webpush-public-key`, `webpush-private-key`, `webpush-subject` | `Push__WebPush__*` |
| `fcm-project-id`, `fcm-service-account-json` | `Push__Fcm__*` |
| `apns-key-id`, `apns-team-id`, `apns-private-key` | `Push__Apns__*` |
| `import-database-url` | the old database, for moving day only |
| `ghcr-token` | the GitHub token Azure downloads the images with |

## When something goes wrong

| What you see | What to do |
|---|---|
| The Azure workflow is skipped | The `AZURE_CLIENT_ID` variable is missing (step 4) |
| "AADSTS700213" or "AADSTS70021: No matching federated identity record" | The run wasn't from `main`, the repository was renamed, or the sign-in was made by an older version of the setup: download `setup.sh` again (step 3) and run it. After a rename, use `REPO=owner/name bash setup.sh` |
| The deployment fails on the database with "SkuNotAvailable", "location is restricted" or "no capacity" | Your subscription can't get this database size in that region; see *Choosing another region* below |
| A service shows "ImagePullBackOff" or "unauthorized" | The `ghcr-token` is missing or expired: make a new one (step 2), set it, then run the workflow |
| A log says "Unauthorized" or "Manage,EntityRead claims required" for Service Bus | The services' identity lacks its role: run `bash setup.sh` again, wait 10 minutes, then restart the service |
| The website loads but nothing signs in | Open the gateway's address with `health/live` added. If that fails, look at the gateway's logs |
| The copy workflow says the job doesn't exist | `import-database-url` was skipped in the setup: run `bash setup.sh` again, then the Azure workflow, then the copy |
| Any service's logs | Azure portal → the Container App → **Log stream**, or in Cloud Shell: `az containerapp logs show -g bbgmotorrad -n bbgmotorrad-identity --follow` |

### Choosing another region

1. In Cloud Shell, find a region that really gives your subscription the database. Azure's own list
   (`az postgres flexible-server list-skus`) shows sizes it then refuses, so this script tries several regions at
   once with empty test servers, and removes them again:

   ```bash
   curl -fsSLO https://raw.githubusercontent.com/arijit54/Anthropic-BBG_Motorrad-Website/main/deploy/azure/find-database-region.sh
   bash find-database-region.sh
   ```

   Move everything to the region it names, not just the database, so the services stay next to it. If none
   works, ask Azure for access: portal → **Help + support → Create a support request**, issue type **Service and
   subscription limits (quotas)**, quota type **Azure Database for PostgreSQL flexible server**.
2. Remove what the failed attempt made in the old region. **Only do this before moving day**, while the Azure
   database is still empty. The Key Vault (your secrets), the services' identity and the website stay.

   ```bash
   G=bbgmotorrad
   for a in $(az containerapp list -g $G --query '[].name' -o tsv); do az containerapp delete -g $G -n $a --yes; done
   for j in $(az containerapp job list -g $G --query '[].name' -o tsv); do az containerapp job delete -g $G -n $j --yes; done
   for d in $(az postgres flexible-server list -g $G --query '[].name' -o tsv); do az postgres flexible-server delete -g $G -n $d --yes; done
   for b in $(az servicebus namespace list -g $G --query '[].name' -o tsv); do az servicebus namespace delete -g $G -n $b; done
   for e in $(az containerapp env list -g $G --query '[].name' -o tsv); do az containerapp env delete -g $G -n $e --yes; done
   for l in $(az monitor log-analytics workspace list -g $G --query '[].name' -o tsv); do az monitor log-analytics workspace delete -g $G -n $l --force true --yes; done
   az resource list -g $G --query '[].{name:name, type:type, region:location}' -o table
   ```

3. Add the repository variable `AZURE_LOCATION` with the region the script named, and run the **Azure**
   workflow again.
