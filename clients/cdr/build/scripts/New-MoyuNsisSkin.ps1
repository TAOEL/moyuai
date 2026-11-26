param(
    [string]$OutputDirectory
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    throw "OutputDirectory is required."
}

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..\..")
$skinSource = Join-Path $repoRoot "installer\nsis\skin-src"
$outputRoot = [System.IO.Path]::GetFullPath($OutputDirectory)
$stageRoot = Join-Path $outputRoot "stage"
$skinZip = Join-Path $outputRoot "skin.zip"

Add-Type -AssemblyName System.Drawing

function New-RoundedPath {
    param([int]$X,[int]$Y,[int]$W,[int]$H,[int]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-Canvas {
    param([int]$Width,[int]$Height,[System.Drawing.Color]$Background)
    $bmp = New-Object System.Drawing.Bitmap $Width, $Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear($Background)
    return [pscustomobject]@{ Bitmap = $bmp; Graphics = $g }
}

function Save-Png {
    param([System.Drawing.Bitmap]$Bitmap,[string]$Path)
    $Bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
}

function Draw-Button {
    param(
        [string]$Path,
        [int]$Width,
        [int]$Height,
        [string]$BaseHex,
        [string]$EdgeHex,
        [switch]$TransparentIcon,
        [ValidateSet('none','folder','min','close','check')]
        [string]$Icon = 'none'
    )

    $c = New-Canvas -Width $Width -Height $Height -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g = $c.Graphics
    $base = [System.Drawing.ColorTranslator]::FromHtml($BaseHex)
    $edge = [System.Drawing.ColorTranslator]::FromHtml($EdgeHex)
    $rect = New-RoundedPath 0 0 $Width $Height 8
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 0,0,$Width,$Height), $base, ([System.Drawing.Color]::FromArgb($base.R, [Math]::Min(255, $base.G + 18), [Math]::Min(255, $base.B + 18))), 90
    $g.FillPath($brush, $rect)
    $pen = New-Object System.Drawing.Pen $edge, 1
    $g.DrawPath($pen, $rect)

    switch ($Icon) {
        'folder' {
            $pen2 = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(220,255,255,255), 1.8)
            $g.DrawRectangle($pen2, [int]($Width*0.27), [int]($Height*0.40), [int]($Width*0.42), [int]($Height*0.28))
            $g.DrawLine($pen2, [int]($Width*0.27), [int]($Height*0.42), [int]($Width*0.38), [int]($Height*0.28))
            $g.DrawLine($pen2, [int]($Width*0.38), [int]($Height*0.28), [int]($Width*0.50), [int]($Height*0.28))
        }
        'min' {
            $pen2 = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(245,255,255,255), 1.8)
            $g.DrawLine($pen2, [int]($Width*0.28), [int]($Height*0.52), [int]($Width*0.72), [int]($Height*0.52))
        }
        'close' {
            $pen2 = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(245,255,255,255), 1.8)
            $g.DrawLine($pen2, [int]($Width*0.30), [int]($Height*0.30), [int]($Width*0.70), [int]($Height*0.70))
            $g.DrawLine($pen2, [int]($Width*0.70), [int]($Height*0.30), [int]($Width*0.30), [int]($Height*0.70))
        }
        'check' {
            $pen2 = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(245,255,255,255), 2)
            $g.DrawLine($pen2, [int]($Width*0.26), [int]($Height*0.54), [int]($Width*0.42), [int]($Height*0.70))
            $g.DrawLine($pen2, [int]($Width*0.42), [int]($Height*0.70), [int]($Width*0.74), [int]($Height*0.32))
        }
    }

    Save-Png $c.Bitmap $Path
    $g.Dispose()
    $brush.Dispose()
    $pen.Dispose()
    $rect.Dispose()
    $c.Bitmap.Dispose()
}

