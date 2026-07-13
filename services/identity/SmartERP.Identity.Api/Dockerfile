# =============================================================================
# SmartERP Identity API
#
# Built from the REPOSITORY ROOT, not from this directory:
#     docker build -f services/identity/SmartERP.Identity.Api/Dockerfile .
#
# The build needs Directory.Packages.props and the building-blocks projects, which live
# above this folder. docker-compose.yml sets `context: .` for exactly this reason.
# =============================================================================

# ---- Stage 1: restore -------------------------------------------------------
# Only the .csproj files are copied first. Docker caches this layer on their content, so
# `dotnet restore` - the slow part - re-runs only when a dependency actually changes, not
# every time a .cs file is touched.
FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS restore
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY building-blocks/SmartERP.Common/SmartERP.Common.csproj                     building-blocks/SmartERP.Common/
COPY building-blocks/SmartERP.Contracts/SmartERP.Contracts.csproj               building-blocks/SmartERP.Contracts/
COPY building-blocks/SmartERP.EventBus/SmartERP.EventBus.csproj                 building-blocks/SmartERP.EventBus/
COPY building-blocks/SmartERP.Web/SmartERP.Web.csproj                           building-blocks/SmartERP.Web/
COPY services/identity/SmartERP.Identity.Domain/SmartERP.Identity.Domain.csproj                 services/identity/SmartERP.Identity.Domain/
COPY services/identity/SmartERP.Identity.Application/SmartERP.Identity.Application.csproj       services/identity/SmartERP.Identity.Application/
COPY services/identity/SmartERP.Identity.Infrastructure/SmartERP.Identity.Infrastructure.csproj services/identity/SmartERP.Identity.Infrastructure/
COPY services/identity/SmartERP.Identity.Api/SmartERP.Identity.Api.csproj                       services/identity/SmartERP.Identity.Api/

RUN dotnet restore services/identity/SmartERP.Identity.Api/SmartERP.Identity.Api.csproj

# ---- Stage 2: build + publish ----------------------------------------------
FROM restore AS publish
COPY building-blocks/ building-blocks/
COPY services/identity/ services/identity/

RUN dotnet publish services/identity/SmartERP.Identity.Api/SmartERP.Identity.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

# ---- Stage 3: runtime -------------------------------------------------------
# aspnet:8.0-alpine, not the Debian default: ~110 MB instead of ~220 MB, and a smaller
# package set is a smaller CVE surface to patch.
FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS final
WORKDIR /app

# ICU. `InvariantGlobalization` is false because this ERP formats Indian currency and dates,
# and en-IN grouping (25,60,000) does not exist without real globalization data. Alpine ships
# without ICU by default, so the culture would silently fall back to invariant and every
# figure on the dashboard would be subtly wrong.
RUN apk add --no-cache icu-libs tzdata curl
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

# Run as a non-root user. A container escape from a root process is a host root escape.
# The aspnet image ships an `app` user (uid 1654) for precisely this.
RUN mkdir -p /app/logs && chown -R app:app /app
USER app

COPY --from=publish --chown=app:app /app/publish .

# 8080, not 80: binding below 1024 requires root or CAP_NET_BIND_SERVICE.
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

# Liveness only. Readiness (which opens a database connection) is checked by compose and by
# the gateway - a container that cannot reach SQL is not broken, it is waiting.
HEALTHCHECK --interval=15s --timeout=5s --start-period=40s --retries=5 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "SmartERP.Identity.Api.dll"]
