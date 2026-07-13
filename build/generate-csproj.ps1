#requires -Version 5.1
<#
    generate-csproj.ps1

    Regenerates every .csproj in the solution from a single source of truth.

    With 33 projects across 7 services the project files are formulaic: the layer
    dictates the packages, and only a handful of services deviate (Identity needs
    BCrypt + JWT, Reporting needs the export stack, and so on). Hand-maintaining 33
    near-identical XML files invites drift, so we generate them.

    Versions are NOT emitted here - they live in Directory.Packages.props
    (Central Package Management). This script only decides *which* packages a
    project references, never which version.

    Usage:  pwsh -File build/generate-csproj.ps1
#>
[CmdletBinding()]
param(
    # Windows PowerShell 5.1 does not populate $PSScriptRoot when evaluating param
    # defaults under -File, so resolve it in the body instead.
    [string] $Root
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Root)) {
    $Root = Split-Path -Parent $PSCommandPath
    $Root = Split-Path -Parent $Root
}
if (-not (Test-Path -LiteralPath (Join-Path $Root 'SmartERP.sln'))) {
    throw "Root '$Root' does not look like the solution root (no SmartERP.sln)."
}

$Services = @('Identity', 'HR', 'Inventory', 'Sales', 'Purchase', 'Finance', 'Reporting')

# Services that expose Excel / PDF downloads take the Exporting building block.
$ServicesWithExport = @('HR', 'Inventory', 'Sales', 'Purchase', 'Finance', 'Reporting')

# Stable UserSecretsId per API. Regenerating these would orphan any secrets already
# stored on a developer machine, so they are pinned rather than randomised.
$UserSecretsIds = @{
    Identity  = 'smarterp-identity-6c1f4a02-9d38-4b71-8e55-a1c07f2b93d4'
    HR        = 'smarterp-hr-1b8d5e37-4f92-4a60-b3c1-77e9d0a45f28'
    Inventory = 'smarterp-inventory-d94a7c15-32be-4d08-9f6a-5c11b8e3072f'
    Sales     = 'smarterp-sales-3e70b9d6-c85a-4712-a04f-9b2d6ef81c53'
    Purchase  = 'smarterp-purchase-af26communications'  # placeholder, rewritten below
    Finance   = 'smarterp-finance-52c9e1a8-7d34-4f96-bb20-e6a3178d94c1'
    Reporting = 'smarterp-reporting-90fd3b47-6e12-4c85-a7d9-24b8c05e1f36'
}
$UserSecretsIds['Purchase'] = 'smarterp-purchase-7d4e2f81-b593-40ca-96e7-1a8f5c2d0b64'

function Write-ProjectFile {
    param([string] $Path, [string] $Content)
    $dir = Split-Path -Parent $Path
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    # UTF-8 without BOM: MSBuild is happy either way, but git diffs are cleaner.
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllText($Path, $Content, $utf8NoBom)
    Write-Host "  wrote $($Path.Replace($Root, '').TrimStart('\'))"
}

# ---------------------------------------------------------------------------
# Building blocks
# ---------------------------------------------------------------------------

Write-Host "building-blocks:" -ForegroundColor Cyan

Write-ProjectFile "$Root\building-blocks\SmartERP.Common\SmartERP.Common.csproj" @'
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    Shared kernel. API envelopes, paging contracts, audit interfaces, exception
    hierarchy, ERP-wide constants.

    Zero package references, by design. Every service and the gateway depend on this,
    so anything added here is added everywhere. If you are tempted to reference EF Core
    or ASP.NET Core from Common, the type you are writing belongs somewhere else.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.Common</RootNamespace>
    <AssemblyName>SmartERP.Common</AssemblyName>
  </PropertyGroup>

</Project>
'@

