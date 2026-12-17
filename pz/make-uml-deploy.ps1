$ErrorActionPreference = 'Stop'

. 'C:\Users\kiril\AppData\Local\Temp\uml-helpers.ps1'

$outDir = 'C:\Users\kiril\AppData\Local\Temp\pz-shots'
$c = New-UmlCanvas 1500 900
$g = $c.Graphics
$col = New-UmlColors

function Draw-NodeBox($g, $col, [int]$x, [int]$y, [int]$w, [int]$h, [string]$stereotype, [string]$title, [string[]]$lines) {
    $off = 12
    # Задняя грань
    $back = New-Object System.Drawing.Rectangle ($x + $off), ($y - $off), $w, $h
    $b = Get-Brush ([System.Drawing.Color]::FromArgb(232, 236, 239))
    $p = Get-Pen $col.Line 2
    $g.FillRectangle($b, $back)
    $g.DrawRectangle($p, $back)
    $b.Dispose()

    # Передняя грань
    $front = New-Object System.Drawing.Rectangle $x, $y, $w, $h
    $b = Get-Brush $col.Node
    $g.FillRectangle($b, $front)
    $g.DrawRectangle($p, $front)
    $b.Dispose()
    $p.Dispose()

    $ty = $y + 8
    if ($stereotype) {
        Draw-TextSimple $g $stereotype 'Times New Roman' 13 $col.Line ($x + 14) $ty $false $true
        $ty += 18
    }
    Draw-TextSimple $g $title 'Times New Roman' 18 $col.Ink ($x + 14) $ty $true
    $ty += 28
    foreach ($line in $lines) {
        Draw-TextSimple $g $line 'Times New Roman' 15 $col.Ink ($x + 26) $ty
        $ty += 21
    }
}

function Draw-ArtifactBox($g, $col, [int]$x, [int]$y, [int]$w, [int]$h, [string]$stereotype, [string]$title, [string[]]$lines) {
    $fold = 18
    $pts = @(
        (New-Object System.Drawing.Point $x, $y),
        (New-Object System.Drawing.Point ($x + $w - $fold), $y),
        (New-Object System.Drawing.Point ($x + $w), ($y + $fold)),
        (New-Object System.Drawing.Point ($x + $w), ($y + $h)),
        (New-Object System.Drawing.Point $x, ($y + $h))
    )
    $b = Get-Brush $col.Class
    $p = Get-Pen $col.Line 2
    $g.FillPolygon($b, $pts)
    $g.DrawPolygon($p, $pts)
    $g.DrawLine($p, ($x + $w - $fold), $y, ($x + $w - $fold), ($y + $fold))
    $g.DrawLine($p, ($x + $w - $fold), ($y + $fold), ($x + $w), ($y + $fold))
    $b.Dispose(); $p.Dispose()

    $ty = $y + 8
    if ($stereotype) {
        Draw-TextSimple $g $stereotype 'Times New Roman' 13 $col.Line ($x + 14) $ty $false $true
        $ty += 18
    }
    Draw-TextSimple $g $title 'Times New Roman' 17 $col.Ink ($x + 14) $ty $true
    $ty += 27
    foreach ($line in $lines) {
        Draw-TextSimple $g $line 'Times New Roman' 14 $col.Ink ($x + 24) $ty
        $ty += 20
    }
}

# --- Внешний узел: рабочая станция ---
Draw-NodeBox $g $col 30 58 1380 800 '«устройство»' 'Рабочая станция / ноутбук (Windows 10/11 x64, UEFI или BIOS)' @()

# --- Артефакт приложения ---
Draw-ArtifactBox $g $col 70 190 430 190 '«артефакт»' 'OS Boot Manager' @(
    'OsBootManager.exe (WPF, .NET 10, x64)',
    'ThemeStyles, DarkTheme, LightTheme',
    'сборка win-x64: 400 файлов (~140 МБ)',
    'запуск от имени администратора'
)

