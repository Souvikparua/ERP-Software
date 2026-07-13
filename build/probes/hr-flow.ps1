<#
    hr-flow.ps1

    Exercises the HR service end to end THROUGH THE GATEWAY (localhost:5000), the way the SPA does:

      * admin lists the seeded departments, designations and employees;
      * paging, search, department filter and sort all work on the employee list;
      * create + delete round-trips for a department and an employee (the write path, tenant
        stamping, and the referential checks);
      * PERMISSION ENFORCEMENT: an `employee` (who lacks employees:view) is refused with 403,
        while `hr.manager` (HR role) is allowed - proving [RequirePermission] and the matrix;
      * the UserCreated consumer is bound in RabbitMQ (the cross-service event path exists).

    Run:  powershell -File build/probes/hr-flow.ps1
#>
[CmdletBinding()]
param(
    [string] $Gateway = 'http://localhost:5000',
    [string] $Password = 'SmartERP@2026'
)

$ErrorActionPreference = 'Stop'
$script:Failures = 0

function Check([bool] $ok, [string] $label, [string] $detail = '') {
    Write-Host ("  {0} {1}{2}" -f $(if ($ok) { '[pass]' } else { '[FAIL]' }), $label, $(if ($ok) { '' } else { "  -> $detail" }))
    if (-not $ok) { $script:Failures++ }
}

function Login([string] $user) {
    $body = @{ userNameOrEmail = $user; password = $Password } | ConvertTo-Json
    $r = Invoke-RestMethod "$Gateway/api/auth/login" -Method Post -Body $body -ContentType 'application/json' -TimeoutSec 20
    return $r.data.accessToken
}

function Api([string] $method, [string] $path, [string] $token, $body = $null) {
    $headers = @{ Authorization = "Bearer $token" }
    $args = @{ Method = $method; Uri = "$Gateway$path"; Headers = $headers; TimeoutSec = 20 }
    if ($body) { $args.Body = ($body | ConvertTo-Json); $args.ContentType = 'application/json' }
    return Invoke-RestMethod @args
}

Write-Host ''
Write-Host '=== 1. Admin lists the seeded HR master data ==============='
$admin = Login 'admin'

$depts = Api GET '/api/departments?pageSize=50' $admin
Check($depts.data.totalCount -eq 5) 'GET /api/departments -> 5 seeded departments' "$($depts.data.totalCount)"

$desigs = Api GET '/api/designations?pageSize=50' $admin
Check($desigs.data.totalCount -eq 5) 'GET /api/designations -> 5 seeded designations' "$($desigs.data.totalCount)"

$emps = Api GET '/api/employees?pageSize=50' $admin
Check($emps.data.totalCount -eq 10) 'GET /api/employees -> 10 seeded employees' "$($emps.data.totalCount)"
$first = $emps.data.items[0]
Check($null -ne $first.departmentName -and $first.departmentName -ne '') 'employee carries its department name (nav mapped)' "$($first.departmentName)"

Write-Host ''
Write-Host '=== 2. Paging, search, filter, sort on the employee list ==='
$page = Api GET '/api/employees?pageNumber=1&pageSize=4' $admin
Check($page.data.items.Count -eq 4 -and $page.data.totalPages -eq 3) 'paging: pageSize=4 -> 4 items, 3 pages' "items=$($page.data.items.Count) pages=$($page.data.totalPages)"

$search = Api GET '/api/employees?search=rahul' $admin
Check($search.data.totalCount -ge 1 -and $search.data.items[0].firstName -eq 'Rahul') 'search=rahul finds Rahul' "$($search.data.totalCount)"

$engId = ($depts.data.items | Where-Object { $_.code -eq 'ENG' }).id
$byDept = Api GET "/api/employees?departmentId=$engId" $admin
Check($byDept.data.totalCount -eq 3) 'filter by Engineering department -> 3 employees' "$($byDept.data.totalCount)"

$sorted = Api GET '/api/employees?sortBy=salary&sortDirection=descending&pageSize=1' $admin
Check($sorted.data.items[0].salary -eq 120000) 'sort by salary desc -> highest first (120000)' "$($sorted.data.items[0].salary)"

Write-Host ''
Write-Host '=== 3. Create + delete round-trips (the write path) ========'
$newDept = Api POST '/api/departments' $admin @{ name = 'Quality Assurance'; code = 'QA'; head = 'Test Lead' }
Check($newDept.data.code -eq 'QA') 'POST /api/departments creates QA' "$($newDept.data.code)"
$qaId = $newDept.data.id

$newEmp = Api POST '/api/employees' $admin @{
    code = 'EMP-9001'; firstName = 'Test'; lastName = 'Person'; email = 'test.person@smarterp.local'
    phone = '+91 90000 00000'; departmentId = $qaId; designationId = $null
    joiningDate = '2024-01-10'; salary = 50000
}
Check($newEmp.data.code -eq 'EMP-9001' -and $newEmp.data.departmentName -eq 'Quality Assurance') 'POST /api/employees creates and resolves department name' "$($newEmp.data.departmentName)"

# A department with an employee cannot be deleted - the business rule.
$blocked = $false
try { Api DELETE "/api/departments/$qaId" $admin | Out-Null } catch { if ($_.Exception.Response.StatusCode.value__ -eq 422) { $blocked = $true } }
Check($blocked) 'deleting a non-empty department is refused with 422'

# Clean up: delete the employee, then the department.
Api DELETE "/api/employees/$($newEmp.data.id)" $admin | Out-Null
Api DELETE "/api/departments/$qaId" $admin | Out-Null
$afterCleanup = Api GET '/api/departments?pageSize=50' $admin
Check($afterCleanup.data.totalCount -eq 5) 'after cleanup, back to 5 departments' "$($afterCleanup.data.totalCount)"

Write-Host ''
Write-Host '=== 4. Permission enforcement ([RequirePermission]) ========'
$employee = Login 'employee'
$forbidden = $false
try { Api GET '/api/employees' $employee | Out-Null } catch { if ($_.Exception.Response.StatusCode.value__ -eq 403) { $forbidden = $true } }
Check($forbidden) 'employee (no employees:view) is refused with 403'

$hr = Login 'hr.manager'
$hrEmps = Api GET '/api/employees?pageSize=1' $hr
Check($hrEmps.data.totalCount -eq 10) 'hr.manager (HR role) is allowed and sees employees' "$($hrEmps.data.totalCount)"

Write-Host ''
Write-Host '=== 5. UserCreated consumer is bound in RabbitMQ ==========='
# The consumer queue is created when HR connects. Its presence proves the cross-service event path
# is wired, even though no user-with-employee has been created to drive it yet.
try {
    $pair = "smarterp:$((Get-Content .env | Where-Object { $_ -match '^RABBITMQ_PASSWORD=' }) -replace '^RABBITMQ_PASSWORD=','')"
    $auth = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes($pair))
    $queues = Invoke-RestMethod 'http://localhost:15672/api/queues' -Headers @{ Authorization = $auth } -TimeoutSec 15
    $hrQueue = $queues | Where-Object { $_.name -match 'user-created' -or $_.name -match 'UserCreated' }
    Check($null -ne $hrQueue) 'a UserCreated consumer queue exists in RabbitMQ' "queues: $(( $queues | Select-Object -Expand name) -join ', ')"
} catch {
    Check($false) 'could not query RabbitMQ' "$($_.Exception.Message)"
}

Write-Host ''
Write-Host ('=' * 60)
if ($script:Failures -eq 0) { Write-Host 'ALL CHECKS PASSED'; exit 0 }
Write-Host "$($script:Failures) CHECK(S) FAILED"; exit 1
