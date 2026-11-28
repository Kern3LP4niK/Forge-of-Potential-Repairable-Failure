[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# Draw the badge at 3x resolution and downsample it into the marketplace icon.
$art = [System.Drawing.Bitmap]::new(768, 768)
$g = [System.Drawing.Graphics]::FromImage($art)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.ScaleTransform(3, 3)

function Paint([string]$Color, [float[]]$Coordinates) {
    [System.Drawing.PointF[]]$points = for ($i = 0; $i -lt $Coordinates.Count; $i += 2) {
        [System.Drawing.PointF]::new($Coordinates[$i], $Coordinates[$i + 1])
    }
    $brush = [System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml($Color))
    try { $g.FillPolygon($brush, $points) } finally { $brush.Dispose() }
}

try {
    $g.Clear([System.Drawing.ColorTranslator]::FromHtml('#11161C'))
    Paint '#5B4536' @(22,8, 234,8, 248,22, 248,234, 234,248, 22,248, 8,234, 8,22)
    Paint '#171E26' @(23,12, 233,12, 244,23, 244,233, 233,244, 23,244, 12,233, 12,23)
    Paint '#3C3430' @(128,27, 215,77, 215,178, 128,228, 41,178, 41,77)
    Paint '#1B232C' @(128,30, 212,79, 212,176, 128,225, 44,176, 44,79)

    # Ember and sparks above two steel faces divided by a molten seam.
    Paint '#644132' @(128,47, 156,86, 128,120, 100,86)
    Paint '#D57D45' @(128,55, 149,86, 128,111, 107,86)
    Paint '#FFCB84' @(128,62, 141,86, 128,103, 115,86)
    Paint '#FFF0BE' @(128,70, 135,86, 128,97, 121,86)
    Paint '#F3AA63' @(82,69, 87,77, 82,85, 77,77)
    Paint '#F3AA63' @(174,65, 179,74, 174,83, 169,74)

    Paint '#0D131A' @(44,120, 217,120, 204,144, 165,153, 161,171, 180,187, 180,205, 76,205, 76,187, 95,171, 94,154, 65,147)
    Paint '#64777E' @(44,116, 217,116, 201,136, 171,144, 155,144, 152,169, 174,187, 174,197, 82,197, 82,187, 104,169, 101,146, 66,138)
    Paint '#A9BCBE' @(44,116, 217,116, 205,124, 61,124)
    Paint '#3B505B' @(66,138, 101,146, 104,169, 82,187, 174,187, 152,169, 155,144, 171,144, 201,136, 188,137, 156,137, 139,143, 115,139, 94,140)
    Paint '#91A6AC' @(86,188, 169,188, 174,197, 82,197)
    Paint '#251F20' @(123,114, 141,114, 134,133, 145,147, 131,168, 144,187, 136,198, 120,198, 126,188, 114,169, 129,146, 119,132)
    Paint '#EC934F' @(128,114, 136,114, 129,133, 139,146, 125,168, 138,187, 132,198, 125,198, 131,187, 119,169, 133,146, 124,132)
    Paint '#FFCC80' @(132,114, 136,114, 129,133, 139,146, 126,168, 135,187, 130,197, 127,197, 132,187, 123,169, 135,146, 126,132)

    $result = [System.Drawing.Bitmap]::new(256, 256)
    $output = [System.Drawing.Graphics]::FromImage($result)
    try {
        $output.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $output.DrawImage($art, 0, 0, 256, 256)
        $result.Save((Join-Path $PSScriptRoot 'icon.png'), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $output.Dispose(); $result.Dispose() }
}
finally { $g.Dispose(); $art.Dispose() }
