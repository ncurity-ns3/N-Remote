$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
$publish = Join-Path $root 'artifacts\publish-win-x64'
$deps = Join-Path $root 'artifacts\installer-deps'
$webview = Join-Path $deps 'webview2-standalone-x64.exe'
$iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'
if (-not (Test-Path $iscc)) { $iscc = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' }
if (-not (Test-Path $iscc)) { throw 'Inno Setup ISCC.exe was not found.' }
if (-not (Test-Path $webview)) { throw "Missing offline WebView2 installer: $webview" }

& $dotnet publish (Join-Path $root 'src\Ncurity.Terminal.App\Ncurity.Terminal.App.csproj') -c Release -r win-x64 --self-contained true -o $publish --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed: $LASTEXITCODE" }

New-Item -ItemType Directory -Force -Path (Join-Path $root 'artifacts\installer') | Out-Null
& $iscc (Join-Path $PSScriptRoot 'NcurityTerminal.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed: $LASTEXITCODE" }
