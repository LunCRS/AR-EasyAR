param([string]$PlaceCode = 'DEMO-01')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$markerRoot = Split-Path -Parent $PSScriptRoot
$markerCatalog = Get-Content -LiteralPath (Join-Path $markerRoot 'Assets/CityBuilder/Resources/CommunityPlaces.json') -Raw | ConvertFrom-Json
$markerPlace = @($markerCatalog.places | Where-Object { $_.code -eq $PlaceCode })
if ($markerPlace.Count -ne 1 -or $PlaceCode -notmatch '^[A-Za-z0-9-]+$') { throw 'Unknown or invalid place code.' }
$markerPlace = $markerPlace[0]
$markerFolder = Join-Path $markerRoot 'Docs/CommunityMarkers'
$markerQr = [System.Drawing.Image]::FromFile((Join-Path $markerFolder ($PlaceCode + '-QR.png')))
$markerDpi = 300
$markerBitmap = [System.Drawing.Bitmap]::new(2480, 3508)
$markerBitmap.SetResolution($markerDpi, $markerDpi)
$markerGraphics = [System.Drawing.Graphics]::FromImage($markerBitmap)
$markerInk = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(21,43,58))
$markerPen = [System.Drawing.Pen]::new($markerInk.Color, 1)
$markerArrow = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(20,127,136), 2)
$markerTextFormat = [System.Drawing.StringFormat]::new()
$markerTextFormat.Alignment = [System.Drawing.StringAlignment]::Center
$markerTextFormat.LineAlignment = [System.Drawing.StringAlignment]::Near
function Add-MarkerText([string]$Value, [single]$X, [single]$Y, [single]$Size, [bool]$Bold = $false) {
    $markerStyle = if ($Bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
    $markerFont = [System.Drawing.Font]::new('Arial', $Size, $markerStyle, [System.Drawing.GraphicsUnit]::Pixel)
    try { $markerGraphics.DrawString($Value, $markerFont, $markerInk, [System.Drawing.PointF]::new($X,$Y), $markerTextFormat) }
    finally { $markerFont.Dispose() }
}
function Add-MarkerCross([single]$Y, [string]$Title) {
    $markerGraphics.DrawEllipse($markerPen, [single]98, [single]($Y-7), [single]14, [single]14)
    $markerGraphics.DrawLine($markerPen, [single]95, $Y, [single]115, $Y)
    $markerGraphics.DrawLine($markerPen, [single]105, [single]($Y-10), [single]105, [single]($Y+10))
    Add-MarkerText $Title 105 ($Y+10) 4.5 $true
}
try {
    $markerGraphics.Clear([System.Drawing.Color]::White)
    $markerGraphics.ScaleTransform([single]($markerDpi/25.4), [single]($markerDpi/25.4))
    $markerGraphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    Add-MarkerText ('WILDO - ' + $PlaceCode) 105 7 7 $true
    Add-MarkerText ($markerPlace.name + ' - frame v' + $markerPlace.coordinateVersion) 105 18 4
    $markerTarget = [single](250 - $markerPlace.directionDistance * 1000)
    if ($markerTarget -lt 35 -or $markerTarget -gt 140) { throw 'Direction target does not fit this A4 marker.' }
    $markerGraphics.DrawLine($markerArrow, [single]105, [single]230, [single]105, [single]($markerTarget+18))
    $markerGraphics.DrawLine($markerArrow, [single]105, [single]($markerTarget+18), [single]100, [single]($markerTarget+26))
    $markerGraphics.DrawLine($markerArrow, [single]105, [single]($markerTarget+18), [single]110, [single]($markerTarget+26))
    Add-MarkerCross $markerTarget 'FORWARD +Z'
    Add-MarkerCross 250 'ORIGIN (0,0,0)'
    Add-MarkerText 'Origin to target' 52 145 4
    Add-MarkerText (($markerPlace.directionDistance * 100).ToString('0.#') + ' cm') 52 152 5
    $markerGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $markerGraphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
    $markerGraphics.DrawImage($markerQr, [System.Drawing.RectangleF]::new(126,96,66,66))
    Add-MarkerText 'SCAN TO SELECT PLACE' 159 168 3.5
    Add-MarkerText 'Print A4 at 100% / Actual size. Fix flat. Do not move or rotate.' 105 275 3.5
    Add-MarkerText 'QR selects a place. Align manually using ORIGIN and FORWARD.' 105 283 3
    $markerPath = Join-Path $markerFolder ($PlaceCode + '-A4.png')
    $markerBitmap.Save($markerPath, [System.Drawing.Imaging.ImageFormat]::Png)
    Write-Output $markerPath
} finally {
    $markerGraphics.Dispose(); $markerBitmap.Dispose(); $markerQr.Dispose()
    $markerInk.Dispose(); $markerPen.Dispose(); $markerArrow.Dispose(); $markerTextFormat.Dispose()
}
