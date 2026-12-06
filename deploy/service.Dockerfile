# One recipe, many images: every service is built and deployed as its own image.
#   docker build -f deploy/service.Dockerfile \
#     --build-arg PROJECT=src/Services/Rides/BBG.Rides.Api/BBG.Rides.Api.csproj \
#     --build-arg ASSEMBLY=BBG.Rides.Api.dll -t bbg/rides-api .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props ./
COPY src/ src/
RUN dotnet publish "$PROJECT" -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
ARG ASSEMBLY
ENV APP_ASSEMBLY=$ASSEMBLY \
    ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=build /app .
USER app
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet \"$APP_ASSEMBLY\""]
