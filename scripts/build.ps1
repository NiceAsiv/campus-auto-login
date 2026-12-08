param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$version = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'VERSION must contain a semantic version, for example 1.3.0.' }
$output = Join-Path $root ('artifacts\' + $version)
$null = New-Item -ItemType Directory -Path $output -Force
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $output 'CampusAutoLogin.exe'
$versionSource = Join-Path $output 'Version.g.cs'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpfReferences = @('PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll') | ForEach-Object { '/reference:' + (Join-Path $framework ('WPF\' + $_)) }
$metadata = '[assembly: System.Reflection.AssemblyVersion("' + $version + '.0")]' + "`r`n" + '[assembly: System.Reflection.AssemblyFileVersion("' + $version + '.0")]'
Set-Content -LiteralPath $versionSource -Value $metadata -Encoding UTF8
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ "/out:$exe" "/win32manifest:$root\src\app.manifest" "/win32icon:$root\assets\app.ico" "/resource:$root\assets\app.ico,app.ico" "/resource:$root\assets\logo.png,logo.png" "/resource:$root\src\MainWindow.xaml,MainWindow.xaml" $wpfReferences /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.ServiceProcess.dll /reference:System.Security.dll /reference:System.Web.Extensions.dll /reference:System.Xml.dll "/resource:$root\src\portal.ps1,portal.ps1" "$root\src\CampusAutoLogin.cs" "$root\src\DesktopUi.cs" $versionSource
if ($LASTEXITCODE -ne 0) { throw '编译失败。' }
Write-Host "已生成 $exe"
