# Renders the Piqsel icon (.ico) and the installer wizard artwork with WPF.
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-art.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase

$root = Split-Path -Parent $PSScriptRoot
$assets = Join-Path $root 'src\Piqsel\Assets'
$art = Join-Path $root 'installer\art'
New-Item -ItemType Directory -Force $art | Out-Null

function C([string]$hex) { [Windows.Media.ColorConverter]::ConvertFromString($hex) }
function Brush([string]$hex) { $b = New-Object Windows.Media.SolidColorBrush (C $hex); $b.Freeze(); $b }
function Iris {
    $g = New-Object Windows.Media.LinearGradientBrush
    $g.StartPoint = '0,0'; $g.EndPoint = '1,1'
    $g.GradientStops.Add((New-Object Windows.Media.GradientStop (C '#B8AEFF'), 0))
    $g.GradientStops.Add((New-Object Windows.Media.GradientStop (C '#FFC2B0'), 0.55))
    $g.GradientStops.Add((New-Object Windows.Media.GradientStop (C '#A9E8D6'), 1))
    $g
}
function Rect($x, $y, $w, $h) { New-Object Windows.Rect $x, $y, $w, $h }

# Draws the mark (a lens / "q" whose handle breaks into pixels) in a 96-unit box at (x, y).
# Keep in sync with Controls\LogoMark.cs.
function Draw-Mark($dc, $x, $y, $size, $inkBrush) {
    $k = $size / 96.0
    $ring = New-Object Windows.Media.GeometryGroup
    $ring.FillRule = 'EvenOdd'
    $center = New-Object Windows.Point ($x + 40 * $k), ($y + 40 * $k)
    $ring.Children.Add((New-Object Windows.Media.EllipseGeometry $center, (36 * $k), (36 * $k)))
    $ring.Children.Add((New-Object Windows.Media.EllipseGeometry $center, (16 * $k), (16 * $k)))
    $dc.DrawGeometry($inkBrush, $null, $ring)
    $dc.DrawRoundedRectangle($inkBrush, $null, (Rect ($x + 62 * $k) ($y + 62 * $k) (18 * $k) (18 * $k)), (4.5 * $k), (4.5 * $k))
    $dc.DrawRoundedRectangle((Iris), $null, (Rect ($x + 84 * $k) ($y + 84 * $k) (12 * $k) (12 * $k)), (3 * $k), (3 * $k))
}

function Render($w, $h, [scriptblock]$draw) {
    $dv = New-Object Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    & $draw $dc $w $h
    $dc.Close()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap $w, $h, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($dv)
    $bmp
}

function Png-Bytes($bitmap) {
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $ms = New-Object IO.MemoryStream
    $enc.Save($ms)
    $ms.ToArray()
}

function Save-Bmp($bitmap, $path) {
    $rgb = New-Object Windows.Media.Imaging.FormatConvertedBitmap $bitmap, ([Windows.Media.PixelFormats]::Bgr24), $null, 0
    $enc = New-Object Windows.Media.Imaging.BmpBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($rgb))
    $fs = [IO.File]::Create($path)
    $enc.Save($fs)
    $fs.Close()
}

# ── App icon: ink squircle, white pixels, one iridescent pixel ──
$iconDraw = {
    param($dc, $w, $h)
    $s = $w / 256.0
    $bg = New-Object Windows.Media.LinearGradientBrush (C '#23252D'), (C '#0C0D10'), 90
    $inset = [Math]::Max(1, 10 * $s)
    $tile = Rect $inset $inset ($w - 2 * $inset) ($h - 2 * $inset)
    $dc.DrawRoundedRectangle($bg, $null, $tile, (58 * $s), (58 * $s))
    if ($w -ge 48) {
        $edge = New-Object Windows.Media.Pen (Brush '#1FFFFFFF'), ([Math]::Max(1, 3 * $s))
        $dc.DrawRoundedRectangle($null, $edge, $tile, (58 * $s), (58 * $s))
    }
    $mark = 146 * $s
    Draw-Mark $dc (($w - $mark) / 2 + 5 * $s) (($h - $mark) / 2 + 5 * $s) $mark (Brush '#FFFFFF')
}
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$images = foreach ($size in $sizes) { , (Png-Bytes (Render $size $size $iconDraw)) }

$ico = New-Object IO.MemoryStream
$bw = New-Object IO.BinaryWriter $ico
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $data = $images[$i]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $bw.Write([byte[]]$data) }
$bw.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'piqsel.ico'), $ico.ToArray())
[IO.File]::WriteAllBytes((Join-Path $art 'piqsel-256.png'), $images[-1])

# ── Installer artwork ──
$fontDir = [Uri]('file:///' + ($assets -replace '\\', '/') + '/Fonts/')
$outfit = New-Object Windows.Media.FontFamily $fontDir, './#Outfit'
$typeface = New-Object Windows.Media.Typeface $outfit, ([Windows.FontStyles]::Normal), ([Windows.FontWeights]::SemiBold), ([Windows.FontStretches]::Normal)

function Blob($dc, $cx, $cy, $r, $hex, $alpha = 'E6') {
    $g = New-Object Windows.Media.RadialGradientBrush
    $g.GradientStops.Add((New-Object Windows.Media.GradientStop (C ('#' + $alpha + $hex)), 0))
    $g.GradientStops.Add((New-Object Windows.Media.GradientStop (C ('#00' + $hex)), 1))
    $dc.DrawEllipse($g, $null, (New-Object Windows.Point $cx, $cy), $r, $r)
}

