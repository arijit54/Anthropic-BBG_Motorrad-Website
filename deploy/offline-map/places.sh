#!/usr/bin/env bash
# Fuel, medical help, repair, food and places to stay, from OpenStreetMap (© contributors, ODbL) by way of Geofabrik's
# daily country files, cut into small squares so a phone fetches only those its ride passes through.
#   places.sh OUTPUT_DIRECTORY [country, as Geofabrik names it in Asia ...]
set -euo pipefail
out="$1"; shift
here="$(cd "$(dirname "$0")" && pwd)"
[ $# -gt 0 ] || set -- india nepal bhutan
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT

for country in "$@"; do
  curl -fsSL --retry 3 -o "$work/all.osm.pbf" "https://download.geofabrik.de/asia/$country-latest.osm.pbf"
  osmium tags-filter --overwrite -o "$work/$country.osm.pbf" "$work/all.osm.pbf" \
    nwr/amenity=fuel,hospital,clinic,doctors,pharmacy,restaurant,cafe,fast_food,food_court \
    nwr/shop=motorcycle,motorcycle_repair,car_repair,tyres \
    nwr/tourism=hotel,guest_house,hostel,motel,camp_site,alpine_hut,wilderness_hut,chalet
  osmium export --overwrite -f geojsonseq -o "$work/$country.geojsonseq" "$work/$country.osm.pbf"
done
rm -f "$work/all.osm.pbf"
python3 "$here/places.py" "$out" "$work"/*.geojsonseq