function Draw-Checkbox {
    param([string]$Path,[switch]$Checked)
    $c = New-Canvas -Width 24 -Height 24 -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g = $c.Graphics
    $rect = New-RoundedPath 2 2 20 20 5
    $fill = if ($Checked) { [System.Drawing.Color]::FromArgb(255, 15, 118, 255) } else { [System.Drawing.Color]::FromArgb(255, 226, 232, 240) }
    $penColor = if ($Checked) { [System.Drawing.Color]::FromArgb(255, 15, 118, 255) } else { [System.Drawing.Color]::FromArgb(255, 203, 213, 225) }
    $g.FillPath((New-Object System.Drawing.SolidBrush $fill), $rect)
    $g.DrawPath((New-Object System.Drawing.Pen $penColor, 1), $rect)
    if ($Checked) {
        $pen2 = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(245,255,255,255), 2)
        $g.DrawLine($pen2, 7, 13, 10, 16)
        $g.DrawLine($pen2, 10, 16, 17, 8)
        $pen2.Dispose()
    }
    Save-Png $c.Bitmap $Path
    $g.Dispose(); $rect.Dispose(); $c.Bitmap.Dispose()
}

function Draw-Progress {
    param([string]$Bg,[string]$Fg)
    $bgc = New-Canvas -Width 560 -Height 8 -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g = $bgc.Graphics
    $bgPath = New-RoundedPath 0 0 560 8 4
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 226, 232, 240))), $bgPath)
    Save-Png $bgc.Bitmap $Bg
    $g.Dispose(); $bgPath.Dispose(); $bgc.Bitmap.Dispose()

    $fgc = New-Canvas -Width 560 -Height 8 -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g2 = $fgc.Graphics
    $fgPath = New-RoundedPath 0 0 560 8 4
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 0,0,560,8), ([System.Drawing.Color]::FromArgb(255, 15, 118, 255)), ([System.Drawing.Color]::FromArgb(255, 20, 184, 166)), 0
    $g2.FillPath($brush, $fgPath)
    Save-Png $fgc.Bitmap $Fg
    $brush.Dispose(); $g2.Dispose(); $fgPath.Dispose(); $fgc.Bitmap.Dispose()
}

function Draw-Background {
    param([string]$Path)
    $c = New-Canvas -Width 640 -Height 342 -Background ([System.Drawing.Color]::FromArgb(255, 14, 18, 32))
    $g = $c.Graphics

    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 0,0,640,342), ([System.Drawing.Color]::FromArgb(255, 12, 16, 32)), ([System.Drawing.Color]::FromArgb(255, 30, 43, 86)), 90
    $g.FillRectangle($bg, 0, 0, 640, 342)

    $accent1 = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 280,40,310,210), ([System.Drawing.Color]::FromArgb(235, 26, 112, 255)), ([System.Drawing.Color]::FromArgb(235, 0, 220, 210)), 35
    $accentPath1 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $accentPath1.AddPolygon(@(
        (New-Object System.Drawing.Point 238, 118),
        (New-Object System.Drawing.Point 480, 40),
        (New-Object System.Drawing.Point 585, 126),
        (New-Object System.Drawing.Point 324, 220)
    ))
    $g.FillPath($accent1, $accentPath1)

    $accent2 = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 60,86,360,170), ([System.Drawing.Color]::FromArgb(230, 255, 40, 118)), ([System.Drawing.Color]::FromArgb(230, 255, 130, 44)), 35
    $accentPath2 = New-Object System.Drawing.Drawing2D.GraphicsPath
    $accentPath2.AddPolygon(@(
        (New-Object System.Drawing.Point 72, 176),
        (New-Object System.Drawing.Point 322, 86),
        (New-Object System.Drawing.Point 440, 166),
        (New-Object System.Drawing.Point 184, 260)
    ))
    $g.FillPath($accent2, $accentPath2)

    $card1 = New-RoundedPath 92 80 176 100 20
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(74, 255, 255, 255))), $card1)
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(45, 255, 255, 255)), 1), $card1)

    $card2 = New-RoundedPath 374 176 172 92 18
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(70, 255, 255, 255))), $card2)
    $g.DrawPath((New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(40, 255, 255, 255)), 1), $card2)

    $fontTitle = New-Object System.Drawing.Font "Microsoft YaHei UI", 24, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $fontSub = New-Object System.Drawing.Font "Microsoft YaHei UI", 14, ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(245,255,255,255))
    $muted = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(170,255,255,255))
    $g.DrawString("CorelDRAW Workbench", $fontTitle, $white, 78, 124)
    $g.DrawString("AI OCR, model pool and tools in one install", $fontSub, $muted, 82, 164)

    $dotBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(80, 255, 255, 255))
    for ($y = 30; $y -lt 314; $y += 30) {
        for ($x = 28; $x -lt 610; $x += 30) {
            if ((($x + $y) % 60) -lt 15) {
                $g.FillRectangle($dotBrush, $x, $y, 3, 3)
            }
        }
    }

    Save-Png $c.Bitmap $Path
    $bg.Dispose(); $accent1.Dispose(); $accent2.Dispose(); $accentPath1.Dispose(); $accentPath2.Dispose(); $card1.Dispose(); $card2.Dispose(); $fontTitle.Dispose(); $fontSub.Dispose(); $white.Dispose(); $muted.Dispose(); $dotBrush.Dispose(); $g.Dispose(); $c.Bitmap.Dispose()
}

