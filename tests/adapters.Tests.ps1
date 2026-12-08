$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
. (Join-Path $root 'src\portal.ps1') -LibraryOnly
function Assert($condition, $message) { if (-not $condition) { throw "FAIL: $message" }; Write-Host "PASS: $message" }
function Start-Sleep { }
function Get-PortalPage { return '<form></form>' }
$script:posted = $null
function Invoke-PortalHttp { param($Connection, $Uri, $Form); $script:posted = [pscustomobject]@{Uri=$Uri; Form=$Form.Clone()}; return [pscustomobject]@{Status=302} }
function Test-Internet { return $script:online }
$script:Portal = [uri]'https://portal.example.edu/auth?ticket=a%2Bb'
$c = [pscustomobject]@{Adapter='form'; LoginPath='/api/login'; UsernameField='user'; PasswordField='pass'; Username='dummy'; Password='p&a+ss'; ExtraFields='{"service":"internet"}'; PortalUrl=$script:Portal.AbsoluteUri; Ssid='test'; Wired=$true}
$script:online=$true
Invoke-ConfiguredLogin $null $c
Assert ($script:posted.Uri.AbsoluteUri -eq 'https://portal.example.edu/api/login') 'Custom adapter keeps configured origin'
Assert ($script:posted.Form.user -eq 'dummy' -and $script:posted.Form.pass -eq 'p&a+ss' -and $script:posted.Form.service -eq 'internet') 'Custom field names and static parameters are preserved'
$script:online=$false
$blocked=$false
try { Invoke-ConfiguredLogin $null $c } catch { $blocked=$_.Exception.Data['StopMonitor'] -eq $true }
Assert $blocked 'Unverified form submission pauses instead of repeatedly sending credentials'
$c.LoginPath='https://other.example/login'; $script:posted=$null
try { Invoke-ConfiguredLogin $null $c } catch { }
Assert ($null -eq $script:posted) 'Cross-origin endpoint never receives credentials'
Assert (Test-ConfiguredWifi $c) 'Wired mode bypasses Wi-Fi APIs'
Set-ServicePortal $c $null
Assert ($script:Portal.AbsoluteUri -eq $c.PortalUrl) 'Custom form portal query is preserved verbatim'
Write-Host 'Adapter checks passed.'
