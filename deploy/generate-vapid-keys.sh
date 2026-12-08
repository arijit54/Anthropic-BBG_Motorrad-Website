#!/usr/bin/env bash
# Makes a Web Push (VAPID) key pair for SOS alerts on the website and the iPhone Home Screen app.
# Needs only openssl (built into macOS and Linux). Run it on your own computer:
#   bash deploy/generate-vapid-keys.sh
# and paste the two values into Render (docs/IOS.md, "SOS alerts on iPhone"). Keep the private key secret.
set -euo pipefail
b64url() { base64 | tr -d '\n=' | tr '/+' '_-'; }
key="$(mktemp)"; trap 'rm -f "$key"' EXIT
openssl ecparam -name prime256v1 -genkey -noout -out "$key" 2>/dev/null
# The private key is the 32 bytes after the DER header; the public key is the last 65 bytes (04 || X || Y).
private="$(openssl ec -in "$key" -outform DER 2>/dev/null | tail -c +8 | head -c 32 | b64url)"
public="$(openssl ec -in "$key" -pubout -outform DER 2>/dev/null | tail -c 65 | b64url)"
echo "Push__WebPush__PublicKey  = $public"
echo "Push__WebPush__PrivateKey = $private"
