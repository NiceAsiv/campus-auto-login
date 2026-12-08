param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'build.ps1') }
$powershell = Join-Path $env:WINDIR 'System32\WindowsPowerShell\v1.0\powershell.exe'
foreach ($test in @('portal.Tests.ps1', 'service.Tests.ps1', 'system-startup.Tests.ps1', 'adapters.Tests.ps1')) {
    & $powershell -NoLogo -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root ('tests\' + $test))
    if ($LASTEXITCODE -ne 0) { throw "Test failed: $test" }
}
$version = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
$output = Join-Path $root ('artifacts\' + $version)
$report = Join-Path $output 'selftest.txt'
$process = Start-Process -FilePath (Join-Path $output 'CampusAutoLogin.exe') -ArgumentList @('--selftest', ('"' + $report + '"')) -PassThru -Wait -WindowStyle Hidden
if (Test-Path $report) { Get-Content -LiteralPath $report }
if ($process.ExitCode -ne 0) { throw "Desktop self-test failed ($($process.ExitCode))." }
Write-Host 'All offline checks passed. No service or real network credentials were changed.'