# --- Подсистема средств ОС ---
Draw-NodeBox $g $col 600 175 400 205 '«подсистема ОС»' 'Средства Windows' @(
    'bcdedit.exe — чтение и запись BCD',
    'DISM.exe — работа с образами WIM',
    'bcdboot.exe — загрузочные файлы',
    'virtdisk.dll — подключение ISO'
)

# --- Артефакт ISO ---
Draw-ArtifactBox $g $col 1080 190 300 165 '«артефакт»' 'ISO-образ Windows' @(
    'sources\install.wim (install.esd)',
    'sources\boot.wim, boot\boot.sdi',
    'setup.exe, idwbinfo.txt'
)

# --- Том NTFS ---
Draw-NodeBox $g $col 70 500 390 230 '«том»' 'Локальный том NTFS' @(
    'OSBootManager\Setup — копия ISO',
    'sources\boot.wim (изменённый)',
    'целевой раздел для установки',
    'раздел восстановления не создаётся'
)

# --- Раздел EFI ---
Draw-NodeBox $g $col 600 500 400 230 '«раздел»' 'EFI System Partition (FAT32)' @(
    '\EFI\Microsoft\Boot\bootmgfw.efi',
    '\EFI\Microsoft\Boot\BCD',
    'загрузочные файлы Windows',
    'записи меню загрузки'
)

# --- Примечание ---
$noteRect = New-Object System.Drawing.Rectangle -ArgumentList 1040, 500, 350, 170
$b = Get-Brush $col.Note
$p = Get-Pen $col.Line 1.5
$g.FillRectangle($b, $noteRect)
$g.DrawRectangle($p, $noteRect)
$b.Dispose(); $p.Dispose()
Draw-TextSimple $g 'Примечание' 'Times New Roman' 15 $col.Ink 1054 510 $true
Draw-TextSimple $g 'Сетевые соединения и драйверы' 'Times New Roman' 13.5 $col.Ink 1054 538
Draw-TextSimple $g 'режима ядра не используются:' 'Times New Roman' 13.5 $col.Ink 1054 559
Draw-TextSimple $g 'все операции выполняются' 'Times New Roman' 13.5 $col.Ink 1054 580
Draw-TextSimple $g 'локально в пользовательском' 'Times New Roman' 13.5 $col.Ink 1054 601
Draw-TextSimple $g 'режиме с правами администратора.' 'Times New Roman' 13.5 $col.Ink 1054 622

# --- Связи ---
# Приложение запускает средства ОС
Draw-Polyline $g $col @(@(500, 285), @(600, 285)) $false '' 'open'
Draw-Label $g $col 'запускает' 516 258 14

# Приложение монтирует ISO только для чтения
Draw-Polyline $g $col @(@(270, 190), @(270, 140), @(1230, 140), @(1230, 190)) $true '' 'open'
Draw-Label $g $col 'монтирует только для чтения (virtdisk)' 640 116 15

# Приложение копирует файлы на том (режим WinPE)
Draw-Polyline $g $col @(@(300, 380), @(300, 500)) $true '' 'open'
Draw-Label $g $col 'копирует файлы' 150 437 14

# DISM распаковывает образ на том
Draw-Polyline $g $col @(@(640, 380), @(640, 435), @(330, 435), @(330, 500)) $false '' 'open'
Draw-Label $g $col 'DISM: /Apply-Image, /Mount-Wim' 380 404 14

# bcdboot создаёт загрузочные файлы на ESP
Draw-Polyline $g $col @(@(760, 380), @(760, 500)) $false '' 'open'
Draw-Label $g $col 'bcdboot' 772 440 14

# bcdedit читает и изменяет BCD
Draw-Polyline $g $col @(@(900, 380), @(900, 500)) $false '' 'open'
Draw-Label $g $col 'bcdedit: BCD' 912 440 14

# DISM также пишет файлы установки на том (уже показано выше)

Save-UmlCanvas $c (Join-Path $outDir 'fig-uml-deployment.png')
