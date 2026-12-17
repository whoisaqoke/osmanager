$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function Get-Brush([System.Drawing.Color]$c) { return New-Object System.Drawing.SolidBrush $c }
function Get-Pen([System.Drawing.Color]$c, [float]$w = 2, [bool]$dashed = $false) {
    $p = New-Object System.Drawing.Pen $c, $w
    if ($dashed) { $p.DashStyle = [System.Drawing.Drawing2D.DashStyle]::Dash; $p.DashPattern = @(5, 3) }
    return $p
}

function New-UmlCanvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::White)
    return @{ Bitmap = $bmp; Graphics = $g }
}

function Save-UmlCanvas($canvas, [string]$path) {
    $canvas.Bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $canvas.Graphics.Dispose()
    $canvas.Bitmap.Dispose()
    "saved $path"
}

function New-UmlColors {
    return @{
        Ink = [System.Drawing.Color]::FromArgb(31, 42, 51)
        Line = [System.Drawing.Color]::FromArgb(70, 82, 92)
        Class = [System.Drawing.Color]::FromArgb(238, 241, 244)
        Interface = [System.Drawing.Color]::FromArgb(225, 237, 242)
        Static = [System.Drawing.Color]::FromArgb(235, 242, 238)
        Model = [System.Drawing.Color]::FromArgb(244, 242, 234)
        Node = [System.Drawing.Color]::FromArgb(247, 248, 249)
        Note = [System.Drawing.Color]::FromArgb(250, 247, 236)
        Bar = [System.Drawing.Color]::FromArgb(214, 223, 228)
        White = [System.Drawing.Color]::White
    }
}

function Draw-UmlText($g, [string]$text, $font, $color, [float]$x, [float]$y, [float]$w, [float]$h, [string]$align = 'Center', [bool]$italic = $false) {
    $brush = Get-Brush $color
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = if ($align -eq 'Left') { [System.Drawing.StringAlignment]::Near } elseif ($align -eq 'Right') { [System.Drawing.StringAlignment]::Far } else { [System.Drawing.StringAlignment]::Center }
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $style = [System.Drawing.FontStyle]::Regular
    if ($italic) { $style = [System.Drawing.FontStyle]::Italic }
    return @{ Brush = $brush; Format = $format; Font = $font; Style = $style }
}

function Draw-TextSimple($g, [string]$text, [string]$family, [float]$size, $color, [float]$x, [float]$y, [bool]$bold = $false, [bool]$italic = $false) {
    $style = [System.Drawing.FontStyle]::Regular
    if ($bold -and $italic) { $style = [System.Drawing.FontStyle]::Bold -bor [System.Drawing.FontStyle]::Italic }
    elseif ($bold) { $style = [System.Drawing.FontStyle]::Bold }
    elseif ($italic) { $style = [System.Drawing.FontStyle]::Italic }
    $font = New-Object System.Drawing.Font 'Times New Roman', $size, $style
    $brush = Get-Brush $color
    $g.DrawString($text, $font, $brush, $x, $y)
    $font.Dispose()
    $brush.Dispose()
}

function Draw-TextCentered($g, [string]$text, [string]$family, [float]$size, $color, [float]$x, [float]$y, [float]$w, [float]$h, [bool]$bold = $false, [bool]$italic = $false, [string]$align = 'Center') {
    $style = [System.Drawing.FontStyle]::Regular
    if ($bold -and $italic) { $style = [System.Drawing.FontStyle]::Bold -bor [System.Drawing.FontStyle]::Italic }
    elseif ($bold) { $style = [System.Drawing.FontStyle]::Bold }
    elseif ($italic) { $style = [System.Drawing.FontStyle]::Italic }
    $font = New-Object System.Drawing.Font $family, $size, $style
    $brush = Get-Brush $color
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = if ($align -eq 'Left') { [System.Drawing.StringAlignment]::Near } elseif ($align -eq 'Right') { [System.Drawing.StringAlignment]::Far } else { [System.Drawing.StringAlignment]::Center }
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rect = New-Object System.Drawing.RectangleF ([float]$x), ([float]$y), ([float]$w), ([float]$h)
    $g.DrawString($text, $font, $brush, $rect, $format)
    $font.Dispose()
    $brush.Dispose()
}

function Draw-ComboBoxText($g, [string]$text, [string]$family, [float]$size, $color, [float]$x, [float]$y, [float]$w, [float]$h, [bool]$bold = $false, [string]$align = 'Center') {
    $style = [System.Drawing.FontStyle]::Regular
    if ($bold) { $style = [System.Drawing.FontStyle]::Bold }
    $font = New-Object System.Drawing.Font $family, $size, $style
    $brush = Get-Brush $color
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = if ($align -eq 'Left') { [System.Drawing.StringAlignment]::Near } else { [System.Drawing.StringAlignment]::Center }
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rect = New-Object System.Drawing.RectangleF ([float]$x), ([float]$y), ([float]$w), ([float]$h)
    $g.DrawString($text, $font, $brush, $rect, $format)
    $font.Dispose()
    $brush.Dispose()
}

