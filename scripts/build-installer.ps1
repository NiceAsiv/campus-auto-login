$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'build.ps1')
$compiler = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
if (-not (Test-Path $compiler)) { throw '请先安装 Inno Setup 6，再运行此构建脚本。' }
$root = Split-Path $PSScriptRoot -Parent
$version = (Get-Content -LiteralPath (Join-Path $root 'VERSION') -Raw).Trim()
& $compiler ("/DAppVersion=$version") (Join-Path $root 'installer\installer.iss')
if ($LASTEXITCODE -ne 0) { throw '安装程序构建失败。' }
$output = Join-Path $root ('artifacts\' + $version)
$lines = Get-ChildItem -LiteralPath $output -Filter '*.exe' | Sort-Object Name | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name
}
Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Value $lines -Encoding ASCII
