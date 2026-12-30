<#
    Disegna l'icona dell'app (uno schermo con due cursori di regolazione) e la salva in src\RdpHostSettings\Assets.
    Serve solo per cambiare l'icona: i file prodotti sono già nel repository.
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$assets = Join-Path $PSScriptRoot '..\src\RdpHostSettings\Assets'

function New-RoundedRectangle([float]$x, [float]$y, [float]$width, [float]$height, [float]$radius) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $size = 2 * $radius
    $path.AddArc($x, $y, $size, $size, 180, 90)
    $path.AddArc($x + $width - $size, $y, $size, $size, 270, 90)
    $path.AddArc($x + $width - $size, $y + $height - $size, $size, $size, 0, 90)
    $path.AddArc($x, $y + $height - $size, $size, $size, 90, 90)
    $path.CloseFigure()
    return $path
}

# Disegna su una griglia di 32 unità. Sotto i 24 pixel c'è un cursore solo, altrimenti non si legge.
function New-Frame([int]$pixels) {
    $scale = 4
    $large = New-Object System.Drawing.Bitmap ($pixels * $scale), ($pixels * $scale)
    $g = [System.Drawing.Graphics]::FromImage($large)
    $g.SmoothingMode = 'AntiAlias'
    $g.ScaleTransform($pixels * $scale / 32, $pixels * $scale / 32)

    $start = [System.Drawing.Color]::FromArgb(255, 20, 148, 132)
    $end = [System.Drawing.Color]::FromArgb(255, 46, 72, 160)
    $area = New-Object System.Drawing.RectangleF 0, 0, 32, 32
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush $area, $start, $end, 45
    $g.FillPath($fill, (New-RoundedRectangle 1 1 30 30 7))

    $white = [System.Drawing.Brushes]::White
    $g.FillPath($white, (New-RoundedRectangle 5.5 7 21 14.5 2.5))
    $g.FillRectangle($white, 14, 21, 4, 3)
    $g.FillPath($white, (New-RoundedRectangle 10.5 23.3 11 2.2 1.1))

    $line = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 33, 110, 146))
    $sliders = @{ 11.8 = 19.5; 16.8 = 12.5 }
    if ($pixels -lt 24) { $sliders = @{ 14.3 = 18.5 } }
    $half = if ($pixels -lt 24) { 1.1 } else { 0.8 }
    $radius = if ($pixels -lt 24) { 3 } else { 2.2 }
    foreach ($y in $sliders.Keys) {
        $knob = $sliders[$y]
        $g.FillPath($line, (New-RoundedRectangle 9 ($y - $half) 14 (2 * $half) $half))
        $g.FillEllipse($line, $knob - $radius, $y - $radius, 2 * $radius, 2 * $radius)
        if ($pixels -ge 24) { $g.FillEllipse($white, $knob - 1.1, $y - 1.1, 2.2, 2.2) }
    }
    $g.Dispose()

    $frame = New-Object System.Drawing.Bitmap $pixels, $pixels
    $g = [System.Drawing.Graphics]::FromImage($frame)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.DrawImage($large, 0, 0, $pixels, $pixels)
    $g.Dispose()
    $large.Dispose()
    return $frame
}

function Get-PngBytes($frame) {
    $stream = New-Object System.IO.MemoryStream
    $frame.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $stream.ToArray()
}

# Fino a 128 pixel il formato classico, che leggono tutti gli strumenti; a 256 un PNG.
function Get-BitmapBytes($frame) {
    $size = $frame.Width
    $stream = New-Object System.IO.MemoryStream
    $writer = New-Object System.IO.BinaryWriter $stream
    $writer.Write([int]40); $writer.Write([int]$size); $writer.Write([int]($size * 2))
    $writer.Write([int16]1); $writer.Write([int16]32)
    1..6 | ForEach-Object { $writer.Write([int]0) }
    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) { $writer.Write($frame.GetPixel($x, $y).ToArgb()) }
    }
    $maskStride = [int][Math]::Ceiling($size / 32) * 4
    $writer.Write((New-Object byte[] ($maskStride * $size)))
    $writer.Flush()
    return , $stream.ToArray()
}

$images = foreach ($size in 16, 20, 24, 32, 40, 48, 64, 128, 256) {
    $frame = New-Frame $size
    $bytes = if ($size -eq 256) { Get-PngBytes $frame } else { Get-BitmapBytes $frame }
    if ($size -eq 256) { $frame.Save((Join-Path $assets 'AppIcon.png'), [System.Drawing.Imaging.ImageFormat]::Png) }
    $frame.Dispose()
    [pscustomobject]@{ Size = $size; Bytes = $bytes }
}

$output = New-Object System.IO.MemoryStream
$writer = New-Object System.IO.BinaryWriter $output
$writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $side = [byte]($image.Size % 256)
    $writer.Write($side); $writer.Write($side); $writer.Write([int16]0)
    $writer.Write([int16]1); $writer.Write([int16]32)
    $writer.Write([int]$image.Bytes.Length); $writer.Write([int]$offset)
    $offset += $image.Bytes.Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
$writer.Flush()
[System.IO.File]::WriteAllBytes((Join-Path $assets 'AppIcon.ico'), $output.ToArray())
"Icona salvata in $assets"