$wizardDraw = {
    param($dc, $w, $h)
    $s = $w / 164.0
    $dc.DrawRectangle((Brush '#0C0D10'), $null, (Rect 0 0 $w $h))
    Blob $dc (10 * $s) (40 * $s) (150 * $s) '7B6CFF' '3D'
    Blob $dc (170 * $s) (170 * $s) (120 * $s) 'FF8A6B' '26'
    Blob $dc (20 * $s) (310 * $s) (150 * $s) '4FD1B0' '24'
    $mark = 58 * $s
    Draw-Mark $dc (($w - $mark) / 2) (104 * $s) $mark (Brush '#F3F4F6')
    $text = New-Object Windows.Media.FormattedText 'piqsel', ([Globalization.CultureInfo]::InvariantCulture), ([Windows.FlowDirection]::LeftToRight), $typeface, (26 * $s), (Brush '#F3F4F6'), 1.0
    $dc.DrawText($text, (New-Object Windows.Point (($w - $text.Width) / 2), (178 * $s)))
    $tagFace = New-Object Windows.Media.Typeface $outfit, ([Windows.FontStyles]::Normal), ([Windows.FontWeights]::Normal), ([Windows.FontStretches]::Normal)
    $tag = New-Object Windows.Media.FormattedText 'every pixel, sharper', ([Globalization.CultureInfo]::InvariantCulture), ([Windows.FlowDirection]::LeftToRight), $tagFace, (10.5 * $s), (Brush '#8D929E'), 1.0
    $dc.DrawText($tag, (New-Object Windows.Point (($w - $tag.Width) / 2), (212 * $s)))
}
foreach ($pair in @(@(164, 314), @(205, 393), @(246, 471), @(328, 628))) {
    Save-Bmp (Render $pair[0] $pair[1] $wizardDraw) (Join-Path $art ("wizard-{0}.bmp" -f $pair[0]))
}

$smallDraw = {
    param($dc, $w, $h)
    $dc.DrawRectangle((Brush '#FFFFFF'), $null, (Rect 0 0 $w $h))
    $mark = $w * 0.62
    Draw-Mark $dc (($w - $mark) / 2) (($h - $mark) / 2) $mark (Brush '#111216')
}
foreach ($size in 55, 69, 83, 110) {
    Save-Bmp (Render $size $size $smallDraw) (Join-Path $art ("small-{0}.bmp" -f $size))
}

# ── macOS icon (.icns): Big Sur grid, an 824 px rounded square centered on a 1024 canvas ──
$macDraw = {
    param($dc, $w, $h)
    $s = $w / 1024.0
    $tile = Rect (100 * $s) (100 * $s) (824 * $s) (824 * $s)
    $shadow = New-Object Windows.Media.SolidColorBrush (C '#40000000')
    $dc.DrawRoundedRectangle($shadow, $null, (Rect (100 * $s) (112 * $s) (824 * $s) (824 * $s)), (185 * $s), (185 * $s))
    $bg = New-Object Windows.Media.LinearGradientBrush (C '#23252D'), (C '#0C0D10'), 90
    $dc.DrawRoundedRectangle($bg, $null, $tile, (185 * $s), (185 * $s))
    if ($w -ge 64) {
        $edge = New-Object Windows.Media.Pen (Brush '#1FFFFFFF'), ([Math]::Max(1, 6 * $s))
        $dc.DrawRoundedRectangle($null, $edge, $tile, (185 * $s), (185 * $s))
    }
    $mark = 470 * $s
    Draw-Mark $dc ((1024 * $s - $mark) / 2 + 16 * $s) ((1024 * $s - $mark) / 2 + 16 * $s) $mark (Brush '#FFFFFF')
}
$macDir = Join-Path $root 'installer\mac'
New-Item -ItemType Directory -Force $macDir | Out-Null
# OSType -> pixel size; PNG payloads are valid for all of these on macOS 10.7+.
$icnsTypes = [ordered]@{ icp4 = 16; icp5 = 32; icp6 = 64; ic07 = 128; ic08 = 256; ic09 = 512; ic10 = 1024; ic11 = 32; ic12 = 64; ic13 = 256; ic14 = 512 }
$rendered = @{}
$chunks = foreach ($type in $icnsTypes.Keys) {
    $px = $icnsTypes[$type]
    if (-not $rendered.ContainsKey($px)) { $rendered[$px] = Png-Bytes (Render $px $px $macDraw) }
    , @($type, $rendered[$px])
}
function BE([int]$v) { $b = [BitConverter]::GetBytes([int]$v); [Array]::Reverse($b); , $b }
$icns = New-Object IO.MemoryStream
$total = 8 + ($chunks | ForEach-Object { 8 + $_[1].Length } | Measure-Object -Sum).Sum
$icns.Write([Text.Encoding]::ASCII.GetBytes('icns'), 0, 4); $icns.Write((BE $total), 0, 4)
foreach ($chunk in $chunks) {
    $icns.Write([Text.Encoding]::ASCII.GetBytes($chunk[0]), 0, 4)
    $icns.Write((BE (8 + $chunk[1].Length)), 0, 4)
    $icns.Write($chunk[1], 0, $chunk[1].Length)
}
[IO.File]::WriteAllBytes((Join-Path $macDir 'piqsel.icns'), $icns.ToArray())
[IO.File]::WriteAllBytes((Join-Path $macDir 'piqsel-mac-1024.png'), $rendered[1024])

Get-ChildItem $art, (Join-Path $assets 'piqsel.ico'), $macDir | Select-Object Name, Length
