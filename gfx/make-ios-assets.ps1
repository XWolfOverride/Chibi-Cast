# Genera los recursos de iOS/iPadOS de la aplicación web a partir de la mascota: iconos de pantalla de inicio
# (clients/web/ios/touch-icon-*.png) e imágenes de arranque de iPad en vertical y horizontal (ios/splash-*.png).
# Uso: powershell -File gfx/make-ios-assets.ps1
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$src = [System.Drawing.Image]::FromFile((Join-Path $PSScriptRoot 'mascota-512.png'))
$out = Join-Path $root 'clients/web/ios'
New-Item -ItemType Directory -Force $out | Out-Null

# Color de fondo: el de los bordes de la mascota (así el cuadrado se funde con el lienzo del arranque).
$bmp = New-Object System.Drawing.Bitmap $src
$samples = @($bmp.GetPixel(2, 2), $bmp.GetPixel(509, 2), $bmp.GetPixel(2, 509), $bmp.GetPixel(509, 509), $bmp.GetPixel(256, 2), $bmp.GetPixel(256, 509))
$bg = [System.Drawing.Color]::FromArgb(255, [int](($samples | ForEach-Object R | Measure-Object -Average).Average),
    [int](($samples | ForEach-Object G | Measure-Object -Average).Average), [int](($samples | ForEach-Object B | Measure-Object -Average).Average))
"Fondo: #{0:x2}{1:x2}{2:x2}" -f $bg.R, $bg.G, $bg.B

# Copia de la mascota con los bordes difuminados (transparencia): en el arranque se funde con el fondo sin dejar un cuadro.
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public static class Feather {
    public static Bitmap Apply(Bitmap src, int feather) {
        var b = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) g.DrawImage(src, 0, 0, src.Width, src.Height);
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var buf = new byte[Math.Abs(d.Stride) * b.Height];
        Marshal.Copy(d.Scan0, buf, 0, buf.Length);
        for (int y = 0; y < b.Height; y++)
            for (int x = 0; x < b.Width; x++) {
                double e = Math.Min(Math.Min(x, b.Width - 1 - x), Math.Min(y, b.Height - 1 - y));
                double t = Math.Min(1.0, e / feather);
                buf[y * d.Stride + x * 4 + 3] = (byte)Math.Round(255 * t * t * (3 - 2 * t));
            }
        Marshal.Copy(buf, 0, d.Scan0, buf.Length);
        b.UnlockBits(d);
        return b;
    }
}
"@
$soft = [Feather]::Apply($bmp, 28)

function New-Canvas([int]$w, [int]$h) {
    $b = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear($bg)
    return @($b, $g)
}

# Iconos: cuadrados y opacos (iOS rellena de negro lo transparente y redondea las esquinas él mismo).
foreach ($s in 180, 167, 152, 120) {
    $b, $g = New-Canvas $s $s
    $g.DrawImage($src, 0, 0, $s, $s)
    $b.Save((Join-Path $out "touch-icon-$s.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $b.Dispose()
}

# Arranque de iPad (JPEG: es una imagen pasajera): ancho x alto en píxeles, en vertical; el horizontal es el mismo girado.
$jpeg = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq "image/jpeg"
$jpegParams = New-Object System.Drawing.Imaging.EncoderParameters 1
$jpegParams.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 90L
$ipads = @(@(2048, 2732), @(1668, 2388), @(1668, 2224), @(1640, 2360), @(1620, 2160), @(1488, 2266), @(1536, 2048))
foreach ($d in $ipads) {
    foreach ($landscape in $false, $true) {
        $w = if ($landscape) { $d[1] } else { $d[0] }
        $h = if ($landscape) { $d[0] } else { $d[1] }
        $b, $g = New-Canvas $w $h
        $side = [int]([Math]::Min($w, $h) * 0.5)
        $g.DrawImage($soft, [int](($w - $side) / 2), [int](($h - $side) / 2), $side, $side)
        $name = "splash-$($d[0])x$($d[1])" + $(if ($landscape) { '-landscape' } else { '' }) + '.jpg'
        $b.Save((Join-Path $out $name), $jpeg, $jpegParams)
        $g.Dispose(); $b.Dispose()
    }
}
$src.Dispose(); $bmp.Dispose(); $soft.Dispose()
Get-ChildItem $out | Select-Object Name, Length | Format-Table -AutoSize | Out-String
