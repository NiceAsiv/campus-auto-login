param(
    [switch]$Setup,
    [switch]$Diagnose,
    [switch]$Once,
    [switch]$Uninstall,
    [switch]$LibraryOnly,
    [switch]$ServiceMode
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$script:Root = $PSScriptRoot
$script:CredentialFile = ''
$script:StartupFile = ''
if ($ServiceMode) {
    # LocalSystem has no interactive user's Startup folder (and may have no LOCALAPPDATA).
    # Resolve only machine-wide paths before the service worker enters its error handler.
    $script:DataDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'CampusAutoLogin'
} else {
    $script:DataDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'XJTUEIE-AutoLogin'
    $script:CredentialFile = Join-Path $script:DataDir 'credential.xml'
    $startupDirectory = [Environment]::GetFolderPath('Startup')
    if ($startupDirectory) { $script:StartupFile = Join-Path $startupDirectory 'XJTUEIE-AutoLogin.vbs' }
}
$script:LogFile = Join-Path $script:DataDir 'monitor.log'
$script:Portal = [uri]'http://10.182.0.3:8080/portal?ssid=XJTUEIE_5G&url=http%3A%2F%2Fwww.msftconnecttest.com%2Fredirect'
$script:Base = 'http://10.182.0.3:8080/PortalServer/'
$script:SSID = 'XJTUEIE_5G'

function Write-Log([string]$Message) {
    $null = New-Item -ItemType Directory -Path $script:DataDir -Force
    if ((Test-Path $script:LogFile) -and (Get-Item $script:LogFile).Length -gt 1MB) {
        Move-Item -LiteralPath $script:LogFile -Destination ($script:LogFile + '.old') -Force
    }
    $line = '{0:yyyy-MM-dd HH:mm:ss} {1}' -f (Get-Date), $Message
    Add-Content -LiteralPath $script:LogFile -Value $line -Encoding UTF8
    if ($ServiceMode) { [CampusAutoLogin.Store]::Status($Message) }
    Write-Host $line
}

function New-PortalClient {
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.UseProxy = $false
    $handler.CookieContainer = New-Object System.Net.CookieContainer
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(10)
    $client.DefaultRequestHeaders.UserAgent.ParseAdd('Mozilla/5.0 XJTUEIE-AutoLogin/1.0')
    return [pscustomobject]@{ Client = $client; Handler = $handler }
}

function Assert-PortalOrigin([uri]$Uri) {
    if ($Uri.Scheme -ne $script:Portal.Scheme -or $Uri.Host -ne $script:Portal.Host -or $Uri.Port -ne $script:Portal.Port) {
        throw '认证页面跳转到了其他服务器，已停止，未向该地址发送账号密码。'
    }
}

function Invoke-PortalHttp($Connection, [uri]$Uri, [hashtable]$Form) {
    $request = New-Object System.Net.Http.HttpRequestMessage
    try {
        $request.RequestUri = $Uri
        if ($null -eq $Form) {
            $request.Method = [System.Net.Http.HttpMethod]::Get
        } else {
            Assert-PortalOrigin $Uri
            $request.Method = [System.Net.Http.HttpMethod]::Post
            $encoded = @($Form.GetEnumerator() | ForEach-Object {
                [uri]::EscapeDataString([string]$_.Key) + '=' + [uri]::EscapeDataString([string]$_.Value)
            }) -join '&'
            $request.Content = New-Object System.Net.Http.StringContent($encoded, [Text.Encoding]::UTF8, 'application/x-www-form-urlencoded')
            $request.Headers.Referrer = $script:Portal
            $request.Headers.Add('X-Requested-With', 'XMLHttpRequest')
            $cookie = $Connection.Handler.CookieContainer.GetCookies($Uri)['XSRF-TOKEN']
            if ($cookie) { $request.Headers.Add('X-XSRF-TOKEN', [uri]::UnescapeDataString($cookie.Value)) }
        }
        try { $response = $Connection.Client.SendAsync($request).GetAwaiter().GetResult() }
        catch { throw '网络请求超时或连接中断，将稍后重试。' }
        try {
            return [pscustomobject]@{
                Status = [int]$response.StatusCode
                Body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                Location = $response.Headers.Location
            }
        } finally { $response.Dispose() }
    } finally { $request.Dispose() }
}

function Get-PortalPage($Connection, [uri]$Uri) {
    for ($i = 0; $i -lt 5; $i++) {
        Assert-PortalOrigin $Uri
        $result = Invoke-PortalHttp $Connection $Uri
        if ($result.Status -ge 300 -and $result.Status -lt 400 -and $result.Location) {
            $Uri = New-Object uri($Uri, $result.Location)
            continue
        }
        if ($result.Status -ne 200) { throw "认证页面 HTTP $($result.Status)" }
        return $result.Body
    }
    throw '认证页面跳转次数过多。'
}

function Invoke-PortalApi($Connection, [string]$Action, [hashtable]$Form) {
    $result = Invoke-PortalHttp $Connection ([uri]($script:Base + $Action)) $Form
    if ($result.Status -ne 200) { throw "认证接口 HTTP $($result.Status)" }
    try { return ($result.Body | ConvertFrom-Json) }
    catch { throw '认证接口未返回有效 JSON；可能是网络未连接或页面版本已变化。' }
}

function Get-JsValue([string]$Html, [string]$Name) {
    $pattern = '\b' + [regex]::Escape($Name) + '\s*=\s*[''"]([^''"]*)[''"]'
    $match = [regex]::Match($Html, $pattern)
    if ($match.Success) { return $match.Groups[1].Value.Replace('\/', '/') }
    return ''
}

function Initialize-Portal($Connection) {
    $html = Get-PortalPage $Connection $script:Portal
    $clientMac = Get-JsValue $html 'clientmac'
    if (-not $clientMac) { $clientMac = 'null' }
    $query = Get-JsValue $html 'queryStr_value'
    if (-not $query) { $query = $script:Portal.Query.TrimStart('?') }
    $redirect = Invoke-PortalApi $Connection ('webRedirectManagement!getRedirectUrl.action?usermac=' + [uri]::EscapeDataString($clientMac)) @{
        clientUrl = $script:Portal.GetLeftPart([UriPartial]::Authority)
        clientIp = ''; isWeiXinAuth = 'N'; browseLanguage = 'zh-cn'; wxauth = ''
        queryStringForNotFound = $query
    }
    for ($i = 0; $redirect.data.needWait -and $i -lt 3; $i++) {
        Start-Sleep -Seconds 1
        $redirect = Invoke-PortalApi $Connection 'webRedirectManagement!getRedirectUrlAfterWait.action' @{
            clientUrl = $script:Portal.GetLeftPart([UriPartial]::Authority); lastTime = ($i -eq 2).ToString().ToLowerInvariant()
        }
    }
    if ($redirect.data.needWait -or $redirect.data.needSAMLSSO -or -not $redirect.data.url) {
        throw '门户尚未就绪或要求统一身份认证，请先手动打开认证网页。'
    }
    $authUri = New-Object uri($script:Portal, [string]$redirect.data.url)
    $html = Get-PortalPage $Connection $authUri
    if ((Get-JsValue $html 'ssid_var') -ne $script:SSID) { throw '当前页面不是目标 Wi-Fi 的认证页。' }
    $configId = Get-JsValue $html '_configId'
    if (-not $configId) { throw '未找到页面配置 ID，门户页面可能已经更新。' }
    $config = Invoke-PortalApi $Connection 'Webauth/webAuthAction!getCustomPageConfig.action' @{customPageConfigId = $configId}
    if (-not $config.data.config) { throw '无法读取认证配置。' }
    $token = [string]$config.data.randomStr
    if ($token -and -not $Connection.Handler.CookieContainer.GetCookies([uri]$script:Base)['XSRF-TOKEN']) {
        $cookie = New-Object System.Net.Cookie('XSRF-TOKEN', $token, '/PortalServer')
        $Connection.Handler.CookieContainer.Add([uri]$script:Base, $cookie)
    }
    return [pscustomobject]@{
        Html = $html; Config = $config; Uri = $authUri
        ClientIp = Get-JsValue $html 'client_ip'; UserMac = Get-JsValue $html 'user_mac'
    }
}

function Test-Internet($Connection) {
    $probes = @(
        @{Uri = 'http://www.msftconnecttest.com/connecttest.txt'; Expected = 'Microsoft Connect Test'},
        @{Uri = 'http://www.msftncsi.com/ncsi.txt'; Expected = 'Microsoft NCSI'}
    )
    if ($script:ProbeUrl) { $probes = @(@{Uri = $script:ProbeUrl; Expected = $script:ProbeExpected}) }
    foreach ($probe in $probes) {
        try {
            $result = Invoke-PortalHttp $Connection ([uri]$probe.Uri)
            if ($result.Status -eq 200 -and $result.Body.Trim() -ceq $probe.Expected) { return $true }
        } catch { }
    }
    return $false
}

function Assert-AuthResponse($Response) {
    if ($Response.sessionTimeOut -or $Response.data -eq 'session_timeout') { throw '认证会话超时。' }
    if ($Response.message -or $Response.success -ne $true) {
        # Never log server text: it may echo account details. Stop on rejection to avoid account lockout.
        $errorObject = New-Object InvalidOperationException('服务器拒绝认证（可能是账号、密码、验证码或账号状态问题）。请手动检查后重新启动。')
        $errorObject.Data['StopMonitor'] = $true
        throw $errorObject
    }
}

function Invoke-Login($Connection, $Context, [pscredential]$Credential) {
    $form = @{
        userName = $Credential.UserName; password = $Credential.GetNetworkCredential().Password
        authType = ''; validCode = ''; valideCodeFlag = 'false'; authLan = 'zh_CN'
        hasValidateNextUpdatePassword = 'true'; rememberPwd = 'false'; browserFlag = 'zh'
        hasCheckCode = 'false'; checkcode = ''; hasRsaToken = 'false'; rsaToken = ''
        autoLogin = 'false'; userMac = $Context.UserMac; isBoardPage = 'false'
        disablePortalMac = 'false'; overdueHour = '0'; overdueMinute = '0'
        isAccountMsgAuth = ''; validCodeForAuth = ''; isAgreeCheck = '0'; urlString = ''
    }
    if ($Context.Config.data.browserFlag) { $form.browserFlag = [string]$Context.Config.data.browserFlag }
    if ($Context.ClientIp) { $form.clientIp = $Context.ClientIp }
    $browserFlag = $form.browserFlag
    try { $result = Invoke-PortalApi $Connection 'Webauth/webAuthAction!login.action' $form }
    finally { $form.password = ''; $form.Clear() }
    Assert-AuthResponse $result
    if ($result.data.httpPortalAuth) {
        $errorObject = New-Object InvalidOperationException('门户要求设备端二次认证，请手动登录并反馈该提示。')
        $errorObject.Data['StopMonitor'] = $true
        throw $errorObject
    }
    if ($result.data.portalAuth) {
        for ($i = 0; $i -lt 10; $i++) {
            Start-Sleep -Seconds 2
            $params = @{browserFlag = $browserFlag; userMac = $Context.UserMac}
            if ($Context.ClientIp) { $params.clientIp = $Context.ClientIp }
            $sync = Invoke-PortalApi $Connection 'Webauth/webAuthAction!syncPortalAuthResult.action' $params
            Assert-AuthResponse $sync
            if ($sync.data.portalAuthStatus -eq 1) { return }
            if ($sync.data.portalAuthStatus -ne 0) {
                $errorObject = New-Object InvalidOperationException('网络设备拒绝认证，请检查账号状态后重新启动。')
                $errorObject.Data['StopMonitor'] = $true
                throw $errorObject
            }
        }
        throw '等待网络设备认证结果超时。'
    }
}

function Set-AutoStart {
    $launcher = Join-Path $script:DataDir 'launch.vbs'
    $scriptPath = Join-Path $script:Root 'portal.ps1'
    $command = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $scriptPath + '"'
    $vbs = 'CreateObject("WScript.Shell").Run "' + $command.Replace('"', '""') + '", 0, False'
    Set-Content -LiteralPath $launcher -Value $vbs -Encoding Unicode
    Copy-Item -LiteralPath $launcher -Destination $script:StartupFile -Force
    Start-Process -FilePath 'wscript.exe' -ArgumentList ('"' + $launcher + '"') -WindowStyle Hidden
}

function Start-Monitor {
    $mutex = New-Object System.Threading.Mutex($false, 'Local\XJTUEIE-AutoLogin')
    $ownsMutex = $false
    try {
        try { $ownsMutex = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $ownsMutex = $true }
        if (-not $ownsMutex) { Write-Host '自动认证程序已在运行。'; return }
        if (-not (Test-Path $script:CredentialFile)) { throw '尚未配置账号。请先双击 setup.cmd。' }
        $credential = Import-Clixml -LiteralPath $script:CredentialFile
        if ($credential -isnot [pscredential]) { throw '账号文件无效，请重新运行 setup.cmd。' }
        $failures = 0
        $previousState = ''
        Write-Log '后台监测已启动，每 30 秒检查一次网络。'
        do {
            if (-not (Test-Path $script:CredentialFile)) { Write-Log '配置已移除，监测结束。'; break }
            $delay = 30
            $connection = New-PortalClient
            try {
                if (Test-Internet $connection) {
                    if ($previousState -ne 'online') { Write-Log '网络正常。'; $previousState = 'online' }
                    $failures = 0
                } else {
                    # A second failed check avoids authenticating on a short interruption.
                    Start-Sleep -Seconds 3
                    if (-not (Test-Internet $connection)) {
                        $context = Initialize-Portal $connection
                        Write-Log '检测到断网，尝试重新认证。'
                        $credential = Import-Clixml -LiteralPath $script:CredentialFile
                        Invoke-Login $connection $context $credential
                        Start-Sleep -Seconds 3
                        if (-not (Test-Internet $connection)) { throw '已提交认证，但外网检测仍未通过。' }
                        Write-Log '重新认证成功，已恢复联网。'
                        $previousState = 'online'; $failures = 0
                    }
                }
            } catch {
                $failures++
                $previousState = 'offline'
                Write-Log $_.Exception.Message
                if ($_.Exception.Data['StopMonitor']) {
                    Write-Log '已停止自动重试，避免反复提交错误凭据。'
                    if ($Once) { throw }
                    return
                }
                $delay = [int][Math]::Min(600, 30 * [Math]::Pow(2, [Math]::Min($failures, 5)))
                Write-Log "等待 $delay 秒后再次检测。"
                if ($Once) { throw }
            } finally { $connection.Client.Dispose() }
            if (-not $Once) { Start-Sleep -Seconds $delay }
        } while (-not $Once)
    } finally {
        if ($ownsMutex) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

function Set-ServicePortal($Config, $Connection) {
    $address = [string]$Config.PortalUrl
    if ([string]::IsNullOrWhiteSpace($address)) {
        $probe = Invoke-PortalHttp $Connection ([uri]'http://www.msftconnecttest.com/connecttest.txt')
        if ($probe.Status -ge 300 -and $probe.Status -lt 400 -and $probe.Location) {
            $discovered = New-Object uri([uri]'http://www.msftconnecttest.com/connecttest.txt', $probe.Location)
        } else {
            $baseAddress = Get-JsValue $probe.Body 'basePath_var'
            if (-not $baseAddress) { throw '未能自动发现认证地址，请在配置窗口填写认证网址。' }
            $discovered = New-Object uri([uri]$baseAddress, '/portal')
        }
        # Automatic discovery is limited to private IPv4 addresses. Explicit addresses are user configured.
        $ip = $null
        if (-not [Net.IPAddress]::TryParse($discovered.Host, [ref]$ip)) { throw '自动发现的门户不是内网 IP，请手动填写认证地址。' }
        $bytes = $ip.GetAddressBytes()
        $private = $bytes.Length -eq 4 -and ($bytes[0] -eq 10 -or ($bytes[0] -eq 172 -and $bytes[1] -ge 16 -and $bytes[1] -le 31) -or ($bytes[0] -eq 192 -and $bytes[1] -eq 168))
        if (-not $private -or $discovered.Scheme -notin @('http', 'https') -or $discovered.UserInfo) { throw '自动发现的门户地址不符合内网地址要求，请手动填写。' }
        $address = $discovered.AbsoluteUri
    }
    Add-Type -AssemblyName System.Web
    $builder = New-Object UriBuilder($address)
    if ($Config.Adapter -eq 'form') {
        $script:Portal = $builder.Uri
        $script:SSID = [string]$Config.Ssid
        return
    }
    $query = [Web.HttpUtility]::ParseQueryString($builder.Query)
    $query['ssid'] = [string]$Config.Ssid
    if (-not $query['url']) { $query['url'] = 'http://www.msftconnecttest.com/redirect' }
    $builder.Query = (@($query.AllKeys | Where-Object { $null -ne $_ } | ForEach-Object {
        [uri]::EscapeDataString([string]$_) + '=' + [uri]::EscapeDataString([string]$query[$_])
    }) -join '&')
    $script:Portal = $builder.Uri
    $script:Base = $script:Portal.GetLeftPart([UriPartial]::Authority) + '/PortalServer/'
    $script:SSID = [string]$Config.Ssid
}

function Get-ServiceConfiguration { return [CampusAutoLogin.Store]::Load() }
function Test-ConfiguredWifi($Config) {
    if ($Config.Wired) { return $true }
    return [CampusAutoLogin.NativeWifi]::EnsureConnected($Config.Ssid, $Config.WifiPassword, $Config.WifiMode)
}

function Invoke-ConfiguredLogin($Connection, $Config) {
    if ($Config.Adapter -ne 'form') {
        $context = Initialize-Portal $Connection
        $credential = New-Object pscredential($Config.Username, (ConvertTo-SecureString $Config.Password -AsPlainText -Force))
        Invoke-Login $Connection $context $credential
        return
    }
    # Simple form adapter intentionally does not guess JavaScript encryption or dynamic challenge protocols.
    $endpoint = New-Object uri($script:Portal, [string]$Config.LoginPath)
    Assert-PortalOrigin $endpoint
    $null = Get-PortalPage $Connection $script:Portal
    $form = @{}
    $extra = $Config.ExtraFields | ConvertFrom-Json
    foreach ($property in $extra.PSObject.Properties) { $form[$property.Name] = [string]$property.Value }
    $form[$Config.UsernameField] = $Config.Username
    $form[$Config.PasswordField] = $Config.Password
    try { $result = Invoke-PortalHttp $Connection $endpoint $form } finally { $form.Clear() }
    if ($result.Status -lt 200 -or $result.Status -ge 400) { throw '认证接口请求失败，请检查登录路径和网络状态。' }
    Start-Sleep -Seconds 3
    if (-not (Test-Internet $Connection)) {
        $errorObject = New-Object InvalidOperationException('表单已提交但联网验证未通过，已暂停自动提交。请检查字段、账号或是否需要验证码。')
        $errorObject.Data['StopMonitor'] = $true
        throw $errorObject
    }
}

function Start-ServiceMonitor([string]$AssemblyPath = (Join-Path $PSScriptRoot 'CampusAutoLogin.exe')) {
    $null = [Reflection.Assembly]::LoadFrom($AssemblyPath)
    $script:DataDir = [CampusAutoLogin.Store]::DataDir
    $script:LogFile = Join-Path $script:DataDir 'monitor.log'
    $failures = 0
    $previousState = ''
    Write-Log '系统服务检测已启动，正在连接指定 Wi-Fi。'
    while ($true) {
        $delay = 30
        $config = $null
        $connection = $null
        try {
            $config = Get-ServiceConfiguration
            $script:ProbeUrl = $config.ProbeUrl
            $script:ProbeExpected = $config.ProbeExpected
            $delay = $config.Interval
            if (-not (Test-ConfiguredWifi $config)) {
                if ($previousState -ne 'connecting') { Write-Log '正在连接指定 Wi-Fi，连接成功后自动认证。' }
                $previousState = 'connecting'
                $delay = 10
            } else {
                $connection = New-PortalClient
                if (Test-Internet $connection) {
                    if ($previousState -ne 'online') { Write-Log '指定 Wi-Fi 已连接，网络正常。' }
                    if ($ServiceMode) { [CampusAutoLogin.Store]::Status('联网检测正常，后台持续监测中。') }
                    $previousState = 'online'; $failures = 0
                } else {
                    Start-Sleep -Seconds 3
                    if (-not (Test-Internet $connection)) {
                        Set-ServicePortal $config $connection
                        Write-Log '检测到认证失效，正在重新登录。'
                        Invoke-ConfiguredLogin $connection $config
                        Start-Sleep -Seconds 3
                        if (-not (Test-Internet $connection)) { throw '已提交认证，但外网检测仍未通过。' }
                        Write-Log '自动认证成功，已恢复联网。'
                        $previousState = 'online'; $failures = 0
                    }
                }
            }
        } catch {
            $failures++; $previousState = 'offline'
            Write-Log $_.Exception.Message
            if ($_.Exception.Data['StopMonitor']) {
                Set-Content -LiteralPath (Join-Path $script:DataDir 'paused') -Value 'authentication rejected' -Encoding ASCII
                Write-Log '认证已暂停，请检查账号密码后在配置窗口点击“启动 / 重试”。'
                return
            }
            $delay = [int][Math]::Min(600, 30 * [Math]::Pow(2, [Math]::Min($failures, 5)))
            Write-Log "等待 $delay 秒后自动重试。"
        } finally {
            if ($connection) { $connection.Client.Dispose() }
            if ($config) { $config.Password = ''; $config.WifiPassword = '' }
            $credential = $null
        }
        Start-Sleep -Seconds $delay
    }
}

if ($LibraryOnly) { return }
if ($ServiceMode) {
    try { Start-ServiceMonitor; exit 0 }
    catch {
        try { Write-Log ('检测进程异常：' + $_.Exception.Message) } catch { }
        exit 1
    }
}
if ($Uninstall) {
    if (Test-Path $script:StartupFile) { Remove-Item -LiteralPath $script:StartupFile -Force }
    if (Test-Path $script:CredentialFile) { Remove-Item -LiteralPath $script:CredentialFile -Force }
    Write-Host '已取消登录自启动并删除保存的账号密码；后台程序会在下次检测时退出（最长约 10 分钟）。日志保留。'
} elseif ($Setup) {
    $null = New-Item -ItemType Directory -Path $script:DataDir -Force
    $credential = Get-Credential -Message '请输入 XJTU_STU / XJTUEIE_5G 校园网账号密码（仅保存到当前 Windows 用户）'
    if ($null -eq $credential -or [string]::IsNullOrWhiteSpace($credential.UserName) -or $credential.Password.Length -eq 0) { throw '未输入完整账号密码。' }
    $credential | Export-Clixml -LiteralPath $script:CredentialFile
    Set-AutoStart
    Write-Host '配置完成，已在后台启动，并设置为 Windows 用户登录后自动运行。'
    Write-Host "日志：$script:LogFile"
} elseif ($Diagnose) {
    $connection = New-PortalClient
    try {
        Write-Host ('外网检测：' + (Test-Internet $connection))
        $context = Initialize-Portal $connection
        Write-Host ('门户就绪：' + $context.Uri.GetLeftPart([UriPartial]::Path))
        Write-Host ('目标 Wi-Fi：' + $script:SSID)
        Write-Host ('认证配置可读取：' + [bool]$context.Config.data.config)
        Write-Host '诊断完成；未提交账号密码或进行登录。'
    } finally { $connection.Client.Dispose() }
} else { Start-Monitor }
