# One recipe, many images: every service is built and deployed as its own image.
#   docker build -f deploy/service.Dockerfile \
#     --build-arg PROJECT=src/Services/Rides/BBG.Rides.Api/BBG.Rides.Api.csproj \
#     --build-arg ASSEMBLY=BBG.Rides.Api.dll -t bbg/rides-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish "$PROJECT" -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG ASSEMBLY
ENV ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app .
# Start through the app's native launcher under a fixed name, never through a shell: a shell drops
# settings whose names contain "-" (e.g. ServiceClients__Clients__registrations-service), so they
# would never reach the app.
RUN ln -s "/app/${ASSEMBLY%.dll}" /app/service
USER app
EXPOSE 8080
ENTRYPOINT ["/app/service"]
