# The offline map

Riders tap **Download for offline** on their ride and get a detailed map along its route, for trails without signal. It works the
same in the Android app and on iPhone (the Home Screen app).

## Switch it on (once)

GitHub → **Actions** → **offline-map** → **Run workflow**. It makes a storage account in Azure, cuts India, Nepal and Bhutan out of the
free worldwide OpenStreetMap build by [Protomaps](https://docs.protomaps.com/basemaps/downloads), and puts it in the storage account.
The button appears on rides by itself once it has finished; no other setting is needed.

If it says Azure storage isn't switched on, run this in [Azure Cloud Shell](https://shell.azure.com), then run the workflow again:

    az provider register --namespace Microsoft.Storage --wait

Run it again every few months to get newer roads. Maps already on phones stay as they are.

## What it costs

| | Size | Price (UAE North, December 2026) |
|---|---|---|
| The map | about 5.5 GB | about ₹10 a month |
| The previous version, kept until the next run | about 5.5 GB | about ₹10 a month |
| Downloads | a few MB to a few tens of MB per rider and ride | the first 100 GB a month are free |

## Switch it off

Delete the storage account `bbgmaps…` in the Azure portal. The download button disappears; maps on phones keep working.

## Development

`deploy/offline-map/sample.pmtiles` covers the hills around Zuluk (88.70 to 88.84 E, 27.18 to 27.32 N). Serve it with range requests and CORS next to a
`current.json` holding `{"file": "sample.pmtiles"}`, and give the gateway its address in `OfflineMap__Url`.
Map data © OpenStreetMap contributors, [ODbL](https://www.openstreetmap.org/copyright).
