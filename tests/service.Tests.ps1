$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$version = (Get-Content -LiteralPath (Join-Path $repoRoot 'VERSION') -Raw).Trim()
$assemblyPath = Join-Path $repoRoot ('artifacts\' + $version + '\CampusAutoLogin.exe')
. (Join-Path $repoRoot 'src\portal.ps1') -LibraryOnly
# Load the same assembly that will be installed; no service, network or credentials are changed.
$null = [Reflection.Assembly]::LoadFrom($assemblyPath)
function Assert($Condition, $Message) { if (-not $Condition) { throw "FAIL: $Message" }; Write-Host "PASS: $Message" }
$script:Messages = @()
$script:AuthCalls = 0
$script:InternetCalls = 0
$script:WifiReady = $false
$script:Online = $false
$script:Reject = $false
$script:Paused = $false
function Get-ServiceConfiguration {
    return [pscustomobject]@{Ssid = 'test'; WifiPassword = ''; WifiMode = 'saved'; Username = 'dummy'; Password = 'dummy'; PortalUrl = ''; Interval = 30}
}
function Test-ConfiguredWifi { return $script:WifiReady }
function Write-Log($Message) { $script:Messages += $Message }
function New-PortalClient {
    $client = New-Object psobject
    $client | Add-Member ScriptMethod Dispose { }
    return [pscustomobject]@{Client = $client}
}
function Test-Internet { $script:InternetCalls++; return $script:Online }
function Set-ServicePortal { }
function Initialize-Portal { return @{} }
function Set-Content { $script:Paused = $true }
function Invoke-Login {
    $script:AuthCalls++
    if ($script:Reject) {
        $errorObject = New-Object InvalidOperationException('Rejected')
        $errorObject.Data['StopMonitor'] = $true
        throw $errorObject
    }
    $script:Online = $true
}
function Start-Sleep {
    param($Seconds)
    if ($Seconds -eq 10 -or $Seconds -eq 30 -or $Seconds -eq 60) { throw 'END_TEST_CYCLE' }
}
function Run-Cycle {
    try { Start-ServiceMonitor -AssemblyPath $assemblyPath } catch { if ($_.Exception.Message -ne 'END_TEST_CYCLE') { throw } }
}
Run-Cycle
Assert ($script:AuthCalls -eq 0 -and $script:InternetCalls -eq 0) 'No authentication or internet probe until target Wi-Fi is connected'
$script:WifiReady = $true; $script:Online = $true
Run-Cycle
Assert ($script:AuthCalls -eq 0) 'Online connection does not submit credentials'
$script:Online = $false
Run-Cycle
Assert ($script:AuthCalls -eq 1 -and $script:Online) 'Offline connection triggers authentication and confirms recovery'
$script:Online = $false; $script:Reject = $true
Run-Cycle
Assert ($script:Paused -and $script:AuthCalls -eq 2) 'Credential rejection persists pause and exits without repeated attempts'

# Restore production portal discovery and HTTP implementation for its separate mocks below.
. (Join-Path $repoRoot 'src\portal.ps1') -LibraryOnly
function Invoke-PortalHttp { return $script:DiscoveryResponse }
$config = [pscustomobject]@{Ssid = 'Other & 中文'; PortalUrl = 'http://10.182.0.3:8080/portal?ssid=OLD'}
Set-ServicePortal $config $null
$parsed = [Web.HttpUtility]::ParseQueryString($script:Portal.Query)
Assert ($parsed['ssid'] -ceq $config.Ssid -and $script:Base -eq 'http://10.182.0.3:8080/PortalServer/') 'Configured SSID is safely encoded into the portal URL'
$config.PortalUrl = ''
$script:DiscoveryResponse = [pscustomobject]@{Status = 302; Location = [uri]'http://10.182.0.3:8080/portal'; Body = ''}
Set-ServicePortal $config $null
Assert ($script:Portal.Host -eq '10.182.0.3') 'Blank portal URL discovers private IPv4 redirect'
foreach ($url in @('http://example.com/portal', 'http://8.8.8.8/portal', 'http://user:secret@10.0.0.1/portal')) {
    $script:DiscoveryResponse.Location = [uri]$url
    $blocked = $false
    try { Set-ServicePortal $config $null } catch { $blocked = $true }
    Assert $blocked 'Automatic discovery rejects public or credential-bearing addresses'
}
Write-Host 'All service flow tests passed.'
