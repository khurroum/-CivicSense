
param(
    [string]$BaseUrl = "https://localhost:7293",
    [int]$IssueId = 1,
    [int]$EvidenceId = 1
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http

$handler = New-Object System.Net.Http.HttpClientHandler

$handler.AllowAutoRedirect = $false
$handler.UseCookies = $false

$client = New-Object System.Net.Http.HttpClient(
    $handler
)

$client.Timeout = [TimeSpan]::FromSeconds(15)

$base = $BaseUrl.TrimEnd("/")

$cases = @(
    @{
        Name = "Protected issue details"
        Method = "GET"
        Path = "/Issue/Details/$IssueId"
    },
    @{
        Name = "Protected issue editing"
        Method = "GET"
        Path = "/Issue/Edit/$IssueId"
    },
    @{
        Name = "Protected image evidence"
        Method = "GET"
        Path = "/Issue/Evidence/$EvidenceId"
    },
    @{
        Name = "Resident issue photos"
        Method = "GET"
        Path = "/MyIssuePhotos/Index"
    },
    @{
        Name = "Community Feed"
        Method = "GET"
        Path = "/Community/Index"
    },
    @{
        Name = "Community engagement"
        Method = "GET"
        Path = "/Community/Engagement/$IssueId"
    },
    @{
        Name = "Community photograph"
        Method = "GET"
        Path = "/Community/Photo/$EvidenceId"
    },
    @{
        Name = "Notification Center"
        Method = "GET"
        Path = "/Notification/Index"
    },
    @{
        Name = "Notification dropdown"
        Method = "GET"
        Path = "/Notification/Preview"
    },
    @{
        Name = "Admin moderation"
        Method = "GET"
        Path = "/IssueModeration/Pending"
    },
    @{
        Name = "Rejected issue explanation"
        Method = "GET"
        Path = "/Notification/RejectedIssue/$IssueId"
    }
)

$results = New-Object System.Collections.Generic.List[object]

try {
    foreach ($test in $cases) {
        $url = $base + $test.Path

        try {
            $method = New-Object System.Net.Http.HttpMethod(
                $test.Method
            )

            $request = New-Object `
                System.Net.Http.HttpRequestMessage(
                    $method,
                    $url
                )

            $response = $client.SendAsync(
                $request
            ).GetAwaiter().GetResult()

            $status = [int]$response.StatusCode

            $redirect = ""

            if ($response.Headers.Location) {
                $redirect = [string]$response.Headers.Location
            }

            $loginRedirect = (
                $status -eq 302 -and
                $redirect -match "/Account/Login"
            )

            $protected = (
                $loginRedirect -or
                $status -eq 401 -or
                $status -eq 403
            )

            $result = if ($protected) {
                "PASS"
            }
            elseif ($status -eq 404) {
                "REVIEW"
            }
            else {
                "FAIL"
            }

            $results.Add([pscustomobject]@{
                Test = $test.Name
                Status = $status
                Result = $result
                Redirect = $redirect
            })

            $response.Dispose()
            $request.Dispose()
        }
        catch {
            $results.Add([pscustomobject]@{
                Test = $test.Name
                Status = "-"
                Result = "ERROR"
                Redirect = $_.Exception.Message
            })
        }
    }
}
finally {
    $client.Dispose()
    $handler.Dispose()
}

Write-Host ""
Write-Host "CIVICSENSE ENDPOINT SECURITY TESTS" `
    -ForegroundColor Cyan

$results | Format-Table -AutoSize -Wrap

$passed = @(
    $results | Where-Object {
        $_.Result -eq "PASS"
    }
).Count

$failed = @(
    $results | Where-Object {
        $_.Result -eq "FAIL" -or
        $_.Result -eq "ERROR"
    }
).Count

$review = @(
    $results | Where-Object {
        $_.Result -eq "REVIEW"
    }
).Count

Write-Host ""
Write-Host "Passed: $passed"
Write-Host "Failed: $failed"
Write-Host "Needs review: $review"

Write-Host ""
Write-Host "NOTE: These checks use anonymous requests."
Write-Host "They do not verify authenticated roles or CSRF."
Write-Host "A 404 needs review because the route may be missing."

if ($failed -gt 0 -or $review -gt 0) {
    exit 1
}

exit 0
