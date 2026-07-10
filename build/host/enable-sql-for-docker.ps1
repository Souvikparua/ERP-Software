<#
    enable-sql-for-docker.ps1

    Makes an existing SQL Server Express instance reachable from Linux Docker containers.

    MUST BE RUN ELEVATED. It writes HKLM and restarts a Windows service.

    WHAT IT CHANGES, AND WHY

      1. TCP/IP protocol: Enabled 0 -> 1
         SQLEXPRESS ships with TCP off. Shared Memory works from Windows (which is why sqlcmd
         succeeds today) and is invisible to a container.

      2. Static port: IPAll\TcpPort '' -> 1433, TcpDynamicPorts '0' -> ''
         A named instance normally negotiates a random port via SQL Browser over UDP 1434. SQL
         Browser is Stopped and Disabled here, and pointing a container at a port that changes on
         every service restart is not a configuration, it is a trap. Pin the port.

      3. Authentication: LoginMode 1 -> 2 (Mixed Mode)
         A Linux container cannot present a Windows identity. Without a SQL login there is no way
         in. This is the change with the longest half-life - read the rollback notes below.

      4. Login: creates `smarterp_app`, db_owner on Erp ONLY.
         Not `sa`, which is disabled here and should stay that way. Not sysadmin. db_owner rather
         than db_datawriter because EF Core migrations create schemas, tables and indexes.

      5. Firewall: NOTHING. Verified, not opened.
         Docker Desktop's host-gateway reaches the host over loopback - a container connecting to
         host.docker.internal:1433 arrives as client_net_address 127.0.0.1, which Windows Firewall
         never filters. SQL Server listens on 0.0.0.0:1433 but the default inbound-block policy
         keeps it off the LAN. Step 7 asserts that no rule exposes it.

    THE SERVICE RESTART DROPS EVERY CONNECTION

      This instance hosts 21 other databases. Anything connected to them - SSMS, another app -
      is disconnected when MSSQL$SQLEXPRESS restarts. Nothing is lost; it is a restart, not a
      reset. But close what you care about first.

    ROLLBACK

      Current values are written to build/host/sql-config-backup.json before anything changes.
      build/host/rollback-sql-for-docker.ps1 restores them, drops the login and removes the rule.

    USAGE

      Start-Process powershell -Verb RunAs -ArgumentList '-File','build\host\enable-sql-for-docker.ps1','-DbPassword','<pw>'
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $DbPassword,

    # `.\SQLEXPRESS` reaches the local default-named Express instance on any machine. A hostname
    # here would be wrong for everyone except the person who wrote it.
    [string] $Instance = '.\SQLEXPRESS',

    # MSSQL16 = SQL Server 2022. 2019 is MSSQL15, 2017 is MSSQL14. Check under
    # HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL
    [string] $InstanceKey = 'MSSQL16.SQLEXPRESS',
    [string] $ServiceName = 'MSSQL$SQLEXPRESS',
    [string] $Database = 'Erp',
    [string] $LoginName = 'smarterp_app',
    [int]    $Port = 1433
)

$ErrorActionPreference = 'Stop'

function Assert-Elevated {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (-not ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'This script must run elevated. It writes HKLM and restarts a service.'
    }
}

Assert-Elevated

# CREATE LOGIN is DDL: its password cannot be an sp_executesql parameter, so it must be
# interpolated into a dynamic statement. Quote-doubling handles a stray apostrophe inside
# sp_executesql, but sqlcmd's own $(pw) substitution happens FIRST and textually - a quote there
# would break the DECLARE before T-SQL ever sees it. So reject the characters outright rather
# than pretend the interpolation is safe.
if ($DbPassword -match "['`"]" -or $DbPassword.Contains('$(')) {
    throw "DbPassword must not contain a quote or the sequence `$( - sqlcmd substitutes it textually."
}
if ($DbPassword.Length -lt 12) {
    throw 'DbPassword must be at least 12 characters (SQL Server CHECK_POLICY will reject weak ones anyway).'
}

$mssqlKey = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$InstanceKey\MSSQLServer"
$tcpKey = "$mssqlKey\SuperSocketNetLib\Tcp"
$ipAllKey = "$tcpKey\IPAll"

