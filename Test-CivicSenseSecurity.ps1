
param(
    [Parameter(Mandatory = $true)]
    [string]$BaseUrl,

    [Parameter(Mandatory = $true)]
    [int]$IssueId,

    [Parameter(Mandatory = $true)]
    [int]$EvidenceId
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http

$BaseUrl = $BaseUrl.TrimEnd("/")

$handler = New-Object System.Net.Http.HttpClientHandler

# Do not follow redirects.
# A redirect to Login should remain visible.
$handler.AllowAutoRedirect = $false

# Tests must start with NO authentication cookies.
$handler.UseCookies = $false

$client = New-Object System.Net.Http.HttpClient(
    $handler
)

$client.Timeout = [TimeSpan]::FromSeconds(15)

$results = New-Object System.Collections.Generic.List[object]

function Test-Endpoint {
    param(
        [string]$Name,
        [string]$Method,
        [string]$Path,
        [int[]]$AllowedStatuses
    )

    $url = "$BaseUrl$Path"

    try {
        $request = New-Object System.Net.Http.HttpRequestMessage(
            ([System.Net.Http.HttpMethod]::new($Method)),
            $url
        )

        $response = $client.SendAsync(
            $request
        ).GetAwaiter().GetResult()

        $statusCode = [int]$response.StatusCode

        $passed = $AllowedStatuses -contains $statusCode

        $location = ""

        if ($response.Headers.Location) {
            $location = $response.Headers.Location.ToString()
        }

        $results.Add([PSCustomObject]@{
            Test = $Name
            Method = $Method
            Status = $statusCode
            Result = if ($passed) { "PASS" } else { "FAIL" }
            Redirect = $location
        })

        $response.Dispose()
        $request.Dispose()
    }
    catch {
        $results.Add([PSCustomObject]@{
            Test = $Name
            Method = $Method
            Status = "ERROR"
            Result = "FAIL"
            Redirect = $_.Exception.Message
        })
    }
}

Write-Host ""
Write-Host "============================================" -ForegroundColor Cyan
Write-Host " CIVICSENSE AI - SECURITY SMOKE TEST"
Write-Host "============================================" -ForegroundColor Cyan
Write-Host ""
Write-Host "Target: $BaseUrl"
Write-Host "Authentication: None"
Write-Host ""

# -------------------------------------------------
# 1. ANONYMOUS ACCESS TO EVIDENCE
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous evidence access" `
    -Method "GET" `
    -Path "/Issue/Evidence/$EvidenceId" `
    -AllowedStatuses @(302, 401, 403, 404)

# -------------------------------------------------
# 2. ANONYMOUS ISSUE DETAILS
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous issue details" `
    -Method "GET" `
    -Path "/Issue/Details/$IssueId" `
    -AllowedStatuses @(302, 401, 403, 404)

# -------------------------------------------------
# 3. ANONYMOUS EDIT PAGE
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous edit page" `
    -Method "GET" `
    -Path "/Issue/Edit/$IssueId" `
    -AllowedStatuses @(302, 401, 403, 404)

# -------------------------------------------------
# 4. ANONYMOUS ADMIN QUEUE
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous Admin approval queue" `
    -Method "GET" `
    -Path "/IssueModeration/Pending" `
    -AllowedStatuses @(302, 401, 403, 404)

# -------------------------------------------------
# 5. ANONYMOUS EDIT SUBMISSION
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous POST issue edit" `
    -Method "POST" `
    -Path "/Issue/Edit/$IssueId" `
    -AllowedStatuses @(302, 400, 401, 403, 404)

# -------------------------------------------------
# 6. ANONYMOUS APPROVAL SUBMISSION
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous POST Admin approve" `
    -Method "POST" `
    -Path "/IssueModeration/Approve/$IssueId" `
    -AllowedStatuses @(302, 400, 401, 403, 404)

# -------------------------------------------------
# 7. ANONYMOUS REJECTION SUBMISSION
# -------------------------------------------------

Test-Endpoint `
    -Name "Anonymous POST Admin reject" `
    -Method "POST" `
    -Path "/IssueModeration/Reject/$IssueId" `
    -AllowedStatuses @(302, 400, 401, 403, 404)

# -------------------------------------------------
# RESULTS
# -------------------------------------------------

Write-Host ""
Write-Host "TEST RESULTS" -ForegroundColor Cyan
Write-Host ""

$results | Format-Table -AutoSize

$passedCount = @(
    $results | Where-Object {
        $_.Result -eq "PASS"
    }
).Count

$failedCount = @(
    $results | Where-Object {
        $_.Result -eq "FAIL"
    }
).Count

Write-Host ""
Write-Host "Passed: $passedCount" -ForegroundColor Green

if ($failedCount -gt 0) {
    Write-Host "Failed: $failedCount" -ForegroundColor Red
} else {
    Write-Host "Failed: 0" -ForegroundColor Green
}

Write-Host ""
Write-Host "NOTE:" -ForegroundColor Yellow
Write-Host "This script checks anonymous endpoint protection only."
Write-Host "A 302 is acceptable only if it redirects to Login."
Write-Host "Review redirect destinations shown in the table."
Write-Host "A 404 may intentionally conceal protected resources."
Write-Host "Authenticated role and CSRF tests require separate checks."
Write-Host ""

$client.Dispose()
$handler.Dispose()

if ($failedCount -gt 0) {
    exit 1
}

exit 0
