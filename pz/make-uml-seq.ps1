$ErrorActionPreference = 'Stop'

. 'C:\Users\kiril\AppData\Local\Temp\uml-helpers.ps1'

$outDir = 'C:\Users\kiril\AppData\Local\Temp\pz-shots'

function Draw-Sequence {
    param(
        [string]$FileName,
        [int]$Width,
        [int]$Height,
        [string[]]$Participants,
        $Messages,
        [int]$StartY = 165,
        [int]$StepY = 46
    )

    $c = New-UmlCanvas $Width $Height
    $g = $c.Graphics
    $col = New-UmlColors
    $boxTop = 34
    $boxH = 46
    $lifeBottom = $Height - 26

    $measureFont = New-Object System.Drawing.Font('Times New Roman', 18, [System.Drawing.FontStyle]::Bold)
    $widths = @()
    for ($i = 0; $i -lt $Participants.Count; $i++) {
        $tw = $g.MeasureString($Participants[$i], $measureFont).Width
        $bw = [Math]::Max(110, [Math]::Ceiling($tw + 30))
        $widths += [int]$bw
    }
    $measureFont.Dispose()

    # Равномерное распределение участников по ширине canvas
    $total = 0
    foreach ($w in $widths) { $total += $w }
    $gap = [Math]::Floor(($Width - 50 - $total) / [Math]::Max(1, $Participants.Count - 1))
    $Centers = @()
    $cursor = 25
    for ($i = 0; $i -lt $Participants.Count; $i++) {
        $Centers += [int]($cursor + $widths[$i] / 2)
        $cursor += $widths[$i] + $gap
    }

    # Участники и линии жизни
    $penDash = Get-Pen ([System.Drawing.Color]::FromArgb(138, 148, 156)) 1.5 $true
    for ($i = 0; $i -lt $Participants.Count; $i++) {
        $cx = $Centers[$i]; $bw = $widths[$i]
        $rect = New-Object System.Drawing.Rectangle ($cx - [int]($bw / 2)), $boxTop, $bw, $boxH
        $b = Get-Brush $col.Interface
        $p = Get-Pen $col.Line 2
        $g.FillRectangle($b, $rect)
        $g.DrawRectangle($p, $rect)
        $b.Dispose(); $p.Dispose()
        Draw-TextCentered $g $Participants[$i] 'Times New Roman' 18 $col.Ink ($cx - [int]($bw / 2)) $boxTop $bw $boxH $true
        $g.DrawLine($penDash, $cx, ($boxTop + $boxH), $cx, $lifeBottom)
    }
    $penDash.Dispose()

    # Координаты сообщений и полосы активации
    $ys = @()
    $minY = @{}; $maxY = @{}
    for ($k = 0; $k -lt $Messages.Count; $k++) {
        $y = $StartY + $k * $StepY
        $ys += $y
        $m = $Messages[$k]
        foreach ($p in @($m.f, $m.t)) {
            if (-not $minY.ContainsKey($p)) { $minY[$p] = $y; $maxY[$p] = $y }
            else {
                if ($y -lt $minY[$p]) { $minY[$p] = $y }
                if ($y -gt $maxY[$p]) { $maxY[$p] = $y }
            }
        }
    }

    for ($i = 0; $i -lt $Participants.Count; $i++) {
        if (-not $minY.ContainsKey($i)) { continue }
        $cx = $Centers[$i]
        $top = $minY[$i] - 8
        $bottom = $maxY[$i] + 18
        $rect = New-Object System.Drawing.Rectangle ($cx - 5), $top, 10, ($bottom - $top)
        $b = Get-Brush $col.Bar
        $p = Get-Pen ([System.Drawing.Color]::FromArgb(120, 132, 142)) 1
        $g.FillRectangle($b, $rect)
        $g.DrawRectangle($p, $rect)
        $b.Dispose(); $p.Dispose()
    }

    for ($k = 0; $k -lt $Messages.Count; $k++) {
        $m = $Messages[$k]
        $y = $ys[$k]
        $x1 = $Centers[$m.f]
        $x2 = $Centers[$m.t]
        $label = $m.text

        if ($m.f -eq $m.t) {
            # Самовызов: небольшая петля вправо
            $loopW = 42; $loopH = 16
            $pen = Get-Pen $col.Ink 2 $false
            $g.DrawLine($pen, $x1 + 5, $y, $x1 + $loopW, $y)
            $g.DrawLine($pen, $x1 + $loopW, $y, $x1 + $loopW, $y + $loopH)
            $g.DrawLine($pen, $x1 + $loopW, $y + $loopH, $x1 + 8, $y + $loopH)
            $pen.Dispose()
            Draw-Polyline $g $col @(@(($x1 + 16), ($y + $loopH)), @(($x1 + 5), ($y + $loopH))) $false '' 'open'
            Draw-Label $g $col $label ($x1 + $loopW + 8) ($y - 2) 14
            continue
        }

        $xStart = if ($x1 -lt $x2) { $x1 + 5 } else { $x1 - 5 }
        $xEnd = if ($x1 -lt $x2) { $x2 - 5 } else { $x2 + 5 }
        $pen = Get-Pen $col.Ink 2 ($m.ret -eq $true)
        $g.DrawLine($pen, $xStart, $y, $xEnd, $y)
        $pen.Dispose()
        $dx = if ($xEnd -gt $xStart) { -1 } else { 1 }
        Draw-Polyline $g $col @(@(($xEnd - $dx * 10), $y), @($xEnd, $y)) $false '' 'open'

        $mid = [int](($x1 + $x2) / 2)
        $size = 14
        $font = New-Object System.Drawing.Font('Times New Roman', $size)
        $tw = $g.MeasureString($label, $font).Width
        $font.Dispose()
        Draw-TextSimple $g $label 'Times New Roman' $size $col.Ink ($mid - $tw / 2) ($y - 23)
    }

    Save-UmlCanvas $c $FileName
}

