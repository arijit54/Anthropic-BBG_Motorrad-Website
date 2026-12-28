# Putting BBG Motorrad online with Azure

This moves the website, the gateway and the eight services from Render to Microsoft Azure. The database
(Neon) and the message broker (CloudAMQP) stay where they are, so no data is moved and everyone's rides,
photos and accounts are there on day one.

Everything is done in a browser: Azure's Cloud Shell runs the one-time setup, and GitHub Actions deploys
every push to `main` from then on.

| What | Where on Azure | Why |
|---|---|---|
| The website | **Static Web Apps**, Free plan | Free, with HTTPS and your own domain |
| The gateway and the eight services | **Container Apps**, one app each, in one environment | Each service stops when idle and starts on its next request; a monthly free allowance covers light use |
| Secrets (database, broker, e-mail, push keys) | **Key Vault** | Stored once, read by the services; never in GitHub |
| Logs | **Log Analytics**, capped at 0.15 GB a day | Inside the 5 GB a month Azure gives free |
| Images | GitHub's container registry (ghcr.io) | Free, so no Azure registry to pay for |

The design doesn't change. Every service is still deployed on its own and the services still talk to each
other over REST, with the broker carrying only registrations and notifications. One thing improves: only the
gateway is on the internet now. The other services can only be reached from inside the Container Apps
environment.

## What changes compared with Render

- **Waking up is faster.** An idle service starts in about 10–30 seconds instead of 1–2 minutes. Each
  service wakes on its own when it's needed and stops 5 minutes after its last request.
- **SOS and registrations don't wait for a visitor.** When a message lands in the Rides, Registrations or
  Notifications queue, Azure starts that service, even if nobody has the site open.
- **No 750-hour monthly limit.** Azure bills by the second instead. Each month's free allowance is
  180,000 vCPU-seconds and 360,000 GiB-seconds, which is about **200 hours of one service being awake**.
  - A club's normal use, where services wake for a few minutes at a time, fits in that.
  - Past the allowance, a busy service costs roughly 2–3 US cents an hour. An awake but idle one costs less
    than 1 cent an hour. Prices vary a little by region.
  - Set a budget alert (step 1), so you hear about it long before it matters.
- **Everyone signs in once more**, unless you copy Render's sign-in key (`Jwt__SigningKey`) when the setup
  asks for it.

## Step 1: an Azure account and a budget alert, about 10 minutes

