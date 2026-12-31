#!/usr/bin/env bash
# The changes for a release, one "- line" each: what was typed for it, else the lines of WHATS-NEW.md that weren't
# there at the last release.   whats-new.sh "typed notes" "tag of the last release, or empty"
set -euo pipefail
typed="$1"; last="$2"; file="$(dirname "$0")/../WHATS-NEW.md"
lines() { sed -n 's/\r$//; s/^[[:space:]]*[-*•][[:space:]]*\(.*[^[:space:]]\)[[:space:]]*$/- \1/p'; }

if [ -n "${typed//[[:space:]]/}" ]; then
  # Without bullets every sentence line is one change.
  printf '%s\n' "$typed" | sed 's/\r$//; s/^[[:space:]]*\([-*•][[:space:]]*\)\{0,1\}/- /' | grep -v '^- *$'
  exit
fi
before="$(mktemp)"; trap 'rm -f "$before"' EXIT
if [ -n "$last" ]; then git show "$last:WHATS-NEW.md" 2>/dev/null | lines > "$before" || true; fi
new="$(lines < "$file" | grep -vxFf "$before" || true)"
printf '%s\n' "${new:-- Improvements and fixes.}"