Write-ProjectFile "$Root\building-blocks\SmartERP.Contracts\SmartERP.Contracts.csproj" @'
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    Integration event contracts - the public, versioned language services speak to
    each other over RabbitMQ. Plain records, no MassTransit dependency: the transport
    should not leak into the contract.

    Rule: these types are append-only. Removing or retyping a property breaks every
    consumer still running the old build. Add V2 alongside, migrate, then retire.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.Contracts</RootNamespace>
    <AssemblyName>SmartERP.Contracts</AssemblyName>
  </PropertyGroup>

</Project>
'@

Write-ProjectFile "$Root\building-blocks\SmartERP.EventBus\SmartERP.EventBus.csproj" @'
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    MassTransit wiring, the transactional Outbox, and the IEventPublisher abstraction
    that Application layers publish through. Keeping MassTransit behind IEventPublisher
    means a service's use cases never reference the broker directly, and unit tests get
    a no-op publisher instead of a RabbitMQ connection.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.EventBus</RootNamespace>
    <AssemblyName>SmartERP.EventBus</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\SmartERP.Common\SmartERP.Common.csproj" />
    <ProjectReference Include="..\SmartERP.Contracts\SmartERP.Contracts.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="MassTransit" />
    <PackageReference Include="MassTransit.RabbitMQ" />
    <PackageReference Include="MassTransit.EntityFrameworkCore" />
    <PackageReference Include="Microsoft.EntityFrameworkCore" />
    <PackageReference Include="Microsoft.Extensions.Configuration.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Options.ConfigurationExtensions" />
  </ItemGroup>

</Project>
'@

Write-ProjectFile "$Root\building-blocks\SmartERP.Exporting\SmartERP.Exporting.csproj" @'
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    Excel (ClosedXML) and PDF (QuestPDF) generation behind IExcelWriter / IPdfWriter.

    Five services offer downloads. Without this block each would take a direct
    dependency on two reporting libraries and re-implement column formatting; with it
    they depend on two interfaces and hand over rows.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.Exporting</RootNamespace>
    <AssemblyName>SmartERP.Exporting</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\SmartERP.Common\SmartERP.Common.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="ClosedXML" />
    <PackageReference Include="QuestPDF" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
  </ItemGroup>

</Project>
'@

# ---------------------------------------------------------------------------
# Gateway
# ---------------------------------------------------------------------------

Write-Host "gateway:" -ForegroundColor Cyan

Write-ProjectFile "$Root\gateway\SmartERP.Gateway\SmartERP.Gateway.csproj" @'
<Project Sdk="Microsoft.NET.Sdk.Web">

  <!--
    YARP reverse proxy: the single origin the Angular SPA talks to.

    Responsibilities: route to services, validate the JWT once at the edge, propagate
    the correlation id, apply rate limiting and CORS. It holds no business logic and
    no database - if the gateway needs to know what an Invoice is, the design is wrong.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.Gateway</RootNamespace>
    <AssemblyName>SmartERP.Gateway</AssemblyName>
    <UserSecretsId>smarterp-gateway-b1e83d05-4a7f-4c92-8d61-3f0ae9c47b28</UserSecretsId>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\building-blocks\SmartERP.Common\SmartERP.Common.csproj" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="Yarp.ReverseProxy" />
    <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" />
    <PackageReference Include="Swashbuckle.AspNetCore" />
    <PackageReference Include="Microsoft.Extensions.Http.Resilience" />
    <PackageReference Include="AspNetCore.HealthChecks.UI.Client" />
    <PackageReference Include="Serilog.AspNetCore" />
    <PackageReference Include="Serilog.Sinks.Console" />
    <PackageReference Include="Serilog.Sinks.File" />
    <PackageReference Include="Serilog.Enrichers.Environment" />
    <PackageReference Include="Serilog.Enrichers.Thread" />
  </ItemGroup>

</Project>
'@

# ---------------------------------------------------------------------------
# Services - Domain / Application / Infrastructure / Api
# ---------------------------------------------------------------------------