function Draw-Logo {
    param([string]$Path)
    $c = New-Canvas -Width 140 -Height 34 -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g = $c.Graphics
    $mark = New-RoundedPath 0 1 32 32 9
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.Rectangle 0,0,32,34), ([System.Drawing.Color]::FromArgb(255, 26, 112, 255)), ([System.Drawing.Color]::FromArgb(255, 255, 45, 112)), 45
    $g.FillPath($brush, $mark)
    $fontMark = New-Object System.Drawing.Font "Microsoft YaHei UI", 14, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $fontText = New-Object System.Drawing.Font "Microsoft YaHei UI", 15, ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $g.DrawString("Q", $fontMark, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)), 7, 7)
    $g.DrawString("Moyu.Cdr", $fontText, (New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)), 40, 8)
    Save-Png $c.Bitmap $Path
    $brush.Dispose(); $mark.Dispose(); $fontMark.Dispose(); $fontText.Dispose(); $g.Dispose(); $c.Bitmap.Dispose()
}

function Draw-FolderGlyph {
    param([string]$Path,[string]$Hex)
    $c = New-Canvas -Width 20 -Height 18 -Background ([System.Drawing.Color]::FromArgb(0, 0, 0, 0))
    $g = $c.Graphics
    $pen = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml($Hex), 1.6)
    $g.DrawRectangle($pen, 2, 6, 16, 10)
    $g.DrawLine($pen, 2, 7, 7, 3)
    $g.DrawLine($pen, 7, 3, 12, 3)
    Save-Png $c.Bitmap $Path
    $pen.Dispose(); $g.Dispose(); $c.Bitmap.Dispose()
}

