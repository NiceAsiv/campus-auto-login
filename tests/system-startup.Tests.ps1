$ErrorActionPreference = 'Stop'
$previousLocalAppData = $env:LOCALAPPDATA
try {
    # LocalSystem workers must initialize without an interactive user's environment.
    $env:LOCALAPPDATA = ''
    . (Join-Path (Split-Path $PSScriptRoot -Parent) 'src\portal.ps1') -LibraryOnly -ServiceMode
    $expected = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'CampusAutoLogin'
    if ($script:DataDir -ne $expected) { throw 'Service startup did not resolve machine-wide data directory.' }
    if ($script:StartupFile -or $script:CredentialFile) { throw 'Service startup unexpectedly depends on interactive-user paths.' }
    Write-Host 'PASS: Service initialization works without LOCALAPPDATA or a user Startup folder.'
    Write-Host 'PASS: Service initialization does not read interactive-user credential paths.'
} finally { $env:LOCALAPPDATA = $previousLocalAppData }
