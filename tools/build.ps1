# Builds dist\Piqsel_Setup_x64.exe: publishes the self-contained app, then compiles the installer.
# Usage: powershell -ExecutionPolicy Bypass -File tools\build.ps1
param(
    [string]$Dotnet = (Join-Path $PSScriptRoot '..\..\.tools\dotnet\dotnet.exe'),
    [string]$Iscc = (Join-Path $PSScriptRoot '..\..\.tools\inno\ISCC.exe')
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $Iscc)) { $Iscc = 'ISCC.exe' }

$publish = Join-Path $root 'publish'
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }

Write-Host '> Publishing Piqsel (Release, win-x64, self-contained)...'
Push-Location (Join-Path $root 'src')   # src\global.json pins the .NET 8 SDK for the WPF app
try {
    & $Dotnet publish (Join-Path $root 'src\Piqsel\Piqsel.csproj') -c Release -o $publish -p:DebugType=none -p:PublishReadyToRun=true -v q -nologo
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
}
finally { Pop-Location }

Write-Host '> Compiling installer...'
& $Iscc /Q (Join-Path $root 'installer\piqsel.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compile failed' }

$setup = Get-Item (Join-Path $root 'dist\Piqsel_Setup_x64.exe')
Write-Host ("> Done: {0} ({1:N1} MB)" -f $setup.FullName, ($setup.Length / 1MB))
