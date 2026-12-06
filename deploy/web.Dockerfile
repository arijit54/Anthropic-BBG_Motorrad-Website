FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish src/Web/BBG.Web/BBG.Web.csproj -c Release -o /app

# Where the website finds the API gateway.
#   http://localhost:5100/  (default) the gateway on its own port, as in docker-compose.yml
#   empty                   the same address the website is served from (deploy/server puts /api on the site's own domain)
ARG GATEWAY_URL=http://localhost:5100/
RUN cd /app/wwwroot \
 && rm -f appsettings.json.br appsettings.json.gz \
 && if [ -n "$GATEWAY_URL" ]; then printf '{ "GatewayUrl": "%s" }\n' "$GATEWAY_URL"; else echo '{}'; fi > appsettings.json

FROM nginx:1.27-alpine
COPY deploy/web.nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/wwwroot /usr/share/nginx/html
