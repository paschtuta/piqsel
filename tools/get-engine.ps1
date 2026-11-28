# Downloads the Real-ESRGAN engine (not stored in git) from its official release and puts it
# where the builds expect it:
#   src\Piqsel\engine\   Windows engine + models (also used by the Mac app when run on Windows)
#   engine-mac\          macOS engine + models, used by tools\build-mac.ps1
# Usage: powershell -ExecutionPolicy Bypass -File tools\get-engine.ps1
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = 'Tls12'
$root = Split-Path -Parent $PSScriptRoot
$release = 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0'
$models = 'realesrgan-x4plus.bin', 'realesrgan-x4plus.param', 'realesrgan-x4plus-anime.bin', 'realesrgan-x4plus-anime.param'

$targets = @(
    @{ Zip = 'realesrgan-ncnn-vulkan-20220424-windows.zip'; Sha256 = 'ABC02804E17982A3BE33675E4D471E91EA374E65B70167ABC09E31ACB412802D'
       Dest = 'src\Piqsel\engine'; Files = 'realesrgan-ncnn-vulkan.exe', 'vcomp140.dll' },
    @{ Zip = 'realesrgan-ncnn-vulkan-20220424-macos.zip'; Sha256 = 'E0AD05580ABFEB25F8D8FB55AAF7BEDF552C375B5B4D9BD3C8D59764D2CC333A'
       Dest = 'engine-mac'; Files = @('realesrgan-ncnn-vulkan') }
)

$temp = Join-Path ([IO.Path]::GetTempPath()) ('piqsel-engine-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $temp | Out-Null
try {
    foreach ($t in $targets) {
        $zip = Join-Path $temp $t.Zip
        Write-Host "> Downloading $($t.Zip)..."
        Invoke-WebRequest "$release/$($t.Zip)" -OutFile $zip -UseBasicParsing
        if ((Get-FileHash $zip -Algorithm SHA256).Hash -ne $t.Sha256) { throw "Checksum mismatch for $($t.Zip)" }

        $unpacked = Join-Path $temp ([IO.Path]::GetFileNameWithoutExtension($t.Zip))
        Expand-Archive $zip $unpacked -Force
        $dest = Join-Path $root $t.Dest
        New-Item -ItemType Directory -Force (Join-Path $dest 'models') | Out-Null
        foreach ($f in $t.Files) { Copy-Item (Join-Path $unpacked $f) $dest -Force }
        foreach ($m in $models) { Copy-Item (Join-Path $unpacked "models\$m") (Join-Path $dest 'models') -Force }
        Write-Host "> Installed to $($t.Dest)"
    }
}
finally {
    Remove-Item -Recurse -Force $temp -ErrorAction SilentlyContinue
}
