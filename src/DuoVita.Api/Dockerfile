# Build context is the repository root (compose and CI build with `docker build -f src/DuoVita.Api/Dockerfile .`).
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ ./src/
COPY contracts/ ./contracts/
RUN dotnet publish src/DuoVita.Api/DuoVita.Api.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
RUN apt-get update && apt-get install -y --no-install-recommends --only-upgrade perl-base && rm -rf /var/lib/apt/lists/*
# Data Protection keys are persisted here when DataProtection__KeyDirectory points at /keys. The
# directory is created with mode 0700 owned by the non-root app user so a new named volume inherits
# the restrictive mode; the image stays non-root.
RUN install -d -m 0700 -o $APP_UID -g $APP_UID /keys
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "DuoVita.Api.dll"]