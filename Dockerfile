# syntax=docker/dockerfile:1

# ---- build -------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Restore first, from project files only, so the layer is cached until a dependency changes.
COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/LedgerMatch.Domain/LedgerMatch.Domain.csproj src/LedgerMatch.Domain/
COPY src/LedgerMatch.Infrastructure/LedgerMatch.Infrastructure.csproj src/LedgerMatch.Infrastructure/
COPY src/LedgerMatch.Api/LedgerMatch.Api.csproj src/LedgerMatch.Api/
RUN dotnet restore src/LedgerMatch.Api/LedgerMatch.Api.csproj

COPY src/ src/
RUN dotnet publish src/LedgerMatch.Api/LedgerMatch.Api.csproj \
    --configuration Release --no-restore --output /app/publish /p:UseAppHost=false

# ---- runtime -----------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
COPY --from=build /app/publish .

# Non-root user shipped with the official .NET 8 images.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "LedgerMatch.Api.dll"]
