<#
    secret-scan.ps1

    Refuses to let a live credential reach a commit.

    Two independent checks, because either alone is easy to fool:

      1. VALUE scan.  Read the real secrets out of the (gitignored) .env and grep the staged
         files for those exact strings. This is the only check that would have caught the
         actual mistake made on this repo: .env.example shipped the same MSSQL_SA_PASSWORD the
         running stack used, three lines below a comment promising it never would.

      2. PATTERN scan. Look for `SECRET_NAME=<something that is not a placeholder>`. Catches a
         secret pasted into a file that .env does not happen to contain.

    The pattern scan must not fire on source code that merely mentions the variable NAME.
    Written with a space after the `=` so this very file does not trip its own scanner:

        line.startsWith('MSSQL_SA_PASSWORD = ')     <- a parser, not a leak
        MSSQL_SA_PASSWORD = CHANGE_ME_strong_...    <- a placeholder, not a leak
        MSSQL_SA_PASSWORD = Ex4mpl3!N0tAR3alPw    <- a leak

    So the value must be at least 6 characters of non-quote, non-whitespace, and must not begin
    with CHANGE_ME.

    Note there is NO `# nosec` / `# noqa` pragma. Every scanner that has one eventually has a real
    finding silenced by it. If this script produces a false positive, fix the regex.

    The self-test fixtures below build their strings by concatenation for the same reason: a
    literal `NAME=value` anywhere in this file would make the scanner fail on its own commit,
    and the tempting fix - excluding this file from the scan - is a hole big enough to hide a
    real secret in.

    Usage
      powershell -File build/probes/secret-scan.ps1              # scan staged files (pre-commit)
      powershell -File build/probes/secret-scan.ps1 -All         # scan every tracked file
      powershell -File build/probes/secret-scan.ps1 -Path a.txt  # scan one file (for testing)
      powershell -File build/probes/secret-scan.ps1 -SelfTest    # prove the scanner works
#>
[CmdletBinding()]
param(
    [string[]] $Path,
    [switch]   $All,
    [switch]   $SelfTest
)

$ErrorActionPreference = 'Stop'

# This file lives at <root>/build/probes/secret-scan.ps1, so the root is THREE levels up.
# Getting this wrong silently disables the value scan - it looks for a .env that is not there,
# loads zero secrets, and reports "PASS" while checking nothing. Assert instead of assuming.
$RepoRoot = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSCommandPath))

if (-not (Test-Path -LiteralPath (Join-Path $RepoRoot 'SmartERP.sln'))) {
    throw "Resolved repo root '$RepoRoot' has no SmartERP.sln. The value scan would silently do nothing."
}

$EnvFile = Join-Path $RepoRoot '.env'

# Names whose value is always a secret.
#
# MSSQL_SA_PASSWORD is retained even though SmartERP no longer uses it: the containerised SQL
# Server is gone, but the name still appears in git history and in anything a developer copies
# from an old branch. A scanner that stops recognising a retired secret name is a scanner with
# a blind spot.
#
# SEED_DEMO_PASSWORD is deliberately absent: the demo logins are meant to be public, are
# published in docs/RUNNING.md, and IdentityDbSeeder refuses to create those accounts outside
# Development.
$SecretNames = @('SQLSERVER_PASSWORD', 'MSSQL_SA_PASSWORD', 'RABBITMQ_PASSWORD', 'JWT_SIGNING_KEY')

# Value must be >= 6 chars, contain no quote or whitespace, and not be a CHANGE_ME placeholder.
$PatternRegex = '(' + ($SecretNames -join '|') + ')=(?!CHANGE_ME)[^''"\s]{6,}'

$findings = New-Object System.Collections.Generic.List[string]

function Get-LiveSecretValues {
    if (-not (Test-Path -LiteralPath $EnvFile)) { return @() }

    $values = @()
    foreach ($line in Get-Content -LiteralPath $EnvFile) {
        if ($line -match '^\s*#' -or $line -notmatch '=') { continue }
        $name, $value = $line -split '=', 2
        if ($SecretNames -notcontains $name.Trim()) { continue }
        $value = $value.Trim()
        # Short values would produce false positives across ordinary source.
        if ($value.Length -ge 8 -and $value -notlike 'CHANGE_ME*') { $values += $value }
    }
    return $values
}

function Test-File([string] $file, [string[]] $liveValues) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { return }

    # Skip binaries: screenshots, fonts, images.
    if ($file -match '\.(png|jpg|jpeg|gif|ico|woff2?|ttf|eot|pdf|zip|dll|exe|pdb)$') { return }

    $content = Get-Content -LiteralPath $file -Raw -ErrorAction SilentlyContinue
    if (-not $content) { return }

    foreach ($value in $liveValues) {
        if ($content.Contains($value)) {
            $findings.Add("$file  contains a LIVE secret value from .env")
            return
        }
    }

    $matches = [regex]::Matches($content, $PatternRegex)
    foreach ($m in $matches) {
        $lineNumber = ($content.Substring(0, $m.Index) -split "`n").Count
        $findings.Add("$file`:$lineNumber  $($m.Groups[1].Value)= assigned a non-placeholder value")
    }
}

