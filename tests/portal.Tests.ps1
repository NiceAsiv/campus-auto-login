# Offline tests; no real credentials, login requests, startup changes or sleeps.
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $repoRoot 'src\portal.ps1') -LibraryOnly
$script:Passed = 0
function Assert($Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:Passed++
    Write-Host "PASS: $Message"
}

Assert ((Get-JsValue 'var _configId = "dynamic-id";' '_configId') -eq 'dynamic-id') 'Parse quoted dynamic config'
Assert ((Get-JsValue "var ssid_var = 'XJTUEIE_5G';" 'ssid_var') -eq 'XJTUEIE_5G') 'Parse single quoted SSID'
Assert ((Get-JsValue 'var ignored = "value";' 'missing') -eq '') 'Missing variable is empty'
Assert ((Get-JsValue 'var address = "http:\/\/10.182.0.3";' 'address') -eq 'http://10.182.0.3') 'Decode escaped slashes'

foreach ($uri in @('http://example.com/steal', 'http://10.182.0.3:8081/', 'https://10.182.0.3:8080/')) {
    $blocked = $false
    try { Assert-PortalOrigin ([uri]$uri) } catch { $blocked = $true }
    Assert $blocked "Reject a different origin: $uri"
}
Assert-PortalOrigin $script:Portal

foreach ($response in @(
    [pscustomobject]@{success = $false; message = 'secret echoed by server'; data = @{}},
    [pscustomobject]@{success = $true; message = 'wrong password'; data = @{}},
    [pscustomobject]@{success = $false; message = $null; data = @{LOCKED = 'true'}}
)) {
    $blocked = $false
    try { Assert-AuthResponse $response } catch {
        $blocked = $_.Exception.Data['StopMonitor'] -eq $true -and $_.Exception.Message -notmatch 'secret echoed'
    }
    Assert $blocked 'Stop on rejected authentication without echoing server data'
}

# Exact body and status are required; a successful HTTP response alone is insufficient.
function Invoke-PortalHttp { return $script:FakeHttp }
$script:FakeHttp = [pscustomobject]@{Status = 200; Body = '<html>please login</html>'; Location = $null}
Assert (-not (Test-Internet $null)) 'Captive login HTML is offline'
$script:FakeHttp = [pscustomobject]@{Status = 302; Body = 'Microsoft Connect Test'; Location = '/portal'}
Assert (-not (Test-Internet $null)) 'Redirect is offline even with matching body'
$script:FakeHttp = [pscustomobject]@{Status = 200; Body = 'Microsoft Connect Test'; Location = $null}
Assert (Test-Internet $null) 'Expected connectivity response is online'

$script:Calls = @()
function Start-Sleep { param($Seconds) }
function Invoke-PortalApi {
    param($Connection, $Action, $Form)
    $script:Calls += [pscustomobject]@{Action = $Action; Form = $Form.Clone()}
    if ($Action -like '*syncPortal*') {
        return [pscustomobject]@{success = $true; data = @{portalAuthStatus = 1}}
    }
    return [pscustomobject]@{success = $true; data = @{portalAuth = $true; httpPortalAuth = $false}}
}
$credential = New-Object pscredential('test-account', (ConvertTo-SecureString 'dummy-p&a+ss' -AsPlainText -Force))
$context = [pscustomobject]@{UserMac = 'test-mac'; ClientIp = '10.0.0.2'; Config = @{data = @{browserFlag = 'zh'}}}
Invoke-Login $null $context $credential
Assert ($script:Calls.Count -eq 2) 'Login is followed by device authentication polling'
Assert ($script:Calls[0].Form.password -ceq 'dummy-p&a+ss') 'Password reaches login form intact'
Assert ($script:Calls[1].Form.browserFlag -eq 'zh') 'Polling retains browser language after secret cleanup'
Assert (-not $script:Calls[1].Form.ContainsKey('password')) 'Polling does not resend password'
Assert ($script:Calls[0].Form.clientIp -eq '10.0.0.2') 'Login retains dynamic client IP'

# Actual local HTTP server verifies encoding, cookies, XSRF header, and redirect handling.
# Restore the production HTTP function by importing definitions again.
. (Join-Path $repoRoot 'src\portal.ps1') -LibraryOnly
$listener = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Loopback, 0)
$listener.Start()
$port = $listener.LocalEndpoint.Port
$script:Portal = [uri]"http://127.0.0.1:$port/portal"
$connection = New-PortalClient
try {
    $connection.Handler.CookieContainer.Add($script:Portal, (New-Object Net.Cookie('XSRF-TOKEN', 'test-token', '/')))
    $server = [PowerShell]::Create()
    $null = $server.AddScript({
        param($listener)
        $socket = $listener.AcceptTcpClient()
        $stream = $socket.GetStream()
        $reader = New-Object IO.StreamReader($stream, [Text.Encoding]::UTF8)
        $header = ''
        do { $line = $reader.ReadLine(); $header += $line + "`n" } while ($line -ne '')
        $length = [int]([regex]::Match($header, '(?im)^Content-Length: (\d+)').Groups[1].Value)
        $buffer = New-Object char[] $length
        $read = 0
        while ($read -lt $length) { $read += $reader.Read($buffer, $read, $length - $read) }
        $body = -join $buffer
        $bytes = [Text.Encoding]::ASCII.GetBytes("HTTP/1.1 302 Found`r`nLocation: http://example.com/`r`nContent-Length: 0`r`nConnection: close`r`n`r`n")
        $stream.Write($bytes, 0, $bytes.Length)
        $socket.Close()
        [pscustomobject]@{Header = $header; Body = $body}
    }).AddArgument($listener)
    $pending = $server.BeginInvoke()
    $response = Invoke-PortalHttp $connection $script:Portal @{userName = 'test'; password = 'p&a+ss'}
    $captured = $server.EndInvoke($pending)[0]
    Assert ($response.Status -eq 302) 'HTTP helper does not follow POST redirect'
    Assert ($captured.Header -match 'Cookie: XSRF-TOKEN=test-token') 'Cookie container preserves session cookies'
    Assert ($captured.Header -match 'X-XSRF-TOKEN: test-token') 'HTTP helper sends XSRF header'
    Assert ($captured.Body -match 'password=p%26a%2Bss') 'HTTP helper encodes special password characters'
    $server.Dispose()
} finally { $listener.Stop(); $connection.Client.Dispose() }
Write-Host "All $script:Passed assertions passed."
