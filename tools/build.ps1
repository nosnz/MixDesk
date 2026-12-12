# Builds MixDesk (self-contained, x64) and the installer. Usage: powershell -File tools\build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Get-Process MixDesk -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-Item -Recurse -Force "$root\publish" -ErrorAction SilentlyContinue
dotnet publish "$root\src\MixDesk\MixDesk.csproj" -c Release -r win-x64 --self-contained true `
    -p:PublishReadyToRun=true -p:DebugType=none -o "$root\publish" -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { Write-Warning "Inno Setup 6 not found; app is in $root\publish"; return }
& $iscc /Q "$root\installer\MixDesk.iss"
if ($LASTEXITCODE -ne 0) { throw "installer build failed" }
Get-ChildItem "$root\dist\*.exe" | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
