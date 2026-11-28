# Builds dist\Piqsel_mac_AppleSilicon.zip and dist\Piqsel_mac_Intel.zip on Windows:
# publishes the Avalonia app for each Mac CPU, assembles Piqsel.app with the macOS AI engine,
# ad-hoc signs it with rcodesign (Apple Silicon refuses unsigned code) and zips it with Unix
# permissions intact.
# Usage: powershell -ExecutionPolicy Bypass -File tools\build-mac.ps1
param(
    [string]$Dotnet = (Join-Path $PSScriptRoot '..\..\.tools\dotnet\dotnet.exe'),
    [string]$Rcodesign = (Join-Path $PSScriptRoot '..\..\.downloads\rcodesign\x\apple-codesign-0.29.0-x86_64-pc-windows-msvc\rcodesign.exe'),
    [string]$MacEngine = (Join-Path $PSScriptRoot '..\engine-mac'),
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $Rcodesign)) { $Rcodesign = (Get-Command rcodesign -ErrorAction SilentlyContinue).Source }
if (-not $Rcodesign) { throw 'rcodesign not found: install it from https://github.com/indygreg/apple-platform-rs/releases or pass -Rcodesign' }
if (-not (Test-Path (Join-Path $MacEngine 'realesrgan-ncnn-vulkan'))) { throw 'macOS engine missing: run tools\get-engine.ps1 first' }

$project = Join-Path $root 'mac\Piqsel.Mac\Piqsel.Mac.csproj'
$work = Join-Path $root 'publish-mac'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

foreach ($target in @(@{ Rid = 'osx-arm64'; Name = 'AppleSilicon' }, @{ Rid = 'osx-x64'; Name = 'Intel' })) {
    $rid = $target.Rid
    Write-Host "> Publishing for $rid..."
    $out = Join-Path $work "$rid\bin"
    if (Test-Path (Join-Path $work $rid)) { Remove-Item -Recurse -Force (Join-Path $work $rid) }
    Push-Location (Split-Path $project)   # mac\ resolves the newer SDK that Avalonia 12 needs
    try {
        & $Dotnet publish $project -c Release -r $rid --self-contained true -o $out -p:UseAppHost=true -p:DebugType=none -p:PublishSingleFile=true -v q -nologo
        if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $rid" }
    }
    finally { Pop-Location }
    # ONNX Runtime's package also drops its Windows DLLs into the output when building on Windows.
    Get-ChildItem $out -Filter *.dll | Remove-Item
    if (-not (Test-Path (Join-Path $out 'libonnxruntime.dylib'))) { throw "libonnxruntime.dylib missing for $rid" }

    Write-Host '> Assembling Piqsel.app...'
    $stage = Join-Path $work "$rid\stage"
    $app = Join-Path $stage 'Piqsel.app'
    $macos = Join-Path $app 'Contents\MacOS'
    $resources = Join-Path $app 'Contents\Resources'
    New-Item -ItemType Directory -Force $macos, (Join-Path $macos 'engine'), (Join-Path $resources 'models') | Out-Null
    Copy-Item -Recurse "$out\*" $macos
    Copy-Item (Join-Path $root 'installer\mac\Info.plist') (Join-Path $app 'Contents\Info.plist')
    Copy-Item (Join-Path $root 'installer\mac\piqsel.icns') $resources
    Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.txt') $resources
    Copy-Item (Join-Path $MacEngine 'realesrgan-ncnn-vulkan') (Join-Path $macos 'engine')
    Copy-Item (Join-Path $MacEngine 'models\realesrgan-x4plus.*'), (Join-Path $MacEngine 'models\realesrgan-x4plus-anime.*') (Join-Path $resources 'models')
    Copy-Item (Join-Path $root 'src\Piqsel\Assets\Models\*.onnx') (Join-Path $resources 'models')
    Copy-Item (Join-Path $root 'installer\mac\How to install.txt') $stage

    # Apple requires Contents/MacOS to hold only code; anything else breaks the signature seal.
    $notCode = Get-ChildItem -Recurse -File $macos | Where-Object {
        $fs = [IO.File]::OpenRead($_.FullName); $magic = New-Object byte[] 4; [void]$fs.Read($magic, 0, 4); $fs.Close()
        -not (@('CAFEBABE', 'CFFAEDFE', 'CEFAEDFE') -contains (($magic | ForEach-Object { $_.ToString('X2') }) -join ''))
    }
    if ($notCode) { throw "Non-code files in Contents/MacOS: $($notCode.Name -join ', ')" }

    Write-Host '> Ad-hoc signing...'
    & $Rcodesign sign $app
    if ($LASTEXITCODE -ne 0) { throw 'rcodesign failed' }
    # Ad-hoc signatures carry no certificate, so `rcodesign verify` (which expects one) doesn't
    # apply. Check instead that every binary is signed and the seal covers the resources.
    foreach ($binary in Get-ChildItem -Recurse -File $macos) {
        if (-not (& $Rcodesign print-signature-info $binary.FullName 2>&1 | Select-String 'ADHOC' -Quiet)) { throw "Unsigned: $($binary.Name)" }
    }
    $seal = Get-Content -Raw (Join-Path $app 'Contents\_CodeSignature\CodeResources')
    foreach ($sealed in 'Resources/models/realesrgan-x4plus.bin', 'Resources/models/nsfw-vit-tiny-384.onnx', 'Resources/piqsel.icns', 'MacOS/engine/realesrgan-ncnn-vulkan') {
        if (-not $seal.Contains($sealed)) { throw "Not sealed: $sealed" }
    }

    Write-Host '> Zipping...'
    $zip = Join-Path $dist "Piqsel_mac_$($target.Name).zip"
    if (Test-Path $zip) { Remove-Item $zip }
    & $Python -I (Join-Path $PSScriptRoot 'zip-mac.py') $stage $zip
    if ($LASTEXITCODE -ne 0) { throw 'zip failed' }
    Write-Host ("> Done: {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
}
