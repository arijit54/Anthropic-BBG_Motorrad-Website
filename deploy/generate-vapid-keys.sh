#!/usr/bin/env bash
# Makes a Web Push (VAPID) key pair for SOS alerts on the website and the iPhone Home Screen app.
# Needs only openssl (built into macOS and Linux). Run it on your own computer:
#   bash deploy/generate-vapid-keys.sh
# and paste the two values into Render (docs/IOS.md, "SOS alerts on iPhone"). Keep the private key secret.
# The keys are read from openssl's text output (not cut out of the DER bytes), which differs between
# macOS's LibreSSL and OpenSSL 3.
set -euo pipefail
key="$(mktemp)"; trap 'rm -f "$key"' EXIT
openssl ecparam -name prime256v1 -genkey -noout -out "$key"
text="$(openssl ec -in "$key" -text -noout 2>/dev/null)"
priv="$(echo "$text" | awk '/^priv:/{f=1;next} /^pub:/{f=0} f' | tr -d ' :\n')"
pub="$(echo "$text" | awk '/^pub:/{f=1;next} /^[A-Z]/{f=0} f' | tr -d ' :\n')"
priv="$(printf '%64s' "$priv" | tr ' ' 0 | tail -c 64)"   # exactly 32 bytes: pad or drop a leading 00
b64url() { printf "$(sed 's/../\\x&/g')" | base64 | tr -d '\n=' | tr '/+' '_-'; }
public="$(printf '%s' "$pub" | b64url)"
private="$(printf '%s' "$priv" | b64url)"
if [ "${#public}" -ne 87 ] || [ "${#private}" -ne 43 ]; then
  echo "Something went wrong (lengths ${#public} and ${#private}, expected 87 and 43). Nothing to paste." >&2
  exit 1
fi
echo "Push__WebPush__PublicKey  = $public"
echo "Push__WebPush__PrivateKey = $private"