function New-MoyuNsisSkin {
    param([string]$StageRoot)
    Remove-Item -LiteralPath $StageRoot -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Force -Path $StageRoot | Out-Null
    Copy-Item -LiteralPath (Join-Path $skinSource '*') -Destination $StageRoot -Recurse -Force

    Draw-Background (Join-Path $StageRoot 'bk.png')
    Draw-Background (Join-Path $StageRoot 'background.png')
    Draw-Logo (Join-Path $StageRoot 'logo.png')
    Draw-Button (Join-Path $StageRoot 'primary_normal.png') 190 42 '#FF0F6BFF' '#FF0B4CC2'
    Draw-Button (Join-Path $StageRoot 'primary_hover.png') 190 42 '#FF2A7BFF' '#FF0F58E0'
    Draw-Button (Join-Path $StageRoot 'primary_pushed.png') 190 42 '#FF0A57D8' '#FF0847AF'
    Draw-Button (Join-Path $StageRoot 'primary_disabled.png') 190 42 '#FFCBD5E1' '#FFCBD5E1'
    Draw-Button (Join-Path $StageRoot 'secondary_normal.png') 150 40 '#FFF8FAFC' '#FFD9E2EC'
    Draw-Button (Join-Path $StageRoot 'secondary_hover.png') 150 40 '#FFF1F5F9' '#FFC7D2DE'
    Draw-Button (Join-Path $StageRoot 'secondary_pushed.png') 150 40 '#FFE2E8F0' '#FFB8C3CF'
    Draw-Button (Join-Path $StageRoot 'path_normal.png') 38 36 '#FFF8FAFC' '#FFD9E2EC' -Icon folder
    Draw-Button (Join-Path $StageRoot 'path_hover.png') 38 36 '#FFF1F5F9' '#FFC7D2DE' -Icon folder
    Draw-Button (Join-Path $StageRoot 'path_pushed.png') 38 36 '#FFE2E8F0' '#FFB8C3CF' -Icon folder
    Draw-Button (Join-Path $StageRoot 'min_normal.png') 36 36 '#00111111' '#00111111' -Icon min
    Draw-Button (Join-Path $StageRoot 'min_hover.png') 36 36 '#22FFFFFF' '#22FFFFFF' -Icon min
    Draw-Button (Join-Path $StageRoot 'min_pushed.png') 36 36 '#33FFFFFF' '#33FFFFFF' -Icon min
    Draw-Button (Join-Path $StageRoot 'close_normal.png') 36 36 '#00111111' '#00111111' -Icon close
    Draw-Button (Join-Path $StageRoot 'close_hover.png') 36 36 '#22FFFFFF' '#22FFFFFF' -Icon close
    Draw-Button (Join-Path $StageRoot 'close_pushed.png') 36 36 '#33FFFFFF' '#33FFFFFF' -Icon close
    Draw-Button (Join-Path $StageRoot 'btn2_normal.png') 402 48 '#FF1677FF' '#FF1677FF'
    Draw-Button (Join-Path $StageRoot 'btn2_hover.png') 402 48 '#FF2A85FF' '#FF2A85FF'
    Draw-Button (Join-Path $StageRoot 'btn2_pushed.png') 402 48 '#FF0F65DE' '#FF0F65DE'
    Draw-Button (Join-Path $StageRoot 'btn2_disable.png') 402 48 '#FFCBD5E1' '#FFCBD5E1'
    Draw-Button (Join-Path $StageRoot 'btn_normal.png') 272 48 '#FF1677FF' '#FF1677FF'
    Draw-Button (Join-Path $StageRoot 'btn_hover.png') 272 48 '#FF2A85FF' '#FF2A85FF'
    Draw-Button (Join-Path $StageRoot 'btn_pushed.png') 272 48 '#FF0F65DE' '#FF0F65DE'
    Draw-Button (Join-Path $StageRoot 'btn_disable.png') 272 48 '#FFCBD5E1' '#FFCBD5E1'
    Draw-Button (Join-Path $StageRoot 'btn_gray_normal.png') 150 48 '#FFF8F9FD' '#FFF1F2F5'
    Draw-Button (Join-Path $StageRoot 'btn_gray_hover.png') 150 48 '#FFF1F5F9' '#FFE2E8F0'
    Draw-Button (Join-Path $StageRoot 'btn_gray_pushed.png') 150 48 '#FFE2E8F0' '#FFCBD5E1'
    Draw-FolderGlyph (Join-Path $StageRoot 'dir.png') '#FF8A8D93'
    Draw-FolderGlyph (Join-Path $StageRoot 'dir_hover.png') '#FF1677FF'
    Draw-Checkbox (Join-Path $StageRoot 'check_on.png') -Checked
    Draw-Checkbox (Join-Path $StageRoot 'check_off.png')
    Draw-Checkbox (Join-Path $StageRoot 'check2_normal.png')
    Draw-Checkbox (Join-Path $StageRoot 'check2_hot.png')
    Draw-Checkbox (Join-Path $StageRoot 'check2_selected.png') -Checked
    Draw-Checkbox (Join-Path $StageRoot 'check2_selectedhot.png') -Checked
    Draw-Checkbox (Join-Path $StageRoot 'Unchecked.png')
    Draw-Checkbox (Join-Path $StageRoot 'Unchecked-hover.png')
    Draw-Checkbox (Join-Path $StageRoot 'Checked.png') -Checked
    Draw-Progress (Join-Path $StageRoot 'progress_bg.png') (Join-Path $StageRoot 'progress_fg.png')
    Draw-Progress (Join-Path $StageRoot 'slider_back.png') (Join-Path $StageRoot 'slider_fore.png')

    Compress-Archive -Path (Join-Path $StageRoot '*') -DestinationPath $skinZip -Force
    return $skinZip
}

New-MoyuNsisSkin -StageRoot $stageRoot | Out-Null
Write-Host $skinZip
