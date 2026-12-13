# Dibuja el icono del programa (una gema dentro del aro de un nodo) y lo guarda en src/app.ico.
# powershell -STA -ExecutionPolicy Bypass -File tools/icon.ps1 [-Preview carpeta]
param([string]$Preview)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function Color($hex) { [Windows.Media.ColorConverter]::ConvertFromString($hex) }
function Fill($hex) { New-Object Windows.Media.SolidColorBrush (Color $hex) }
function Blend($a, $b) { New-Object Windows.Media.LinearGradientBrush (Color $a), (Color $b), 60 }
function Shape($path) { [Windows.Media.Geometry]::Parse($path) }

function Render([int]$size) {
    $v = New-Object Windows.Media.DrawingVisual
    $d = $v.RenderOpen()
    $d.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 256), ($size / 256)))
    $c = New-Object Windows.Point 128, 128
    $small = $size -le 24
    # Fondo y aro
    $d.DrawEllipse((Blend '#2B3038' '#14171B'), $null, $c, 126, 126)
    $ring = if ($small) { 20 } else { 13 }
    $d.DrawEllipse($null, (New-Object Windows.Media.Pen (Blend '#F3D9A0' '#A87C3C'), $ring), $c, (125 - $ring / 2), (125 - $ring / 2))
    if (-not $small) {
        # Cuatro engarces del aro, como los nodos del árbol
        foreach ($p in @(@(128, 12), @(244, 128), @(128, 244), @(12, 128))) {
            $x, $y = $p
            $d.DrawGeometry((Blend '#FFEBC0' '#B98B48'), (New-Object Windows.Media.Pen (Fill '#14171B'), 5), (Shape "M$x,$($y-17) L$($x+17),$y L$x,$($y+17) L$($x-17),$y Z"))
        }
    }
    # Gema: en los tamaños chicos, menos facetas y más grande
    if ($small) {
        $d.DrawGeometry((Fill '#4FD1B8'), $null, (Shape 'M128,44 L196,104 L128,212 L60,104 Z'))
        $d.DrawGeometry((Fill '#B5F3E4'), $null, (Shape 'M128,44 L128,212 L60,104 Z'))
    } else {
        $d.DrawGeometry((Fill '#0E6F64'), $null, (Shape 'M88,62 L168,62 L206,108 L128,208 L50,108 Z'))
        $d.DrawGeometry((Fill '#8FEBD6'), $null, (Shape 'M88,62 L50,108 L96,108 Z'))
        $d.DrawGeometry((Fill '#C9F8EC'), $null, (Shape 'M88,62 L128,62 L96,108 Z'))
        $d.DrawGeometry((Fill '#7FE3CD'), $null, (Shape 'M128,62 L160,108 L96,108 Z'))
        $d.DrawGeometry((Fill '#4FC9B2'), $null, (Shape 'M128,62 L168,62 L160,108 Z'))
        $d.DrawGeometry((Fill '#2FA592'), $null, (Shape 'M168,62 L206,108 L160,108 Z'))
        $d.DrawGeometry((Fill '#5CD6BF'), $null, (Shape 'M50,108 L96,108 L128,208 Z'))
        $d.DrawGeometry((Fill '#35B39E'), $null, (Shape 'M96,108 L160,108 L128,208 Z'))
        $d.DrawGeometry((Fill '#1B8576'), $null, (Shape 'M160,108 L206,108 L128,208 Z'))
    }
    $d.Pop(); $d.Close()
    $b = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $b.Render($v)
    $e = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b))
    $m = New-Object IO.MemoryStream
    $e.Save($m)
    , $m.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = foreach ($s in $sizes) { , (Render $s) }
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$at = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i] % 256
    $w.Write([byte]$s); $w.Write([byte]$s); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$at)
    $at += $images[$i].Length
}
foreach ($png in $images) { $w.Write([byte[]]$png) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot '..\src\app.ico'), $out.ToArray())
if ($Preview) { for ($i = 0; $i -lt $sizes.Count; $i++) { [IO.File]::WriteAllBytes((Join-Path $Preview "icon-$($sizes[$i]).png"), $images[$i]) } }
