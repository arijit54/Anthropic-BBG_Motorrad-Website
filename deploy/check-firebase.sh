#!/usr/bin/env bash
# Checks the Android app's Firebase settings before a release is built, because a wrong one only shows up on a
# rider's phone, as SOS alerts that can't be turned on. Nothing is created in the Firebase project.
#   FIREBASE_PROJECT_ID, FIREBASE_APP_ID, FIREBASE_API_KEY, FIREBASE_SENDER_ID   from google-services.json
set -euo pipefail
fail() { echo "::error::$1 Copy it again from google-services.json (Settings > Secrets and variables > Actions > Variables)."; exit 1; }

if [ -z "${FIREBASE_PROJECT_ID:-}${FIREBASE_APP_ID:-}${FIREBASE_API_KEY:-}${FIREBASE_SENDER_ID:-}" ]; then
  echo "::warning::No FIREBASE_* variables: this app can't receive SOS alerts."
  exit 0
fi
for name in FIREBASE_PROJECT_ID FIREBASE_APP_ID FIREBASE_API_KEY FIREBASE_SENDER_ID; do
  value="${!name:-}"
  [ -n "$value" ] || fail "$name is missing."
  [[ "$value" =~ ^[A-Za-z0-9:_-]+$ ]] || fail "$name has a character that doesn't belong (a space or quote?)."
done
[[ "$FIREBASE_APP_ID" == "1:$FIREBASE_SENDER_ID:android:"* ]] || fail "FIREBASE_APP_ID and FIREBASE_SENDER_ID don't belong together."

# An empty request: Google checks the key first, then refuses the request itself, so nothing is registered.
answer="$(curl -s -m 30 -X POST "https://firebaseinstallations.googleapis.com/v1/projects/$FIREBASE_PROJECT_ID/installations" \
  -H 'content-type: application/json' -H "x-goog-api-key: $FIREBASE_API_KEY" -d '{}' || true)"
reason="$(jq -r '[.error.details[]?.reason // empty][0] // empty' <<<"$answer" 2>/dev/null || true)"
case "$reason" in
  API_KEY_INVALID) fail "Google says FIREBASE_API_KEY isn't valid." ;;
  API_KEY_SERVICE_BLOCKED) echo "::error::FIREBASE_API_KEY isn't allowed to use the Firebase Installations API (its restrictions in Google Cloud)."; exit 1 ;;
  SERVICE_DISABLED) echo "::error::The Firebase Installations API is switched off for $FIREBASE_PROJECT_ID (Google Cloud console > APIs)."; exit 1 ;;
esac
echo "The Firebase settings look right."
