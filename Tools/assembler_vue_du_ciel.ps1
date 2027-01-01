# Recolle les carreaux pris par « --aerial=dossier » en une vue du ciel, avec et sans les noms.
#   powershell -File Tools/assembler_vue_du_ciel.ps1 -dossier C:/carreaux -sortie C:/carte
param([string]$dossier, [string]$sortie, [double]$echelle = 0.5)
Add-Type -AssemblyName System.Drawing
$facts = Get-Content "$dossier/places_1.json" -Raw -Encoding UTF8 | ConvertFrom-Json
$side = [int]($facts.tile * $echelle)
$map = New-Object Drawing.Bitmap ([int]($side * $facts.columns)), ([int]($side * $facts.rows)), ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g = [Drawing.Graphics]::FromImage($map)
$g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
$edge = New-Object Drawing.Imaging.ImageAttributes; $edge.SetWrapMode([Drawing.Drawing2D.WrapMode]::TileFlipXY)
for ($y = 0; $y -lt $facts.rows; $y++) { for ($x = 0; $x -lt $facts.columns; $x++) {
    $tile = [Drawing.Image]::FromFile("$dossier/${y}_$x.png")
    $g.DrawImage($tile, (New-Object Drawing.Rectangle ($x * $side), ($y * $side), $side, $side), 0, 0, $tile.Width, $tile.Height, [Drawing.GraphicsUnit]::Pixel, $edge)
    $tile.Dispose()
} }
$jpg = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
$fine = New-Object Drawing.Imaging.EncoderParameters 1; $fine.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 90L
$map.Save("$sortie - sans noms.jpg", $jpg, $fine)

$colors = @{ city = 'Gold'; village = 'White'; fallen = 'LightSalmon'; dungeon = 'DeepSkyBlue' }
$center = New-Object Drawing.StringFormat; $center.Alignment = 'Center'
foreach ($place in $facts.places) {
    $kind, $name, $px, $py = $place
    if (-not $colors[$kind]) { continue }
    $size = if ($kind -eq 'city') { 74 } elseif ($kind -eq 'dungeon') { 40 } else { 56 }
    $x = [single]($px * $echelle); $y = [single]($py * $echelle)
    $path = New-Object Drawing.Drawing2D.GraphicsPath
    # Le nom passe dessous quand un porche de donjon est juste au-dessus du village.
    $under = $kind -ne 'dungeon' -and ($facts.places | Where-Object { $_[0] -eq 'dungeon' -and [Math]::Abs($_[2] - $px) -lt 300 -and ($py - $_[3]) -gt 0 -and ($py - $_[3]) -lt 300 })
    $top = if ($under) { $y + 130 } elseif ($kind -eq 'dungeon') { $y - $size * 1.3 - 24 } else { $y - $size * 1.3 - 70 }
    $path.AddString($name, (New-Object Drawing.FontFamily 'Segoe UI'), 1, $size, (New-Object Drawing.PointF $x, $top), $center)
    if ($kind -eq 'dungeon') { $path.AddEllipse($x - 13, $y - 13, 26, 26) }
    $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(225, 10, 14, 26)), ($size / 4); $pen.LineJoin = 'Round'
    $g.DrawPath($pen, $path); $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::($colors[$kind]))), $path)
}
# Échelle et nord.
$m = $facts.detail * $echelle; $bottom = $map.Height - 70
$white = New-Object Drawing.Pen ([Drawing.Color]::White), 10
$font = New-Object Drawing.Font 'Segoe UI', 46, ([Drawing.FontStyle]::Bold), ([Drawing.GraphicsUnit]::Pixel)
$g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(190, 10, 14, 26))), 30, $bottom - 90, [int](100 * $m + 80), 130)
$g.DrawLine($white, 70, $bottom, [int](70 + 100 * $m), $bottom); $g.DrawString('100 m   (nord en haut)', $font, [Drawing.Brushes]::White, 60, $bottom - 76)
$map.Save("$sortie.jpg", $jpg, $fine)
$small = New-Object Drawing.Bitmap $map, ([int]($map.Width / 4)), ([int]($map.Height / 4)); $small.Save("$dossier/apercu.png")
