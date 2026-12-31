#!/usr/bin/env bash
# Cuts the club's offline map out of the newest free worldwide OpenStreetMap build by Protomaps
# (https://docs.protomaps.com/basemaps/downloads, data © OpenStreetMap contributors, ODbL).
# It reads only the parts it needs over the network, never the whole 120 GB file.
#   extract.sh OUTPUT "west,south,east,north" MAXZOOM [more options for pmtiles, e.g. --dry-run]
set -euo pipefail
out="$1" bbox="$2" zoom="$3"; shift 3

build=""
for days in 1 2 3 4 5 6 7; do   # a build appears every day; the newest finished one wins
  candidate="https://build.protomaps.com/$(date -u -d "-$days day" +%Y%m%d).pmtiles"
  if curl -fsSI --max-time 20 "$candidate" >/dev/null 2>&1; then build="$candidate"; break; fi
done
[ -n "$build" ] || { echo "::error::No map build found at build.protomaps.com in the last 7 days. Try again tomorrow."; exit 1; }
echo "Map data: $build" >&2
pmtiles extract "$build" "$out" --bbox="$bbox" --maxzoom="$zoom" "$@"
