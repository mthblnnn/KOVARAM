# Génère app.ico (marque KOVARAM : pastille d'accent + puce mémoire) avec System.Drawing.
# Usage : powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\make-icon.ps1
param(
    [string]$OutFile = (Join-Path (Split-Path $PSScriptRoot -Parent) 'app.ico')
)

Add-Type -AssemblyName System.Drawing

function New-RoundedPath([System.Drawing.RectangleF]$rect, [float]$radius) {
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $d = [Math]::Min($radius * 2, [Math]::Min($rect.Width, $rect.Height))
    $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
    $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
    $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
    $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = New-Object System.Collections.ArrayList
$accent = [System.Drawing.Color]::FromArgb(0x25, 0x63, 0xEB)
$white = [System.Drawing.Color]::White

foreach ($s in $sizes) {
    $bmp = [System.Drawing.Bitmap]::new($s, $s)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $g.TranslateTransform([float]($s*.06), [float]($s*.15))
    $g.ScaleTransform([float]($s*.88/577), [float]($s*.88/577))
    $path = [Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddPolygon([Drawing.Point[]]@("0,0","123,0","123,216","366,0","576,0","0,463"))
    $path.AddPolygon([Drawing.Point[]]@("248,295","353,213","577,437","394,437"))
    $brush = [Drawing.Drawing2D.LinearGradientBrush]::new($path.GetBounds(), [Drawing.Color]::FromArgb(200,181,255), [Drawing.Color]::FromArgb(78,93,242), [float]45)
    $g.FillPath($brush, $path)
    $g.Dispose()
    $ms = [System.IO.MemoryStream]::new()
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngs.Add(@{ Size = $s; Bytes = $ms.ToArray() })
    $ms.Dispose()
    $bmp.Dispose()
    $path.Dispose(); $brush.Dispose()
}

$fs = [System.IO.File]::Create($OutFile)
$bw = [System.IO.BinaryWriter]::new($fs)
$bw.Write([UInt16]0)                    # réservé
$bw.Write([UInt16]1)                    # type 1 = icône
$bw.Write([UInt16]$pngs.Count)          # nombre d'images

$offset = 6 + 16 * $pngs.Count
foreach ($img in $pngs) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }
    $bw.Write([byte]$dim)               # largeur
    $bw.Write([byte]$dim)               # hauteur
    $bw.Write([byte]0)                  # couleurs de palette
    $bw.Write([byte]0)                  # réservé
    $bw.Write([UInt16]1)                # plans
    $bw.Write([UInt16]32)               # bits par pixel
    $bw.Write([UInt32]$img.Bytes.Length) # taille des données
    $bw.Write([UInt32]$offset)           # offset des données
    $offset += $img.Bytes.Length
}
foreach ($img in $pngs) {
    $bw.Write($img.Bytes)
}
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
"icône générée : $OutFile ($($pngs.Count) tailles)"