foreach ($key in @($mssqlKey, $tcpKey, $ipAllKey)) {
    if (-not (Test-Path -LiteralPath $key)) { throw "Registry key not found: $key. Is InstanceKey '$InstanceKey' right?" }
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 1. Backing up current configuration ==' -ForegroundColor Cyan

$backupPath = Join-Path $PSScriptRoot 'sql-config-backup.json'

# NEVER overwrite an existing backup. This script is idempotent and will be re-run after a
# partial failure; a second run would otherwise capture the ALREADY-CHANGED values as the
# "original" ones and silently destroy the only record of how the machine used to be.
if (Test-Path -LiteralPath $backupPath) {
    Write-Host '   backup already exists - keeping the ORIGINAL values, not re-capturing' -ForegroundColor Yellow
    $backup = Get-Content -LiteralPath $backupPath -Raw | ConvertFrom-Json
    $backup.PSObject.Properties | ForEach-Object { Write-Host ("   {0,-18} = '{1}'" -f $_.Name, $_.Value) }
}
else {
    $backup = [ordered]@{
        TakenAtUtc       = (Get-Date).ToUniversalTime().ToString('o')
        InstanceKey      = $InstanceKey
        LoginMode        = (Get-ItemProperty -Path $mssqlKey -Name LoginMode).LoginMode
        TcpEnabled       = (Get-ItemProperty -Path $tcpKey -Name Enabled).Enabled
        IPAllTcpPort     = (Get-ItemProperty -Path $ipAllKey -Name TcpPort).TcpPort
        IPAllDynamicPort = (Get-ItemProperty -Path $ipAllKey -Name TcpDynamicPorts).TcpDynamicPorts
    }
    $backup | ConvertTo-Json | Set-Content -LiteralPath $backupPath -Encoding utf8
    $backup.GetEnumerator() | ForEach-Object { Write-Host ("   {0,-18} = '{1}'" -f $_.Key, $_.Value) }
    Write-Host "   saved -> $backupPath" -ForegroundColor DarkGray
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 2. Enabling TCP/IP on a fixed port ==' -ForegroundColor Cyan

# Track whether anything actually changed. A service restart drops every connection to all 21
# databases on this instance; doing that on a no-op re-run is gratuitous.
$needsRestart = $false

$currentTcp = (Get-ItemProperty -Path $tcpKey -Name Enabled).Enabled
$currentPort = (Get-ItemProperty -Path $ipAllKey -Name TcpPort).TcpPort
$currentDynamic = (Get-ItemProperty -Path $ipAllKey -Name TcpDynamicPorts).TcpDynamicPorts

if ($currentTcp -ne 1) { Set-ItemProperty -Path $tcpKey -Name Enabled -Value 1 -Type DWord; $needsRestart = $true }

# Order matters: clear the dynamic port BEFORE setting the static one. A key holding both makes
# SQL Server prefer the dynamic one and ignore your static port, silently.
if ($currentDynamic -ne '') { Set-ItemProperty -Path $ipAllKey -Name TcpDynamicPorts -Value '' -Type String; $needsRestart = $true }
if ($currentPort -ne "$Port") { Set-ItemProperty -Path $ipAllKey -Name TcpPort -Value "$Port" -Type String; $needsRestart = $true }

Write-Host "   Tcp\Enabled            = 1"
Write-Host "   IPAll\TcpDynamicPorts  = ''"
Write-Host "   IPAll\TcpPort          = $Port"

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 3. Enabling Mixed Mode authentication ==' -ForegroundColor Cyan
$currentLoginMode = (Get-ItemProperty -Path $mssqlKey -Name LoginMode).LoginMode
if ($currentLoginMode -ne 2) { Set-ItemProperty -Path $mssqlKey -Name LoginMode -Value 2 -Type DWord; $needsRestart = $true }
Write-Host '   LoginMode = 2 (Windows + SQL logins)'

# ---------------------------------------------------------------------------------------------
Write-Host ''
if (-not $needsRestart) {
    Write-Host '== 4. Restart not needed - configuration already applied ==' -ForegroundColor Cyan
}
else {
    Write-Host '== 4. Restarting the service (all connections drop) ==' -ForegroundColor Yellow
    Restart-Service -Name $ServiceName -Force
    $deadline = (Get-Date).AddSeconds(90)
    do {
        Start-Sleep -Seconds 2
        $status = (Get-Service -Name $ServiceName).Status
    } while ($status -ne 'Running' -and (Get-Date) -lt $deadline)

    if ($status -ne 'Running') { throw "Service $ServiceName did not come back (status = $status)." }
    Write-Host "   $ServiceName is Running"
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 5. Verifying the listener ==' -ForegroundColor Cyan

$listening = $false
$deadline = (Get-Date).AddSeconds(60)
do {
    Start-Sleep -Seconds 2
    $listening = [bool](Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
} while (-not $listening -and (Get-Date) -lt $deadline)

if (-not $listening) { throw "Nothing is listening on TCP $Port. Check the SQL Server error log." }
Write-Host "   SQL Server is listening on TCP $Port"

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 6. Creating the application login ==' -ForegroundColor Cyan

# CREATE LOGIN is DDL, so its password cannot be an sp_executesql parameter - it has to be
# interpolated into a dynamic statement. Two things make that safe here:
#
#   * the caller's password is validated above to contain no quote and no $( sequence, because
#     sqlcmd substitutes $(pw) textually before SQL Server ever parses the batch;
#   * the interpolation still doubles any apostrophe, so the T-SQL string cannot be terminated.
#
# EXEC('literal' + REPLACE(...) + 'literal') does NOT work: EXEC() accepts only string literals
# and variables joined with +, never a function call. Build the statement into a variable and
# hand it to sp_executesql. That was the syntax error on the first run.
$sql = @"
SET NOCOUNT ON;
DECLARE @pw nvarchar(128) = N'`$(pw)';
DECLARE @sql nvarchar(max);
DECLARE @escaped nvarchar(256) = REPLACE(@pw, N'''', N'''''');

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'`$(login)')
BEGIN
    SET @sql = N'CREATE LOGIN [`$(login)] WITH PASSWORD = N''' + @escaped
             + N''', CHECK_POLICY = ON, DEFAULT_DATABASE = [`$(db)]';
    EXEC sys.sp_executesql @sql;
    PRINT 'login created';
END
ELSE
BEGIN
    SET @sql = N'ALTER LOGIN [`$(login)] WITH PASSWORD = N''' + @escaped + N'''';
    EXEC sys.sp_executesql @sql;
    PRINT 'login already existed, password reset';
END
GO

USE [`$(db)];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'`$(login)')
    CREATE USER [`$(login)] FOR LOGIN [`$(login)];

-- db_owner, not db_datawriter: EF Core migrations create schemas, tables and indexes.
-- Scoped to this one database. The login is not sysadmin and cannot see the other 21.
ALTER ROLE db_owner ADD MEMBER [`$(login)];
PRINT 'user mapped, db_owner on `$(db)';
GO
"@

$sqlFile = Join-Path $env:TEMP "smarterp-login-$([guid]::NewGuid().ToString('N')).sql"
Set-Content -LiteralPath $sqlFile -Value $sql -Encoding utf8

try {
    & sqlcmd -S $Instance -E -C -b `
        -v pw="$DbPassword" login="$LoginName" db="$Database" `
        -i $sqlFile
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed creating the login (exit $LASTEXITCODE)." }
}
finally {
    Remove-Item -LiteralPath $sqlFile -Force -ErrorAction SilentlyContinue
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host "== 7. Asserting SQL Server is NOT exposed to the LAN ==" -ForegroundColor Cyan

# NO FIREWALL RULE IS CREATED, and that is deliberate.
#
# The first version of this script opened TCP 1433 to the Docker/WSL subnets. Two things were
# wrong with it:
#
#   1. It did not work. New-NetFirewallRule rejects a loopback address in -RemoteAddress, threw,
#      and the script printed "allow TCP 1433 inbound" and exited 0 anyway. It reported success
#      after failing - which is worse than failing.
#
#   2. It was not needed. Docker Desktop's host-gateway reaches the host over LOOPBACK: a
#      container connecting to host.docker.internal:1433 shows up in SQL Server as
#      client_net_address = 127.0.0.1. Windows Firewall never filters loopback. A rule scoped to
#      127.0.0.1 would be theatre; a rule scoped to the LAN would be an actual regression.
#
# SQL Server now listens on 0.0.0.0:1433, but with no inbound allow rule the default-block
# inbound policy keeps it unreachable from the network. This step verifies that, rather than
# assuming it.

$exposing = Get-NetFirewallRule -Enabled True -Direction Inbound -Action Allow -ErrorAction SilentlyContinue |
    ForEach-Object {
        $portFilter = $_ | Get-NetFirewallPortFilter -ErrorAction SilentlyContinue
        $appFilter = $_ | Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue
        $byPort = $portFilter.Protocol -eq 'TCP' -and $portFilter.LocalPort -contains "$Port"
        $byProgram = $appFilter.Program -and $appFilter.Program -like '*sqlservr*'
        if ($byPort -or $byProgram) { $_.DisplayName }
    }

if ($exposing) {
    Write-Host '   WARNING: an inbound rule already permits SQL Server from the network:' -ForegroundColor Yellow
    $exposing | ForEach-Object { Write-Host "     - $_" -ForegroundColor Yellow }
    Write-Host '   SmartERP does not need this. Consider removing it.' -ForegroundColor Yellow
}
else {
    Write-Host "   No inbound rule permits TCP $Port or sqlservr.exe. Not reachable from the LAN."
    Write-Host '   Docker connects over loopback. Nothing to open.'
}

# ---------------------------------------------------------------------------------------------
Write-Host ''
Write-Host '== 8. Proving the SQL login works over TCP ==' -ForegroundColor Cyan

# `tcp:localhost,1433` and not the instance name. Once a static port is pinned, the instance
# name is irrelevant - and deriving a hostname from `.\SQLEXPRESS` yields `.`, which is not an
# address. This connects the same way a container will: TCP, on the port, as the SQL login.
& sqlcmd -S "tcp:localhost,$Port" -U $LoginName -P $DbPassword -C -b -d $Database `
    -Q "SET NOCOUNT ON; SELECT 'connected as ' + SUSER_SNAME() + ' to ' + DB_NAME();" -h -1 -W
if ($LASTEXITCODE -ne 0) { throw 'The SQL login could not connect over TCP.' }

Write-Host ''
Write-Host 'DONE. Rollback with build\host\rollback-sql-for-docker.ps1' -ForegroundColor Green
