
param(
    [string]$ProjectRoot = "D:\universityproject"
)

$ErrorActionPreference = "Stop"

Set-Location $ProjectRoot

$reportDir = Join-Path $ProjectRoot "test-reports"

New-Item -ItemType Directory `
    -Force -Path $reportDir | Out-Null

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"

$reportPath = Join-Path $reportDir `
    "build-$stamp.txt"

$results = New-Object System.Collections.Generic.List[object]

function Run-Check {
    param(
        [string]$Name,
        [string[]]$Arguments
    )

    Write-Host ""
    Write-Host "====================================" `
        -ForegroundColor Cyan
    Write-Host $Name -ForegroundColor Cyan
    Write-Host "====================================" `
        -ForegroundColor Cyan

    $output = & dotnet @Arguments 2>&1

    $exitCode = $LASTEXITCODE

    $outputText = (
        $output | Out-String
    )

    Add-Content -Path $reportPath -Value @"

====================================
$Name
====================================
$outputText
Exit code: $exitCode

"@

    $status = if ($exitCode -eq 0) {
        "PASS"
    }
    else {
        "FAIL"
    }

    $results.Add([pscustomobject]@{
        Check = $Name
        Result = $status
        ExitCode = $exitCode
    })

    if ($exitCode -eq 0) {
        Write-Host "PASS" -ForegroundColor Green
    }
    else {
        Write-Host "FAIL" -ForegroundColor Red

        $output |
            Select-Object -Last 25 |
            ForEach-Object {
                Write-Host $_
            }
    }
}

$web = ".\src\CivicSense.Web.UI"
$data = ".\src\CivicSense.DataAccess"

Run-Check `
    -Name "Restore dependencies" `
    -Arguments @("restore")

Run-Check `
    -Name "Build entire solution" `
    -Arguments @(
        "build",
        "--no-restore",
        "-v:q"
    )

Run-Check `
    -Name "Run integration and unit tests" `
    -Arguments @(
        "test",
        "--no-restore",
        "-v:q"
    )

Run-Check `
    -Name "Inspect EF Core migrations" `
    -Arguments @(
        "ef",
        "migrations",
        "list",
        "--project",
        $data,
        "--startup-project",
        $web
    )

Write-Host ""
Write-Host "FINAL RESULTS" -ForegroundColor Cyan

$results | Format-Table -AutoSize

$failed = @(
    $results | Where-Object {
        $_.Result -eq "FAIL"
    }
).Count

Write-Host "Report saved to: $reportPath"

if ($failed -gt 0) {
    Write-Host "$failed checks failed." `
        -ForegroundColor Red
    exit 1
}

Write-Host "All checks completed successfully." `
    -ForegroundColor Green

exit 0
