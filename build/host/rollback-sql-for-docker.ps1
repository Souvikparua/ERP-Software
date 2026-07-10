<#
    rollback-sql-for-docker.ps1

    Undoes enable-sql-for-docker.ps1. MUST BE RUN ELEVATED.

    Restores TCP/IP, the port settings and LoginMode from sql-config-backup.json, drops the
    `smarterp_app` login and its database user, and removes the firewall rule.

    Restarts MSSQL$SQLEXPRESS, which drops every connection to all databases on the instance.

    NOTE: this does NOT drop the `auth`, `hr`, ... schemas SmartERP created inside Erp. Deleting
    a user's data is not the job of a configuration rollback. To remove them:

        DROP SCHEMA auth;   -- after dropping its tables

    Usage:
        Start-Process powershell -Verb RunAs -ArgumentList '-File','build\host\rollback-sql-for-docker.ps1'
#>
[CmdletBinding()]
param(
    [string] $Instance = 'DESKTOP-G1CLSFT\SQLEXPRESS',
    [string] $ServiceName = 'MSSQL$SQLEXPRESS',
    [string] $Database = 'Erp',
    [string] $LoginName = 'smarterp_app'
)

$ErrorActionPreference = 'Stop'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (-not ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'This script must run elevated.'
}

$backupPath = Join-Path $PSScriptRoot 'sql-config-backup.json'
if (-not (Test-Path -LiteralPath $backupPath)) {
    throw "No backup at $backupPath. Refusing to guess what the original settings were."
}

$backup = Get-Content -LiteralPath $backupPath -Raw | ConvertFrom-Json

$mssqlKey = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$($backup.InstanceKey)\MSSQLServer"
$tcpKey = "$mssqlKey\SuperSocketNetLib\Tcp"
$ipAllKey = "$tcpKey\IPAll"

Write-Host ''
Write-Host '== Dropping the application login ==' -ForegroundColor Cyan
$sql = @"
SET NOCOUNT ON;
USE [`$(db)];
IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'`$(login)') DROP USER [`$(login)];
USE [master];
IF EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'`$(login)') DROP LOGIN [`$(login)];
PRINT 'login removed';
"@
$sqlFile = Join-Path $env:TEMP "smarterp-rollback-$([guid]::NewGuid().ToString('N')).sql"
Set-Content -LiteralPath $sqlFile -Value $sql -Encoding utf8
try { & sqlcmd -S $Instance -E -C -b -v login="$LoginName" db="$Database" -i $sqlFile }
finally { Remove-Item -LiteralPath $sqlFile -Force -ErrorAction SilentlyContinue }

Write-Host ''
Write-Host '== Restoring registry ==' -ForegroundColor Cyan
Set-ItemProperty -Path $mssqlKey -Name LoginMode -Value ([int]$backup.LoginMode) -Type DWord
Set-ItemProperty -Path $tcpKey -Name Enabled -Value ([int]$backup.TcpEnabled) -Type DWord
Set-ItemProperty -Path $ipAllKey -Name TcpPort -Value "$($backup.IPAllTcpPort)" -Type String
Set-ItemProperty -Path $ipAllKey -Name TcpDynamicPorts -Value "$($backup.IPAllDynamicPort)" -Type String
Write-Host "   LoginMode -> $($backup.LoginMode), Tcp\Enabled -> $($backup.TcpEnabled)"

Write-Host ''
Write-Host '== Firewall ==' -ForegroundColor Cyan
# enable-sql-for-docker.ps1 creates no rule - Docker reaches the host over loopback, which the
# firewall never filters. This removes one only if an older revision of the script left it behind.
$stale = Get-NetFirewallRule -DisplayName 'SmartERP - SQL Server from Docker' -ErrorAction SilentlyContinue
if ($stale) { $stale | Remove-NetFirewallRule; Write-Host '   removed a stale rule from an older script revision' }
else { Write-Host '   nothing to remove (none is ever created)' }

Write-Host ''
Write-Host '== Restarting the service ==' -ForegroundColor Yellow
Restart-Service -Name $ServiceName -Force
Write-Host "   $($ServiceName) is $((Get-Service -Name $ServiceName).Status)"

Write-Host ''
Write-Host 'Rolled back. The SmartERP schemas inside Erp were left alone - see the header.' -ForegroundColor Green
