#!/usr/bin/env bash
# Finds a region where Azure really gives this subscription the small database (B1ms). Azure's own list of
# sizes is not a guarantee, so this tries: it creates an empty test server in every region below at the same
# time, reports which ones worked, and removes them all. Run it in Azure Cloud Shell (docs/DEPLOY-AZURE.md).
#
# Everything it makes is in its own resource group (bbgmotorrad-dbtest), deleted at the end; the club's own
# resource group is not touched. The test servers exist for minutes, so the cost is at most a few cents.
set -uo pipefail

TEST_RG=bbgmotorrad-dbtest
# Nearest to India first.
REGIONS="${REGIONS:-centralindia southeastasia uaenorth malaysiawest indonesiacentral eastasia koreacentral japaneast}"

if [ "$(az group exists --name "$TEST_RG")" != "false" ]; then
  echo "The test group $TEST_RG already exists (or you are not signed in). If an earlier run left it, remove it with:"
  echo "  az group delete --name $TEST_RG --yes"
  exit 1
fi
results="$(mktemp -d)"
cleanup() {
  trap - EXIT INT TERM
  echo; echo "Removing the test servers (this goes on in the background)"
  az group delete --name "$TEST_RG" --yes --no-wait
  rm -rf "$results"
}
trap cleanup EXIT
trap 'exit 130' INT TERM
az group create --name "$TEST_RG" --location southeastasia --output none || exit 1

try() {
  local region="$1" out="$results/$1"
  if az postgres flexible-server create --resource-group "$TEST_RG" --location "$region" \
      --name "bbgtest-$region-$(openssl rand -hex 4)" --tier Burstable --sku-name Standard_B1ms \
      --version 17 --storage-size 32 --public-access None --yes \
      --admin-user bbgtest --admin-password "Bbg$(openssl rand -hex 20)Z" \
      --only-show-errors --output none >"$out.log" 2>&1; then
    echo WORKS >"$out"
  else
    echo "refused: $(grep -oE 'SkuNotAvailable|[A-Za-z]*Restricted[A-Za-z]*|[A-Za-z]*Capacity[A-Za-z]*|[A-Za-z]*Quota[A-Za-z]*' "$out.log" | head -1)" >"$out"
    [ "$(cat "$out")" != "refused: " ] || echo "refused: $(tr '\n' ' ' <"$out.log" | cut -c1-200)" >"$out"
  fi
  echo "  $region: $(cat "$out")"
}

echo "Trying these regions at the same time; it takes 5 to 10 minutes. Keep this window open."
for region in $REGIONS; do try "$region" & done
wait

echo; echo "Result, nearest to India first:"
best=""
for region in $REGIONS; do
  echo "  $region: $(cat "$results/$region")"
  if [ -z "$best" ] && [ "$(cat "$results/$region")" = WORKS ]; then best="$region"; fi
done
echo
if [ -n "$best" ]; then echo "Use this region: AZURE_LOCATION = $best"
else echo "None of these regions gave the database size. See the guide for asking Azure for access."; fi