# ---------------------------------------------------------------------------------------------

if ($SelfTest) {
    Write-Output ''
    Write-Output 'Self-test: the scanner must flag a leak and ignore a parser and a placeholder.'
    Write-Output ''

    $tmp = Join-Path $env:TEMP "secret-scan-selftest-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Force $tmp | Out-Null

    # Assembled at runtime. A literal `NAME=value` in this file would trip the scanner on its
    # own commit, and excluding this file from the scan would be a hole, not a fix.
    $eq = '='
    $db = 'SQLSERVER_PASSWORD'
    $sa = 'MSSQL_SA_PASSWORD'
    $jwt = 'JWT_SIGNING_KEY'

    # The fixture password is obviously fake. An earlier revision used a real (if long-since
    # rotated) local password here, which meant the repository shipped a genuine credential
    # string in a test file - the precise thing this script exists to prevent.
    $fake = 'Ex4mpl3!N0tAR3alPw'

    $cases = @(
        @{ Name = 'leak.env';        Body = "$db$eq" + $fake;                           ShouldFlag = $true },
        @{ Name = 'retired.env';     Body = "$sa$eq" + $fake;                           ShouldFlag = $true },
        @{ Name = 'placeholder.env'; Body = "$db$eq" + 'CHANGE_ME_strong_sql_password'; ShouldFlag = $false },
        @{ Name = 'parser.js';       Body = "line.startsWith('$db$eq')";                ShouldFlag = $false },
        @{ Name = 'jwt.yml';         Body = "$jwt$eq" + 'aG93IG5vdyBicm93biBjb3c=';     ShouldFlag = $true },
        @{ Name = 'compose.yml';     Body = "$jwt" + ': ${' + $jwt + '}';               ShouldFlag = $false }
    )

    $failed = 0
    foreach ($case in $cases) {
        $findings.Clear()
        $file = Join-Path $tmp $case.Name
        Set-Content -LiteralPath $file -Value $case.Body -Encoding utf8
        Test-File $file @()

        $flagged = $findings.Count -gt 0
        $ok = $flagged -eq $case.ShouldFlag
        if (-not $ok) { $failed++ }
        Write-Output ("  {0} {1,-18} expected {2,-7} got {3}" -f
            $(if ($ok) { '[pass]' } else { '[FAIL]' }),
            $case.Name,
            $(if ($case.ShouldFlag) { 'flagged' } else { 'clean' }),
            $(if ($flagged) { 'flagged' } else { 'clean' }))
    }

    Remove-Item -LiteralPath $tmp -Recurse -Force
    Write-Output ''
    if ($failed -eq 0) { Write-Output 'SELF-TEST PASSED'; exit 0 }
    Write-Output "SELF-TEST FAILED ($failed case(s))"
    exit 1
}

$liveValues = Get-LiveSecretValues
Write-Output ''
Write-Output "Secret scan  ($($liveValues.Count) live value(s) loaded from .env)"

if ($liveValues.Count -eq 0) {
    # Not fatal - a CI runner legitimately has no .env - but say so out loud. A silent "PASS"
    # from a scan that loaded nothing is worse than no scan at all, because it is believed.
    Write-Output '  [warn] no live values loaded; only the pattern scan will run.'
    if (-not (Test-Path -LiteralPath $EnvFile)) { Write-Output "  [warn] .env not found at $EnvFile" }
}

Write-Output ''

if ($All) {
    Push-Location $RepoRoot
    $targets = @(git ls-files) | ForEach-Object { Join-Path $RepoRoot $_ }
    Pop-Location
    Write-Output "  scanning $($targets.Count) tracked file(s)"
}
elseif ($Path) {
    $targets = $Path
}
else {
    Push-Location $RepoRoot
    $staged = @(git diff --cached --name-only --diff-filter=ACMR)
    Pop-Location

    if ($staged -contains '.env') {
        Write-Output '  [FAIL] .env is staged. It must never be committed.'
        exit 1
    }

    $targets = $staged | ForEach-Object { Join-Path $RepoRoot $_ }
    Write-Output "  scanning $($targets.Count) staged file(s)"
}

foreach ($file in $targets) { Test-File $file $liveValues }

Write-Output ''
if ($findings.Count -eq 0) {
    Write-Output 'PASS - no live credentials found.'
    exit 0
}

Write-Output "FAIL - $($findings.Count) finding(s):"
$findings | ForEach-Object { Write-Output "  $_" }
exit 1
