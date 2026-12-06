#!/usr/bin/env bash
# Builds the website for a Render static site (render.yaml). Render's static-site machines have no .NET,
# so this installs the SDK into the build folder first, then publishes the Blazor app.
#   GATEWAY_URL   public address of the API gateway, e.g. https://bbgmotorrad-gateway.onrender.com/
set -euo pipefail
: "${GATEWAY_URL:?set GATEWAY_URL to the public address of the gateway}"
root="$(cd "$(dirname "$0")/../.." && pwd)"
dotnet_dir="$root/.dotnet"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

if [ ! -x "$dotnet_dir/dotnet" ]; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$root/dotnet-install.sh"
  bash "$root/dotnet-install.sh" --channel 10.0 --install-dir "$dotnet_dir"
fi

"$dotnet_dir/dotnet" publish "$root/src/Web/BBG.Web/BBG.Web.csproj" -c Release -o "$root/publish/web"

cd "$root/publish/web/wwwroot"
rm -f appsettings.json.br appsettings.json.gz
printf '{ "GatewayUrl": "%s" }\n' "$GATEWAY_URL" > appsettings.json
echo "Website built for gateway $GATEWAY_URL"
