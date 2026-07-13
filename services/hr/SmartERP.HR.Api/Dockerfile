# =============================================================================
# SmartERP HR API. Built from the repository root:
#   docker build -f services/hr/SmartERP.HR.Api/Dockerfile .
# =============================================================================

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS restore
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY building-blocks/SmartERP.Common/SmartERP.Common.csproj         building-blocks/SmartERP.Common/
COPY building-blocks/SmartERP.Contracts/SmartERP.Contracts.csproj   building-blocks/SmartERP.Contracts/
COPY building-blocks/SmartERP.EventBus/SmartERP.EventBus.csproj     building-blocks/SmartERP.EventBus/
# HR.Application references the export building block (Excel/PDF), so the restore graph needs it.
COPY building-blocks/SmartERP.Exporting/SmartERP.Exporting.csproj   building-blocks/SmartERP.Exporting/
COPY building-blocks/SmartERP.Web/SmartERP.Web.csproj               building-blocks/SmartERP.Web/
COPY services/hr/SmartERP.HR.Domain/SmartERP.HR.Domain.csproj                 services/hr/SmartERP.HR.Domain/
COPY services/hr/SmartERP.HR.Application/SmartERP.HR.Application.csproj       services/hr/SmartERP.HR.Application/
COPY services/hr/SmartERP.HR.Infrastructure/SmartERP.HR.Infrastructure.csproj services/hr/SmartERP.HR.Infrastructure/
COPY services/hr/SmartERP.HR.Api/SmartERP.HR.Api.csproj                       services/hr/SmartERP.HR.Api/

RUN dotnet restore services/hr/SmartERP.HR.Api/SmartERP.HR.Api.csproj

FROM restore AS publish
COPY building-blocks/ building-blocks/
COPY services/hr/ services/hr/

RUN dotnet publish services/hr/SmartERP.HR.Api/SmartERP.HR.Api.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS final
WORKDIR /app

# ICU: the ERP formats en-IN currency and dates; Alpine ships without it by default.
RUN apk add --no-cache icu-libs tzdata curl
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

RUN mkdir -p /app/logs && chown -R app:app /app
USER app

COPY --from=publish --chown=app:app /app/publish .

EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

HEALTHCHECK --interval=15s --timeout=5s --start-period=40s --retries=5 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "SmartERP.HR.Api.dll"]