function Draw-ClassBox($g, $colors, [int]$x, [int]$y, [int]$w, [string]$name, [string]$stereotype, [string[]]$members, $fill) {
    $lineH = 20
    $pad = 9
    $headerH = 34
    if ($stereotype) { $headerH += 20 }
    $bodyH = 0
    if ($members -and $members.Count -gt 0) { $bodyH = $members.Count * $lineH + $pad }
    $h = $headerH + $bodyH

    $rect = New-Object System.Drawing.Rectangle $x, $y, $w, $h
    $brush = Get-Brush $fill
    $pen = Get-Pen $colors.Line 2
    $g.FillRectangle($brush, $rect)
    $g.DrawRectangle($pen, $rect)
    $brush.Dispose()

    $nameTop = $y + 4
    if ($stereotype) {
        Draw-TextCentered $g $stereotype 'Times New Roman' 14 $colors.Line $x ($y + 4) $w 18 $false $true
        $nameTop = $y + 22
    }
    Draw-TextCentered $g $name 'Times New Roman' 21 $colors.Ink $x $nameTop $w 30 $true $false

    if ($bodyH -gt 0) {
        $sepY = $y + $headerH
        $g.DrawLine($pen, $x, $sepY, $x + $w, $sepY)
        $ty = $sepY + 4
        foreach ($member in $members) {
            Draw-TextCentered $g $member 'Times New Roman' 14 $colors.Ink ($x + 10) $ty ($w - 16) 20 $false $false 'Left'
            $ty += $lineH
        }
    }

    $pen.Dispose()
    return ($y + $h)
}

function Draw-Polyline($g, $colors, $points, [bool]$dashed, [string]$startMarker, [string]$endMarker) {
    $pen = Get-Pen $colors.Ink 2 $dashed
    for ($i = 0; $i -lt $points.Count - 1; $i++) {
        $g.DrawLine($pen, [float]$points[$i][0], [float]$points[$i][1], [float]$points[$i + 1][0], [float]$points[$i + 1][1])
    }
    $pen.Dispose()

    if ($startMarker) {
        $x1 = [double]$points[0][0]; $y1 = [double]$points[0][1]
        $x2 = [double]$points[1][0]; $y2 = [double]$points[1][1]
        $dx = $x2 - $x1; $dy = $y2 - $y1
        $len = [Math]::Sqrt($dx * $dx + $dy * $dy)
        if ($len -gt 0) {
            $ux = $dx / $len; $uy = $dy / $len
            $px = -$uy; $py = $ux
            if ($startMarker -eq 'diamond') {
                $pts = @(
                    @($x1, $y1),
                    @(($x1 + $ux * 10 - $px * 6), ($y1 + $uy * 10 - $py * 6)),
                    @(($x1 + $ux * 20), ($y1 + $uy * 20)),
                    @(($x1 + $ux * 10 + $px * 6), ($y1 + $uy * 10 + $py * 6))
                )
                $ptsF = $pts | ForEach-Object { New-Object System.Drawing.PointF ([float]$_[0]), ([float]$_[1]) }
                $b = Get-Brush $colors.Ink
                $g.FillPolygon($b, $ptsF)
                $b.Dispose()
            }
        }
    }

    if ($endMarker) {
        $x1 = [double]$points[$points.Count - 2][0]; $y1 = [double]$points[$points.Count - 2][1]
        $x2 = [double]$points[$points.Count - 1][0]; $y2 = [double]$points[$points.Count - 1][1]
        $dx = $x2 - $x1; $dy = $y2 - $y1
        $len = [Math]::Sqrt($dx * $dx + $dy * $dy)
        if ($len -gt 0) {
            $ux = $dx / $len; $uy = $dy / $len
            $px = -$uy; $py = $ux
            if ($endMarker -eq 'triangle') {
                $pts = @(
                    @($x2, $y2),
                    @(($x2 - $ux * 14 + $px * 7), ($y2 - $uy * 14 + $py * 7)),
                    @(($x2 - $ux * 14 - $px * 7), ($y2 - $uy * 14 - $py * 7))
                )
                $ptsF = $pts | ForEach-Object { New-Object System.Drawing.PointF ([float]$_[0]), ([float]$_[1]) }
                $b = Get-Brush $colors.White
                $p = Get-Pen $colors.Ink 2
                $g.FillPolygon($b, $ptsF)
                $g.DrawPolygon($p, $ptsF)
                $b.Dispose(); $p.Dispose()
            }
            elseif ($endMarker -eq 'open' -or $endMarker -eq 'arrow') {
                $p = Get-Pen $colors.Ink 2
                $g.DrawLine($p, [float]$x2, [float]$y2, [float]($x2 - $ux * 11 + $px * 5), [float]($y2 - $uy * 11 + $py * 5))
                $g.DrawLine($p, [float]$x2, [float]$y2, [float]($x2 - $ux * 11 - $px * 5), [float]($y2 - $uy * 11 - $py * 5))
                $p.Dispose()
            }
            elseif ($endMarker -eq 'filledArrow') {
                $pts = @(
                    @($x2, $y2),
                    @(($x2 - $ux * 12 + $px * 5), ($y2 - $uy * 12 + $py * 5)),
                    @(($x2 - $ux * 12 - $px * 5), ($y2 - $uy * 12 - $py * 5))
                )
                $ptsF = $pts | ForEach-Object { New-Object System.Drawing.PointF ([float]$_[0]), ([float]$_[1]) }
                $b = Get-Brush $colors.Ink
                $g.FillPolygon($b, $ptsF)
                $b.Dispose()
            }
        }
    }
}

function Draw-Label($g, $colors, [string]$text, [float]$x, [float]$y, [float]$size = 15, [bool]$bold = $false) {
    Draw-TextSimple $g $text 'Times New Roman' $size $colors.Ink $x $y $bold $false
}
