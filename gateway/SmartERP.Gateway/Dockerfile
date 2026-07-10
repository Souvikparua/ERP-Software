# =============================================================================
# SmartERP Gateway (YARP)
# Built from the repository root:  docker build -f gateway/SmartERP.Gateway/Dockerfile .
# =============================================================================

FROM mcr.microsoft.com/dotnet/sdk:8.0-alpine AS restore
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY building-blocks/SmartERP.Common/SmartERP.Common.csproj building-blocks/SmartERP.Common/
COPY gateway/SmartERP.Gateway/SmartERP.Gateway.csproj       gateway/SmartERP.Gateway/

RUN dotnet restore gateway/SmartERP.Gateway/SmartERP.Gateway.csproj

FROM restore AS publish
COPY building-blocks/SmartERP.Common/ building-blocks/SmartERP.Common/
COPY gateway/ gateway/

RUN dotnet publish gateway/SmartERP.Gateway/SmartERP.Gateway.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS final
WORKDIR /app

RUN apk add --no-cache icu-libs tzdata curl
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false

RUN chown -R app:app /app
USER app

COPY --from=publish --chown=app:app /app/publish .

EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=5 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "SmartERP.Gateway.dll"]
