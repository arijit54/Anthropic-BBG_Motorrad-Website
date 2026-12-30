# One recipe, many images: every service is built and deployed as its own image.
#   docker build -f deploy/service.Dockerfile \
#     --build-arg PROJECT=src/Services/Rides/BBG.Rides.Api/BBG.Rides.Api.csproj \
#     --build-arg ASSEMBLY=BBG.Rides.Api.dll -t bbg/rides-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble AS build
ARG PROJECT
ARG ASSEMBLY
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ src/
# ReadyToRun compiles to native code here instead of at every start: on a quarter of a CPU a service that was
# stopped for being idle starts about 3 seconds sooner.
RUN dotnet publish "$PROJECT" -c Release -o /app --use-current-runtime --self-contained false \
      -p:PublishReadyToRun=true -p:SatelliteResourceLanguages=en -p:DebugType=none
# Start through the app's native launcher under a fixed name, never through a shell: a shell drops
# settings whose names contain "-" (e.g. ServiceClients__Clients__registrations-service), so they
# would never reach the app.
RUN ln -s "/app/${ASSEMBLY%.dll}" /app/service

# The small image (no shell or package manager): a quarter less to download when a service starts on a new machine.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra
ENV ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["/app/service"]