1. Open [azure.microsoft.com/free](https://azure.microsoft.com/free) and sign up with a Microsoft account.
   - Azure asks for a card to check who you are; the free account does not charge it.
   - The 30-day trial credit doesn't matter here: Container Apps' and Static Web Apps' free allowances last
     every month.
   - When the trial ends, Azure asks you to move to **Pay-As-You-Go**. Accept, or the services stop. You still
     pay only for use above the free allowances.
2. In the [Azure portal](https://portal.azure.com), search for **Budgets** and create one:
   - Choose **Add**, name it `bbgmotorrad` and set the amount to **5** (US dollars a month).
   - Add an alert at 50% to your e-mail.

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
2. Have these ready, copied from the Render dashboard. Open the environment group **bbgmotorrad-secrets**,
   and the **bbgmotorrad-notifications** service for the e-mail settings.
   - `DATABASE_URL`
   - `RabbitMq__Uri`
   - `Bootstrap__AdminEmails__0`
   - `Jwt__SigningKey`, from any service's **Environment** page
   - `Push__WebPush__PublicKey`, `Push__WebPush__PrivateKey` and `Push__WebPush__Subject`
   - The `Email__*` settings, if you set them
   - `Push__Fcm__ProjectId` and `Push__Apns__*`, if you set them. For the Firebase service account JSON and
     the APNs `.p8` key, upload the file first with Cloud Shell's **Manage files → Upload**, then give its
     name when asked.
3. Paste:

   ```bash
   curl -fsSLO https://raw.githubusercontent.com/arijit54/Anthropic-BBG_Motorrad-Website/main/deploy/azure/setup.sh
   bash setup.sh
   ```

   The script asks for each value. Passwords and keys are hidden while you type. Press Enter to skip anything
   you don't use. It makes the resource group `bbgmotorrad` in Southeast Asia (Singapore, next to Neon and
   CloudAMQP), plus:
   - the Key Vault and the secrets in it
   - the identity the services read the vault with
   - a sign-in for GitHub Actions. This sign-in has no password: GitHub proves the run comes from this
     repository's `main` branch, and it can only change the `bbgmotorrad` resource group.
4. At the end it prints five lines like `AZURE_CLIENT_ID  1a2b...`. Keep them for step 4.

Running the script again is safe. It keeps the secrets already set unless you type a new value.

## Step 4: tell GitHub, then deploy, about 15 minutes

1. In the repository open **Settings → Secrets and variables → Actions → Variables** and add each of the
   five lines as a **repository variable**: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`,
   `AZURE_RESOURCE_GROUP` and `AZURE_KEY_VAULT`. They are names, not passwords.
2. Add the footer's contact details as variables too, using the same values as on Render's `bbgmotorrad`
   static site. Leave out any you don't use:
   - `CLUB_EMAIL`, `CLUB_PHONE`, `CLUB_WHATSAPP`
   - `CLUB_INSTAGRAM`, `CLUB_FACEBOOK`, `CLUB_YOUTUBE`
   - `ACCOUNT_EMAILS` (`true` once e-mail works)
3. Open **Actions → Azure → Run workflow**. The first run takes about 15 minutes:
   - it builds the nine images
   - it creates everything in Azure
   - it uploads the website
4. When it's green, open the run. Its summary lists the **website** address (`https://<name>.azurestaticapps.net`)
   and the **gateway** address (`https://bbgmotorrad-gateway.<...>.azurecontainerapps.io/`).
5. Open the website and sign in. The first page can take up to half a minute while the services start.

From now on every push to `main` deploys by itself.

## Step 5: move everyone over

The apps and links people already have still point at Render. Move them in this order:

1. **The Android app.** Add the repository variable `GATEWAY_URL` with the gateway address from step 4,
   including the trailing `/`. Then run **Actions → android-apk** with a new version (for example 1.13). Riders
   get it through the in-app update, and from then on the app talks to Azure.
2. **The old website address and the iPhone Home Screen app.** People open `bbgmotorrad.onrender.com` from
   their Home Screen and old links. Render's static site is free and never sleeps, so keep it running and point
   it at Azure:
   - In Render open the **bbgmotorrad** static site → **Environment**.
   - Set `GATEWAY_URL` to the Azure gateway address and save. It redeploys by itself.
   - The Azure gateway already accepts that address.
3. **Render's services.** Once the Android update is out and the site works through Azure, open each of
   Render's nine web services (the gateway and the eight services) → **Settings → Suspend**. Keep the
   `bbgmotorrad` static site. Don't run both sets of services for long: they share the database and the
   queues.

If something goes wrong, resume Render's services and set the static site's `GATEWAY_URL` back. Nothing in
the database changes either way.

## Your own domain (optional)

**The website.**

1. In the Azure portal open the **bbgmotorrad** Static Web App → **Custom domains → Add**. Follow its steps:
   - a `CNAME` record for `www`
   - a `TXT` record, then an `ALIAS` or `A` record, for the bare domain
2. Add the repository variable `WEBSITE_DOMAINS`, e.g. `bbgmotorrad.com,www.bbgmotorrad.com`. The first is
   used in e-mail links, and the gateway accepts calls from all of them.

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
4. `GATEWAY_URL` can then be `https://api.bbgmotorrad.com/`. That's the address the app is built for when no
   variable is set, so the next move to another host only needs a DNS change.

## Changing a secret later

In Cloud Shell, either run `bash setup.sh` again, or set a single secret:

```bash
az keyvault secret set --vault-name <AZURE_KEY_VAULT> --name email-smtp-password --value '...'
```

Then run **Actions → Azure → Run workflow**. Services pick up changed values within 30 minutes by themselves.
A setting that was skipped before, such as e-mail, needs that workflow run before it takes effect.

| Key Vault secret | Setting |
|---|---|
| `database-url`, `rabbitmq-uri` | `DATABASE_URL`, `RabbitMq__Uri` |
| `jwt-signing-key`, `admin-email` | `Jwt__SigningKey`, `Bootstrap__AdminEmails__0` |
| `client-secret-registrations`, `-notifications`, `-tracking`, `-gear` | each service's `ServiceAuth__ClientSecret` (made by the setup) |
| `email-provider`, `email-smtp-host`, `email-smtp-port`, `email-smtp-username`, `email-smtp-password`, `email-from-address` | `Email__*` |
| `webpush-public-key`, `webpush-private-key`, `webpush-subject` | `Push__WebPush__*` |
| `fcm-project-id`, `fcm-service-account-json` | `Push__Fcm__*` |
| `apns-key-id`, `apns-team-id`, `apns-private-key` | `Push__Apns__*` |
| `ghcr-token` | the GitHub token Azure downloads the images with |

## When something goes wrong

| What you see | What to do |
|---|---|
| The Azure workflow is skipped | The `AZURE_CLIENT_ID` variable is missing (step 4) |
| "AADSTS70021: No matching federated identity record" | The run wasn't from `main`, or the repository was renamed: run the setup again with `REPO=owner/name bash setup.sh` |
| A service shows "ImagePullBackOff" or "unauthorized" | The `ghcr-token` is missing or expired: make a new one (step 2) and set it, then run the workflow |
| The website loads but nothing signs in | Open the gateway's address with `/health/live` added. If that fails, look at the gateway's logs |
| Any service's logs | Azure portal → the Container App → **Log stream**, or in Cloud Shell: `az containerapp logs show -g bbgmotorrad -n bbgmotorrad-identity --follow` |
| "password authentication failed" in a log | The database URL was copied as `********`: reveal it in Neon or Render and set `database-url` again |
