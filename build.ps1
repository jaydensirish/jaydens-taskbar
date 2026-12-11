# Builds Jayden's Taskbar into .\app and starts it.
#   .\build.ps1            build and start
#   .\build.ps1 -NoStart   build only
#   .\build.ps1 -Shot      start in screenshot mode (glass shows up in screenshots, frozen)
param([switch]$NoStart, [switch]$Shot)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'app\JaydensTaskbar.exe'

if (Test-Path $exe) {
    & $exe --quit
    Get-Process JaydensTaskbar -ErrorAction SilentlyContinue | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
}

# no -o: the output folder (.\app) is set in the project, because an absolute path with the apostrophe breaks MSBuild
dotnet publish (Join-Path $PSScriptRoot 'JaydensTaskbar.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

if (-not $NoStart) {
    if ($Shot) { Start-Process $exe -ArgumentList '--shot' } else { Start-Process $exe }
}
