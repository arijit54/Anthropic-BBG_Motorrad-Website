#!/usr/bin/env bash
# docker compose with the server overrides. Run from anywhere:
#   deploy/server/compose.sh up -d --build     start or update everything
#   deploy/server/compose.sh ps                what is running
#   deploy/server/compose.sh logs -f gateway   follow one service's log
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
exec docker compose --project-directory "$root" -f "$root/docker-compose.yml" -f "$root/deploy/server/compose.yml" "$@"
