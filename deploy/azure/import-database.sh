# Copies BBG Motorrad's data from the previous database (SOURCE_URL, e.g. Neon) into the Azure database
# (TARGET_URL). Runs as the Container Apps job bbgmotorrad-import, started by .github/workflows/azure-import.yml.
# Each service keeps its tables in its own schema; those schemas are replaced whole in the Azure database
# (tables the services made there on their first start are dropped first). The source is only read.
set -euo pipefail
schemas="identity members rides registrations notifications tracking community gear"

# Accept what the services accept: a pasted snippet around the URL. Read Neon directly, not through its
# connection pooler, which pg_dump does not work reliably with.
SOURCE_URL="$(printf '%s' "$SOURCE_URL" | grep -oE "postgres(ql)?://[^\"'[:space:]]+" | head -1)" || { echo "import-database-url is not a postgresql:// address"; exit 1; }
SOURCE_URL="${SOURCE_URL/-pooler./.}"

# Stop here, with the database's own message, if either one can't be reached.
psql "$SOURCE_URL" -Atc "select 1" >/dev/null
psql "$TARGET_URL" -Atc "select 1" >/dev/null

found=""
for s in $schemas; do
  if [ "$(psql "$SOURCE_URL" -Atc "select count(*) from pg_namespace where nspname = '$s'")" = "1" ]; then found="$found $s"; fi
done
if [ -z "$found" ]; then echo "The source database has none of the schemas:$schemas"; exit 1; fi
echo "Copying:$found"

# Read everything first; the Azure tables are only touched once the whole copy is in hand.
work="$(mktemp -d)"
args=""
for s in $found; do args="$args --schema=$s"; done
# shellcheck disable=SC2086
pg_dump "$SOURCE_URL" --no-owner --no-privileges $args --file="$work/data.sql"
echo "Read $(du -h "$work/data.sql" | cut -f1) from the source"

# Replace in one transaction: either all of it succeeds, or the Azure database stays as it was.
{
  echo "set client_min_messages = warning;"
  for s in $found; do echo "drop schema if exists \"$s\" cascade;"; done
} >"$work/clear.sql"
psql "$TARGET_URL" -v ON_ERROR_STOP=1 -q --single-transaction -f "$work/clear.sql" -f "$work/data.sql" >/dev/null
rm -rf "$work"

# Compare every table's row count.
different=0
for s in $found; do
  tables=0; rows=0
  while IFS= read -r t; do
    [ -n "$t" ] || continue
    before="$(psql "$SOURCE_URL" -Atc "select count(*) from \"$s\".\"$t\"" </dev/null)"
    after="$(psql "$TARGET_URL" -Atc "select count(*) from \"$s\".\"$t\"" </dev/null)"
    tables=$((tables + 1)); rows=$((rows + after))
    if [ "$before" != "$after" ]; then different=1; echo "DIFFERENT $s.$t: $before rows in the source, $after copied"; fi
  done < <(psql "$SOURCE_URL" -Atc "select tablename from pg_tables where schemaname = '$s' order by 1")
  echo "$s: $tables tables, $rows rows"
done
if [ "$different" = 0 ]; then echo "Every table has the same number of rows as the source."
else echo "Some counts differ: the old site was still writing during the copy. Suspend it and copy again."; fi
echo "Copied. Restart the services so they reconnect (the workflow does this)."
