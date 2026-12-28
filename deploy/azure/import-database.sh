# Copies BBG Motorrad's data from the previous database (SOURCE_URL, e.g. Neon) into the Azure database
# (TARGET_URL). Runs as the Container Apps job bbgmotorrad-import, started by .github/workflows/azure-import.yml.
# Each service keeps its tables in its own schema; those schemas are replaced whole in the Azure database
# (tables the services made there on their first start are dropped first). The source is only read.
set -euo pipefail
schemas="identity members rides registrations notifications tracking community gear"

# Stop here, with the database's own message, if either one can't be reached.
psql "$SOURCE_URL" -Atc "select 1" >/dev/null
psql "$TARGET_URL" -Atc "select 1" >/dev/null

found=""
for s in $schemas; do
  if [ "$(psql "$SOURCE_URL" -Atc "select count(*) from pg_namespace where nspname = '$s'")" = "1" ]; then found="$found $s"; fi
done
if [ -z "$found" ]; then echo "The source database has none of the schemas:$schemas"; exit 1; fi
echo "Copying:$found"

for s in $found; do psql "$TARGET_URL" -v ON_ERROR_STOP=1 -qc "set client_min_messages = warning; drop schema if exists \"$s\" cascade"; done

args=""
for s in $found; do args="$args --schema=$s"; done
# shellcheck disable=SC2086
pg_dump "$SOURCE_URL" --no-owner --no-privileges $args | psql "$TARGET_URL" -v ON_ERROR_STOP=1 -q >/dev/null

for s in $found; do
  echo "$s: $(psql "$TARGET_URL" -Atc "select count(*) from information_schema.tables where table_schema = '$s'") tables"
done
echo "Copied. Restart the services so they reconnect (the workflow does this)."