foreach ($svc in $Services) {
    $dir = $svc.ToLower()
    $base = "$Root\services\$dir\SmartERP.$svc"
    Write-Host "services/$dir :" -ForegroundColor Cyan

    # ---------------- Domain ----------------
    $domain = @"
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    $svc bounded context: entities, value objects, enums, domain rules and domain events.
    No EF Core, no ASP.NET, no AutoMapper. A NuGet reference appearing here is a smell.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.$svc.Domain</RootNamespace>
    <AssemblyName>SmartERP.$svc.Domain</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\..\building-blocks\SmartERP.Common\SmartERP.Common.csproj" />
  </ItemGroup>

</Project>
"@
    Write-ProjectFile "$base.Domain\SmartERP.$svc.Domain.csproj" $domain

    # ---------------- Application ----------------
    $exportRef = ''
    if ($ServicesWithExport -contains $svc) {
        $exportRef = "`n    <ProjectReference Include=`"..\..\..\building-blocks\SmartERP.Exporting\SmartERP.Exporting.csproj`" />"
    }

    $application = @"
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    $svc use cases: DTOs, service contracts + implementations, FluentValidation validators,
    Mapperly mappers, and the repository interfaces Infrastructure implements.

    On the EF Core reference: repositories hand back IQueryable<T> so a use case can compose
    filter -> search -> sort -> page in one round trip, and ToListAsync/CountAsync are EF
    extension methods. We reference EF Core here but never EF.SqlServer - the provider stays
    in Infrastructure. See docs/ARCHITECTURE.md, "Why Application references EF Core".
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.$svc.Application</RootNamespace>
    <AssemblyName>SmartERP.$svc.Application</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\SmartERP.$svc.Domain\SmartERP.$svc.Domain.csproj" />
    <ProjectReference Include="..\..\..\building-blocks\SmartERP.Contracts\SmartERP.Contracts.csproj" />
    <ProjectReference Include="..\..\..\building-blocks\SmartERP.EventBus\SmartERP.EventBus.csproj" />$exportRef
  </ItemGroup>

  <ItemGroup>
    <!-- Source generator: emits mapping code at compile time. See Directory.Packages.props
         for why this is Mapperly and not AutoMapper. -->
    <PackageReference Include="Riok.Mapperly" />
    <PackageReference Include="FluentValidation" />
    <PackageReference Include="FluentValidation.DependencyInjectionExtensions" />
    <PackageReference Include="Microsoft.EntityFrameworkCore" />
    <PackageReference Include="Microsoft.Extensions.Caching.Memory" />
    <PackageReference Include="Microsoft.Extensions.Configuration.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Options.ConfigurationExtensions" />
  </ItemGroup>

</Project>
"@
    Write-ProjectFile "$base.Application\SmartERP.$svc.Application.csproj" $application

    # ---------------- Infrastructure ----------------
    $infraExtra = ''
    if ($svc -eq 'Identity') {
        $infraExtra = @'

  <ItemGroup Label="Password hashing and token issuing - Identity only">
    <PackageReference Include="BCrypt.Net-Next" />
    <PackageReference Include="Microsoft.IdentityModel.Tokens" />
    <PackageReference Include="System.IdentityModel.Tokens.Jwt" />
  </ItemGroup>
'@
    }

    $infrastructure = @"
<Project Sdk="Microsoft.NET.Sdk">

  <!--
    $svc persistence and outbound adapters: EF Core DbContext against its OWN database
    (SmartERP_$svc), entity configurations, repositories, UnitOfWork, MassTransit outbox.

    No FK ever crosses a service boundary. Where $svc needs data another service owns, it
    stores the foreign id plus a denormalised snapshot, kept fresh by integration events.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.$svc.Infrastructure</RootNamespace>
    <AssemblyName>SmartERP.$svc.Infrastructure</AssemblyName>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\SmartERP.$svc.Application\SmartERP.$svc.Application.csproj" />
  </ItemGroup>

  <ItemGroup Label="Persistence">
    <PackageReference Include="Microsoft.EntityFrameworkCore" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Relational" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
  </ItemGroup>

  <ItemGroup Label="Messaging">
    <PackageReference Include="MassTransit" />
    <PackageReference Include="MassTransit.EntityFrameworkCore" />
  </ItemGroup>
$infraExtra
  <ItemGroup Label="Hosting glue">
    <PackageReference Include="Microsoft.Extensions.Configuration.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.DependencyInjection.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />
    <PackageReference Include="Microsoft.Extensions.Options.ConfigurationExtensions" />
  </ItemGroup>

</Project>
"@
    Write-ProjectFile "$base.Infrastructure\SmartERP.$svc.Infrastructure.csproj" $infrastructure

    # ---------------- Api ----------------
    $secretsId = $UserSecretsIds[$svc]
    $api = @"
<Project Sdk="Microsoft.NET.Sdk.Web">

  <!--
    $svc HTTP surface. Controllers, DI composition, Swagger, Serilog, health checks.
    A controller action reads as: bind, delegate to a service, return an ApiResponse.
    Business logic that sneaks in here is logic the next service cannot reuse and no
    unit test can reach without spinning up Kestrel.
  -->
  <PropertyGroup>
    <RootNamespace>SmartERP.$svc.Api</RootNamespace>
    <AssemblyName>SmartERP.$svc.Api</AssemblyName>
    <UserSecretsId>$secretsId</UserSecretsId>
    <DockerDefaultTargetOS>Linux</DockerDefaultTargetOS>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\SmartERP.$svc.Infrastructure\SmartERP.$svc.Infrastructure.csproj" />
    <!-- Shared web plumbing: middleware, validation filter, current-user/tenant, [RequirePermission].
         Hand-maintained (unique FrameworkReference), so this script references but does not generate it. -->
    <ProjectReference Include="..\..\..\building-blocks\SmartERP.Web\SmartERP.Web.csproj" />
  </ItemGroup>

  <ItemGroup Label="Web">
    <PackageReference Include="Microsoft.AspNetCore.Authentication.JwtBearer" />
    <PackageReference Include="Microsoft.AspNetCore.OpenApi" />
    <PackageReference Include="Swashbuckle.AspNetCore" />
  </ItemGroup>

  <ItemGroup Label="Validation">
    <PackageReference Include="FluentValidation" />
    <PackageReference Include="FluentValidation.DependencyInjectionExtensions" />
  </ItemGroup>

  <ItemGroup Label="Messaging">
    <PackageReference Include="MassTransit" />
    <PackageReference Include="MassTransit.RabbitMQ" />
  </ItemGroup>

  <ItemGroup Label="Observability">
    <PackageReference Include="Serilog.AspNetCore" />
    <PackageReference Include="Serilog.Sinks.Console" />
    <PackageReference Include="Serilog.Sinks.File" />
    <PackageReference Include="Serilog.Enrichers.Environment" />
    <PackageReference Include="Serilog.Enrichers.Thread" />
    <PackageReference Include="AspNetCore.HealthChecks.SqlServer" />
    <PackageReference Include="AspNetCore.HealthChecks.Rabbitmq" />
    <PackageReference Include="AspNetCore.HealthChecks.UI.Client" />
    <PackageReference Include="Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore" />
  </ItemGroup>

  <!-- Design-time only, so `dotnet ef` can run with this API as the startup project. -->
  <ItemGroup Label="Tooling">
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design">
      <PrivateAssets>all</PrivateAssets>
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
    </PackageReference>
  </ItemGroup>

</Project>
"@
    Write-ProjectFile "$base.Api\SmartERP.$svc.Api.csproj" $api
}

Write-Host ""
Write-Host "Regenerated $((Get-ChildItem -Path $Root -Recurse -File -Filter *.csproj).Count) project files." -ForegroundColor Green
