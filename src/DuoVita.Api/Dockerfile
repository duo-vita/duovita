# Build context is the repository root (compose and CI build with `docker build -f src/DuoVita.Api/Dockerfile .`).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ ./src/
COPY contracts/ ./contracts/
RUN dotnet publish src/DuoVita.Api/DuoVita.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
RUN apt-get update && apt-get install -y --no-install-recommends --only-upgrade perl-base && rm -rf /var/lib/apt/lists/*
# Data Protection keys are persisted here when DataProtection__KeyDirectory points at /keys; the
# directory must exist and belong to the non-root app user before the container starts.
RUN mkdir -p /keys && chown $APP_UID:$APP_UID /keys
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "DuoVita.Api.dll"]