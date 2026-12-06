#!/usr/bin/env bash
# Pull the latest code and rebuild what changed. Databases and their data are kept.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
git -C "$root" pull --ff-only
"$root/deploy/server/compose.sh" up -d --build --remove-orphans
docker image prune -f >/dev/null
"$root/deploy/server/compose.sh" ps
