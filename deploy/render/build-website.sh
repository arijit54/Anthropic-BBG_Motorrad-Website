#!/usr/bin/env bash
# Builds the website as static files into publish/web/wwwroot: for Render's static site (render.yaml) and for
# Azure Static Web Apps (.github/workflows/azure.yml). Where no .NET 10 SDK is installed (Render's static-site
# machines) it installs one into the build folder first.
#   GATEWAY_URL   public address of the API gateway, e.g. https://bbgmotorrad-gateway.onrender.com/
#   CLUB_EMAIL, CLUB_PHONE, CLUB_WHATSAPP, CLUB_INSTAGRAM, CLUB_FACEBOOK, CLUB_YOUTUBE
#                 optional contact details and social page links for the footer; empty ones are not shown
#   ACCOUNT_EMAILS  "true" once the notifications service sends e-mail (SMTP set up): shows the e-mail
#                 confirmation reminder and "Forgot password?". Anything else hides them
#   ANDROID_APP_URL  where the Android APK is downloaded from (the /app page and the footer link); empty hides them
#   ANDROID_RELEASES_URL  optional page with every release and its notes ("What's new")
set -euo pipefail
: "${GATEWAY_URL:?set GATEWAY_URL to the public address of the gateway}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
dotnet_dir="$root/.dotnet"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

dotnet="$dotnet_dir/dotnet"
if [ ! -x "$dotnet" ]; then
  if command -v dotnet >/dev/null && dotnet --list-sdks | grep -q '^10\.'; then
    dotnet=dotnet
  else
    curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$root/dotnet-install.sh"
    bash "$root/dotnet-install.sh" --channel 10.0 --install-dir "$dotnet_dir"
  fi
fi

"$dotnet" publish "$root/src/Web/BBG.Web/BBG.Web.csproj" -c Release -o "$root/publish/web"

cd "$root/publish/web/wwwroot"
rm -f appsettings.json.br appsettings.json.gz
# JSON string values: drop characters that would need escaping (these are addresses and links).
clean() { printf '%s' "${1:-}" | tr -d '"\\\n\r'; }
account_emails=false; [ "${ACCOUNT_EMAILS:-}" = "true" ] && account_emails=true
printf '{ "GatewayUrl": "%s", "AccountEmails": { "Enabled": %s }, "AppDownload": { "AndroidUrl": "%s", "ReleasesUrl": "%s" }, "Club": { "Email": "%s", "Phone": "%s", "WhatsApp": "%s", "Instagram": "%s", "Facebook": "%s", "YouTube": "%s" } }\n' \
  "$(clean "$GATEWAY_URL")" "$account_emails" "$(clean "${ANDROID_APP_URL:-}")" "$(clean "${ANDROID_RELEASES_URL:-}")" "$(clean "${CLUB_EMAIL:-}")" "$(clean "${CLUB_PHONE:-}")" "$(clean "${CLUB_WHATSAPP:-}")" \
  "$(clean "${CLUB_INSTAGRAM:-}")" "$(clean "${CLUB_FACEBOOK:-}")" "$(clean "${CLUB_YOUTUBE:-}")" > appsettings.json
echo "Website built for gateway $GATEWAY_URL"