# ============================================================
# Рисунок 2.5 — Последовательность изменения тайм-аута меню
# ============================================================
$seq1 = @(
    @{ f = 0; t = 1; text = 'выбрать тайм-аут 10 с, «Применить»'; ret = $false },
    @{ f = 1; t = 1; text = 'проверить диапазон 0–999, Confirm()'; ret = $false },
    @{ f = 1; t = 2; text = 'SetTimeoutAsync(10)'; ret = $false },
    @{ f = 2; t = 2; text = 'EnsureElevated()'; ret = $false },
    @{ f = 2; t = 3; text = 'RunAsync(bcdedit, "/export", путь)'; ret = $false },
    @{ f = 3; t = 4; text = '/export <путь>'; ret = $false },
    @{ f = 4; t = 3; text = 'код 0, файл создан'; ret = $true },
    @{ f = 3; t = 2; text = 'ProcessResult'; ret = $true },
    @{ f = 2; t = 3; text = 'RunAsync(bcdedit, "/timeout", 10)'; ret = $false },
    @{ f = 3; t = 4; text = '/timeout 10'; ret = $false },
    @{ f = 4; t = 3; text = 'код 0'; ret = $true },
    @{ f = 3; t = 2; text = 'ProcessResult'; ret = $true },
    @{ f = 2; t = 5; text = 'Write(Success, «Тайм-аут 10 с»)' ; ret = $false },
    @{ f = 2; t = 1; text = 'BcdChangeResult(summary, backupPath)'; ret = $true },
    @{ f = 1; t = 0; text = 'статус и путь к резервной копии'; ret = $true }
)

Draw-Sequence -FileName (Join-Path $outDir 'fig-uml-seq-timeout.png') `
    -Width 1500 -Height 940 `
    -Participants @('Пользователь', 'BootSettingsViewModel', 'BcdService', 'IProcessRunner', 'bcdedit.exe', 'ILogService') `
    -Messages $seq1

# ============================================================
# Рисунок 2.6 — Последовательность применения образа (DISM)
# ============================================================
$seq2 = @(
    @{ f = 0; t = 1; text = 'выбрать ISO-образ'; ret = $false },
    @{ f = 1; t = 2; text = 'InspectAsync(isoPath)'; ret = $false },
    @{ f = 2; t = 3; text = 'Mount(isoPath) — только чтение'; ret = $false },
    @{ f = 3; t = 2; text = 'IMountedIso (RootPath)'; ret = $true },
    @{ f = 2; t = 5; text = '/Get-WimInfo /WimFile:…\install.wim'; ret = $false },
    @{ f = 5; t = 2; text = 'список редакций (текст)'; ret = $true },
    @{ f = 2; t = 2; text = 'WimInfoParser.Parse(output)'; ret = $false },
    @{ f = 2; t = 1; text = 'ImageApplyInspection (редакции, место)'; ret = $true },
    @{ f = 0; t = 1; text = 'выбрать раздел, редакцию, «Применить»'; ret = $false },
    @{ f = 1; t = 2; text = 'ApplyAsync(iso, drive, index, progress)'; ret = $false },
    @{ f = 2; t = 2; text = 'EnsureTargetVolume(drive)'; ret = $false },
    @{ f = 2; t = 4; text = 'CreateBackupAsync()'; ret = $false },
    @{ f = 4; t = 2; text = 'BcdChangeResult (путь копии)'; ret = $true },
    @{ f = 2; t = 5; text = '/Apply-Image /Index:N /ApplyDir:D:\'; ret = $false },
    @{ f = 2; t = 2; text = 'опрос свободного места каждые 2 с'; ret = $false },
    @{ f = 5; t = 2; text = 'код 0'; ret = $true },
    @{ f = 2; t = 2; text = 'EnsureAppliedSystem(drive)'; ret = $false },
    @{ f = 2; t = 6; text = 'bcdboot D:\Windows'; ret = $false },
    @{ f = 6; t = 2; text = 'код 0'; ret = $true },
    @{ f = 2; t = 1; text = 'BcdChangeResult'; ret = $true },
    @{ f = 1; t = 0; text = 'статус, прогресс 100 %'; ret = $true }
)

Draw-Sequence -FileName (Join-Path $outDir 'fig-uml-seq-apply.png') `
    -Width 1500 -Height 1150 `
    -Participants @('Пользователь', 'InstallViewModel', 'ImageApplyService', 'IsoMounter', 'BcdService', 'DISM.exe', 'bcdboot.exe') `
    -Messages $seq2 -StartY 160 -StepY 46
