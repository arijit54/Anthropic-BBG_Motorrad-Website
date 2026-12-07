#!/usr/bin/env bash
# Dump every service's database (one file each) and keep the last 14 days.
#   deploy/server/backup.sh [folder]      default folder: ~/bbg-backups
# install.sh runs it every night at 03:15. Copy the folder off the server now and then:
# a backup on the same disk does not survive losing the server.
set -euo pipefail
root="$(cd "$(dirname "$0")/../.." && pwd)"
dest="${1:-$HOME/bbg-backups}"
stamp="$(date +%Y-%m-%d_%H%M)"
mkdir -p "$dest"
for db in identity members rides registrations notifications tracking community gear; do
  "$root/deploy/server/compose.sh" exec -T "$db-db" pg_dump -U bbg -Fc "$db" > "$dest/$db-$stamp.dump.tmp"
  mv "$dest/$db-$stamp.dump.tmp" "$dest/$db-$stamp.dump"
done
find "$dest" -name '*.dump' -mtime +14 -delete
echo "Backed up to $dest ($stamp)"
