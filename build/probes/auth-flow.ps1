<#
    auth-flow.ps1

    End-to-end verification of the Identity auth flow against the running stack. Exercises the
    claims made in comments across RefreshToken, AuthService and the gateway, rather than
    trusting them.

    Functional checks run against IDENTITY DIRECTLY (:5001). Routing them through the gateway
    (:5000) trips its own rate limiter - /api/auth/* is capped at 10 requests per minute per IP,
    which is the point of it. The gateway's limiter gets its own dedicated check at the end.

    Requires:  docker compose up -d
    Run:       powershell -File build/probes/auth-flow.ps1
#>
$ErrorActionPreference = 'Continue'

$Identity = 'http://localhost:5001'
$Gateway = 'http://localhost:5000'
$Password = 'SmartERP@2026'

# The developer's own instance. The probe runs on the host, so Windows auth works and no
# credential is read from .env. Containers reach the same instance via host.docker.internal.
#
# `.\SQLEXPRESS` rather than a machine name: the local instance is reachable that way on ANY
# machine, and hard-coding a hostname makes the probe fail for the next person who clones this.
# Override with SMARTERP_SQL_INSTANCE for a named or remote instance.
$SqlInstance = if ($env:SMARTERP_SQL_INSTANCE) { $env:SMARTERP_SQL_INSTANCE } else { '.\SQLEXPRESS' }
$SqlDatabase = if ($env:SMARTERP_SQL_DATABASE) { $env:SMARTERP_SQL_DATABASE } else { 'Erp' }

$script:Failures = 0

function Invoke-Api {
    <# Returns @{ Status; Body }. Never throws on 4xx/5xx, which PS 5.1 otherwise does. #>
    param([string] $Method, [string] $Url, $Payload = $null, [string] $Token = $null)

    $request = [System.Net.HttpWebRequest]::Create($Url)
    $request.Method = $Method
    $request.ContentType = 'application/json'
    $request.Accept = 'application/json'
    $request.Timeout = 30000
    if ($Token) { $request.Headers.Add('Authorization', "Bearer $Token") }

    if ($null -ne $Payload) {
        $json = ($Payload | ConvertTo-Json -Compress)
        $bytes = [System.Text.Encoding]::UTF8.GetBytes($json)
        $request.ContentLength = $bytes.Length
        $stream = $request.GetRequestStream()
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Close()
    }

    try { $response = $request.GetResponse() }
    catch [System.Net.WebException] {
        $response = $_.Exception.Response
        if (-not $response) { return @{ Status = 0; Body = $null } }
    }

    $status = [int]$response.StatusCode
    $reader = New-Object System.IO.StreamReader($response.GetResponseStream())
    $text = $reader.ReadToEnd()
    $reader.Close(); $response.Close()

    $body = $null
    if ($text) { try { $body = $text | ConvertFrom-Json } catch { $body = $text } }
    return @{ Status = $status; Body = $body }
}

function Assert($condition, $description, $detail = '') {
    if ($condition) { Write-Host ("  [pass] {0}" -f $description) -ForegroundColor Green }
    else {
        Write-Host ("  [FAIL] {0}  {1}" -f $description, $detail) -ForegroundColor Red
        $script:Failures++
    }
}

function Login($base, $userName, $password = $Password) {
    Invoke-Api POST "$base/api/auth/login" @{ userNameOrEmail = $userName; password = $password }
}

function Reset-Lockouts {
    <#
        The probe deliberately triggers lockouts (sections 2 and 8), and a lockout lasts 15 minutes.
        Without this the SECOND run fails wholesale on `admin logs in`, which is a confusing way to
        discover that the tests are not idempotent. Clear the lockout state first.

        Runs against the HOST SQL Server. There is no SQL Server container any more - SmartERP
        targets the developer's own instance and the `Erp` database. From the host we can use
        Windows authentication and need no password at all.
    #>
    $sql = 'UPDATE auth.Users SET FailedLoginAttempts = 0, LockoutEndsAtUtc = NULL;'

    # Three sqlcmd flags that are not optional here:
    #
    #   -E  Windows authentication. The probe runs on the host, where the developer is already
    #       sysadmin; no SQL password needs to leave .env.
    #
    #   -b  Without it sqlcmd exits 0 even on a T-SQL syntax error, so a broken reset reports
    #       success and every later section fails on a lockout nobody cleared. That is exactly
    #       how the first version of this probe wasted a debugging session.
    #
    #   -I  QUOTED_IDENTIFIER ON. sqlcmd defaults it OFF, and SQL Server refuses any DML against
    #       a table carrying a FILTERED INDEX when it is off. auth.Users has three of them
    #       (UX_Users_UserName, UX_Users_Email, IX_Users_IsDeleted), so the UPDATE fails with
    #       Msg 1934 - an error message that names six unrelated features and not the real cause.
    $output = sqlcmd -S $SqlInstance -E -C -b -I -d $SqlDatabase -Q $sql 2>&1

    if ($LASTEXITCODE -eq 0) {
        Write-Host '  lockout state cleared' -ForegroundColor DarkGray
    }
    else {
        Write-Host "  [FAIL] could not clear lockout state: $output" -ForegroundColor Red
        $script:Failures++
    }
}

Write-Host ''
Write-Host '=== 0. Reset ==============================================' -ForegroundColor Cyan
Reset-Lockouts

Write-Host ''
Write-Host '=== 1. Login ===============================================' -ForegroundColor Cyan
$login = Login $Identity 'admin'
Assert ($login.Status -eq 200) 'admin logs in' "status=$($login.Status)"
$access1 = $login.Body.data.accessToken
$refresh1 = $login.Body.data.refreshToken
Assert (-not [string]::IsNullOrWhiteSpace($access1)) 'access token issued'
Assert (-not [string]::IsNullOrWhiteSpace($refresh1)) 'refresh token issued'
Assert ($login.Body.data.user.roles -contains 'Admin') 'roles include Admin' "roles=$($login.Body.data.user.roles -join ',')"

Write-Host ''
Write-Host '=== 2. No user enumeration =================================' -ForegroundColor Cyan
# hr.manager is the sacrificial account here. Never `admin`: five wrong passwords lock it for
# fifteen minutes, and every later section then fails for want of a token.
$wrongPassword = Login $Identity 'hr.manager' 'wrong-password-here'
$noSuchUser = Login $Identity 'ghost.user' 'wrong-password-here'

Assert ($wrongPassword.Status -eq 422) 'wrong password -> 422' "status=$($wrongPassword.Status)"
Assert ($wrongPassword.Status -eq $noSuchUser.Status) 'identical status for wrong password and unknown user'
Assert ($wrongPassword.Body.message -eq $noSuchUser.Body.message) 'identical message'
Write-Host ("         message: {0}" -f $wrongPassword.Body.message) -ForegroundColor DarkGray

# Timing. SimulateVerification() equalises the BCrypt cost, but the known-user branch also writes
# FailedLoginAttempts to the database. AuthService therefore pads BOTH failure paths to a fixed
# floor. Without the floor this measured 503 ms vs 267 ms - a usable oracle.
$samples = 6
$sw = [System.Diagnostics.Stopwatch]::StartNew()
1..$samples | ForEach-Object { Login $Identity 'hr.manager' "wrong-$_" | Out-Null }
$knownMs = $sw.ElapsedMilliseconds / $samples
$sw.Restart()
1..$samples | ForEach-Object { Login $Identity "ghost$_" "wrong-$_" | Out-Null }
$unknownMs = $sw.ElapsedMilliseconds / $samples
$sw.Stop()

Write-Host ("         known user   : {0,6:F0} ms/req" -f $knownMs) -ForegroundColor DarkGray
Write-Host ("         unknown user : {0,6:F0} ms/req" -f $unknownMs) -ForegroundColor DarkGray
$gapPct = 100 * [Math]::Abs($knownMs - $unknownMs) / [Math]::Max(1, [Math]::Max($knownMs, $unknownMs))
Write-Host ("         gap          : {0,6:F1} %" -f $gapPct) -ForegroundColor DarkGray
Assert ($gapPct -lt 20) 'timing gap under 20%, no practical enumeration oracle' ("gap={0:F1}%" -f $gapPct)

Write-Host ''
Write-Host '=== 3. Refresh rotates ====================================' -ForegroundColor Cyan
$r1 = Invoke-Api POST "$Identity/api/auth/refresh" @{ refreshToken = $refresh1 }
Assert ($r1.Status -eq 200) 'refresh succeeds' "status=$($r1.Status)"
$refresh2 = $r1.Body.data.refreshToken
$access2 = $r1.Body.data.accessToken
Assert (-not [string]::IsNullOrWhiteSpace($refresh2)) 'a refresh token came back'
Assert ($refresh2 -and $refresh2 -ne $refresh1) 'the refresh token is NEW (rotation)'
Assert ($access2 -and $access2 -ne $access1) 'the access token is new'

Write-Host ''
Write-Host '=== 4. A rotated token is single-use ======================' -ForegroundColor Cyan
$replay = Invoke-Api POST "$Identity/api/auth/refresh" @{ refreshToken = $refresh1 }
Assert ($replay.Status -eq 422) 'replaying the burned token is rejected' "status=$($replay.Status)"
Write-Host ("         message: {0}" -f $replay.Body.message) -ForegroundColor DarkGray

Write-Host ''
Write-Host '=== 5. Replay revokes the descendant chain ================' -ForegroundColor Cyan
# refresh2 is the CHILD of the replayed refresh1 and was valid a moment ago. If detecting the
# replay did not kill it, the attacker simply carries on with the token they stole.
$child = Invoke-Api POST "$Identity/api/auth/refresh" @{ refreshToken = $refresh2 }
Assert ($child.Status -eq 422) 'the still-valid CHILD token was revoked by the replay' "status=$($child.Status)"
Write-Host ("         message: {0}" -f $child.Body.message) -ForegroundColor DarkGray

Write-Host ''
Write-Host '=== 6. Role-based authorisation ===========================' -ForegroundColor Cyan
$adminAgain = Login $Identity 'admin'
$asAdmin = Invoke-Api GET "$Identity/api/users?pageSize=10" $null $adminAgain.Body.data.accessToken
Assert ($asAdmin.Status -eq 200) 'admin may list users' "status=$($asAdmin.Status)"
Assert ($asAdmin.Body.data.totalCount -eq 5) 'five seeded users' "count=$($asAdmin.Body.data.totalCount)"

$asEmployee = Login $Identity 'employee'
$denied = Invoke-Api GET "$Identity/api/users" $null $asEmployee.Body.data.accessToken
Assert ($denied.Status -eq 403) 'employee is refused (policy CanManageUsers)' "status=$($denied.Status)"

$anonymous = Invoke-Api GET "$Identity/api/users"
Assert ($anonymous.Status -eq 401) 'anonymous is refused' "status=$($anonymous.Status)"

Write-Host ''
Write-Host '=== 7. Change password kills every session ================' -ForegroundColor Cyan
$sales = Login $Identity 'sales.exec'
Assert ($sales.Status -eq 200) 'sales.exec logs in' "status=$($sales.Status)"
$salesAccess = $sales.Body.data.accessToken
$salesRefresh = $sales.Body.data.refreshToken

$changed = Invoke-Api POST "$Identity/api/auth/change-password" `
    @{ currentPassword = $Password; newPassword = 'RotatedPassw0rd2026' } $salesAccess
Assert ($changed.Status -eq 200) 'password changed' "status=$($changed.Status)"

$dead = Invoke-Api POST "$Identity/api/auth/refresh" @{ refreshToken = $salesRefresh }
Assert ($dead.Status -eq 422) 'the refresh token issued before the change is now dead' "status=$($dead.Status)"

# Restore, so the probe is idempotent and the documented demo password keeps working.
$reLogin = Login $Identity 'sales.exec' 'RotatedPassw0rd2026'
Assert ($reLogin.Status -eq 200) 'the new password works'
$restored = Invoke-Api POST "$Identity/api/auth/change-password" `
    @{ currentPassword = 'RotatedPassw0rd2026'; newPassword = $Password } $reLogin.Body.data.accessToken
Assert ($restored.Status -eq 200) 'password restored to the seeded value'

Write-Host ''
Write-Host '=== 8. Lockout after 5 failures ===========================' -ForegroundColor Cyan
# `employee` is the sacrificial account. The lockout expires by itself after 15 minutes.
1..5 | ForEach-Object { Login $Identity 'employee' "wrong-$_" | Out-Null }
$locked = Login $Identity 'employee'
Assert ($locked.Status -eq 422) 'the CORRECT password is refused while locked out' "status=$($locked.Status)"
Assert ($locked.Body.message -like '*locked*') 'lockout is disclosed only AFTER a correct password' `
    "message='$($locked.Body.message)'"
Write-Host ("         message: {0}" -f $locked.Body.message) -ForegroundColor DarkGray

Write-Host ''
Write-Host '=== 9. Gateway rate limiter on /api/auth/* ================' -ForegroundColor Cyan
# 10 requests per minute per IP. Fire 14 and expect the tail to be throttled. This is what
# stops a password spray across every account, which per-account lockout cannot.
$statuses = 1..14 | ForEach-Object { (Login $Gateway "spray$_" "whatever-$_").Status }
$throttled = @($statuses | Where-Object { $_ -eq 429 }).Count
Write-Host ("         statuses: {0}" -f ($statuses -join ' ')) -ForegroundColor DarkGray
Assert ($throttled -gt 0) 'the gateway throttles a burst of login attempts' "429s=$throttled"

Write-Host ''
Write-Host '=== 10. Correlation id is echoed ==========================' -ForegroundColor Cyan
$req = [System.Net.HttpWebRequest]::Create("$Gateway/")
$req.Method = 'GET'
$resp = $req.GetResponse()
$correlation = $resp.Headers['X-Correlation-Id']
$resp.Close()
Assert (-not [string]::IsNullOrWhiteSpace($correlation)) 'gateway mints and echoes X-Correlation-Id' "value='$correlation'"

Write-Host ''
Write-Host '==========================================================='
if ($script:Failures -eq 0) { Write-Host 'ALL CHECKS PASSED' -ForegroundColor Green; exit 0 }
Write-Host "$($script:Failures) CHECK(S) FAILED" -ForegroundColor Red
exit 1
