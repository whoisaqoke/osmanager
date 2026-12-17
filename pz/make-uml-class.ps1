$ErrorActionPreference = 'Stop'

. 'C:\Users\kiril\AppData\Local\Temp\uml-helpers.ps1'

$outDir = 'C:\Users\kiril\AppData\Local\Temp\pz-shots'

# ============================================================
# Рисунок 2.3 — Диаграмма классов подсистемы работы с BCD
# ============================================================
$c = New-UmlCanvas 1500 960
$g = $c.Graphics
$col = New-UmlColors

# --- Колонка 1: процессы и разбор ---
$x1 = 40; $w1 = 390
$procITop = 40
$procIBottom = Draw-ClassBox $g $col $x1 $procITop $w1 'IProcessRunner' 'интерфейс' @(
    '+ RunAsync(fileName, args, timeout, ct)'
) $col.Interface

$procTop = $procIBottom + 60
$procBottom = Draw-ClassBox $g $col $x1 $procTop $w1 'ProcessRunner' '' @(
    '+ RunAsync(...) : ProcessResult'
) $col.Class

$parserTop = $procBottom + 70
$parserBottom = Draw-ClassBox $g $col $x1 $parserTop $w1 'BcdParser' 'статический' @(
    '+ Parse(output) : BcdStore'
) $col.Static

# --- Колонка 2: сервис BCD и модель ---
$x2 = 500; $w2 = 420
$ibcdTop = 40
$ibcdBottom = Draw-ClassBox $g $col $x2 $ibcdTop $w2 'IBcdService' 'интерфейс' @(
    '+ GetStoreAsync() : BcdStore',
    '+ SetTimeoutAsync(seconds)',
    '+ CreateWinPeEntryAsync(request)',
    '+ RemoveWinPeEntryAsync(identifier)',
    '+ CreateBackupAsync()',
    '+ ImportStoreAsync(path)'
) $col.Interface

$svcTop = $ibcdBottom + 60
$svcBottom = Draw-ClassBox $g $col $x2 $svcTop $w2 'BcdService' '' @(
    '- _processRunner : IProcessRunner',
    '- _adminService : IAdminService',
    '- _logService : ILogService',
    '+ GetStoreAsync() : BcdStore',
    '+ RunMutationAsync(description, args)',
    '+ CreateWinPeEntryAsync(request)',
    '+ CreateBackupAsync()',
    '+ ImportStoreAsync(path)'
) $col.Class

$storeTop = $svcBottom + 70
$storeBottom = Draw-ClassBox $g $col $x2 $storeTop $w2 'BcdStore' 'модель' @(
    '+ Entries : IReadOnlyList<BcdEntry>',
    '+ DefaultIdentifier : string?',
    '+ TimeoutSeconds : int?',
    '+ BootManager : BcdEntry?'
) $col.Model

$entryTop = $storeBottom + 70
$entryBottom = Draw-ClassBox $g $col $x2 $entryTop $w2 'BcdEntry' 'модель' @(
    '+ Identifier : string',
    '+ Description : string',
    '+ Kind : BcdEntryKind',
    '+ Device : string?',
    '+ Path : string?',
    '+ Values : IReadOnlyDictionary'
) $col.Model

# --- Колонка 3: зависимости и резервные копии ---
$x3 = 1020; $w3 = 440
$adminTop = 40
$adminBottom = Draw-ClassBox $g $col $x3 $adminTop $w3 'IAdminService' 'интерфейс' @(
    '+ IsElevated : bool'
) $col.Interface

$logTop = $adminBottom + 50
$logBottom = Draw-ClassBox $g $col $x3 $logTop $w3 'ILogService' 'интерфейс' @(
    '+ Write(level, category, message)',
    '+ Entries : IReadOnlyList<LogRecord>'
) $col.Interface

$backupTop = $logBottom + 60
$backupBottom = Draw-ClassBox $g $col $x3 $backupTop $w3 'BackupService' '' @(
    '+ GetBackups() : BcdBackupFile[]',
    '+ SaveCopy(backup, destinationPath)',
    '+ DeleteBackup(backup)',
    '+ OpenBackupFolder()'
) $col.Class

$backupFileTop = $backupBottom + 60
$backupFileBottom = Draw-ClassBox $g $col $x3 $backupFileTop $w3 'BcdBackupFile' 'модель' @(
    '+ FilePath : string',
    '+ CreatedAt : DateTimeOffset',
    '+ SizeBytes : long',
    '+ Kind : BcdBackupKind'
) $col.Model

# --- Связи ---
# Реализация интерфейсов (пунктир с полым треугольником)
Draw-Polyline $g $col @(@(235, $procTop), @(235, $procIBottom)) $true '' 'triangle'
Draw-Polyline $g $col @(@(710, $svcTop), @(710, $ibcdBottom)) $true '' 'triangle'

# Зависимости BcdService
Draw-Polyline $g $col @(@(500, 300), @(470, 300), @(470, ($procTop + 32)), @(430, ($procTop + 32))) $true '' 'open'
Draw-Polyline $g $col @(@(500, 372), @(465, 372), @(465, ($parserTop + 32)), @(430, ($parserTop + 32))) $true '' 'open'
Draw-Polyline $g $col @(@(920, 300), @(970, 300), @(970, ($adminTop + 32)), @(1020, ($adminTop + 32))) $true '' 'open'
Draw-Polyline $g $col @(@(920, 345), @(992, 345), @(992, ($logTop + 38)), @(1020, ($logTop + 38))) $true '' 'open'
Draw-Polyline $g $col @(@(710, $svcBottom), @(710, $storeTop)) $true '' 'open'

# Композиция BcdStore *-- BcdEntry
Draw-Polyline $g $col @(@(710, $storeBottom), @(710, $entryTop)) $false 'diamond' ''
Draw-Label $g $col '1' 720 ($storeBottom + 8) 15
Draw-Label $g $col '0..*' 720 ($entryTop - 24) 15

# BackupService зависит от BcdBackupFile
Draw-Polyline $g $col @(@(1240, $backupBottom), @(1240, $backupFileTop)) $true '' 'open'

Save-UmlCanvas $c (Join-Path $outDir 'fig-uml-class-bcd.png')

# ============================================================
# Рисунок 2.4 — Диаграмма классов подсистемы установки
# ============================================================
$c = New-UmlCanvas 1500 1180
$g = $c.Graphics
$col = New-UmlColors

# --- Ряд 1: представление ---
$x1 = 40; $w1 = 360
$x2 = 520; $w2 = 420
$x3 = 1020; $w3 = 430

$row1 = 60
$vmBottom = Draw-ClassBox $g $col $x1 $row1 $w1 'InstallViewModel' '' @(
    '+ Modes : InstallModeOption[]',
    '+ SelectedTargetVolume / SelectedEdition',
    '+ PrepareCommand / ApplyCommand',
    '+ ToggleThemeCommand'
) $col.Class

$pageBaseBottom = Draw-ClassBox $g $col $x2 $row1 $w2 'PageViewModelBase' 'абстрактный' @(
    '+ Title / Description / Icon',
    '+ IsBusy / ErrorMessage / HasError',
    '+ LoadAsync() : Task'
) $col.Class

$mainVmBottom = Draw-ClassBox $g $col $x3 $row1 $w3 'MainViewModel' '' @(
    '+ Pages : ObservableCollection',
    '+ SelectedPage : PageViewModelBase',
    '+ ToggleThemeCommand'
) $col.Class

# --- Ряд 2: интерфейсы сервисов ---
$row2 = 280
$iWinPeTop = $row2
$iWinPeBottom = Draw-ClassBox $g $col $x1 $row2 $w1 'IWinPeInstallService' 'интерфейс' @(
    '+ InspectAsync(isoPath)',
    '+ PrepareAsync(iso, drive, progress)',
    '+ RemoveAsync(identifier, device)'
) $col.Interface

$iApplyTop = $row2
$iApplyBottom = Draw-ClassBox $g $col $x2 $row2 $w2 'IImageApplyService' 'интерфейс' @(
    '+ InspectAsync(isoPath)',
    '+ ApplyAsync(iso, drive, index, progress)'
) $col.Interface

$iIsoTop = $row2
$iIsoBottom = Draw-ClassBox $g $col $x3 $row2 $w3 'IIsoMounter' 'интерфейс' @(
    '+ Mount(isoPath) : IMountedIso'
) $col.Interface

# --- Ряд 3: реализации ---
$row3 = 450
$winPeTop = $row3
$winPeBottom = Draw-ClassBox $g $col $x1 $row3 $w1 'WinPeInstallService' '' @(
    '- _bcdService : IBcdService',
    '- _isoMounter : IIsoMounter',
    '- _processRunner : IProcessRunner',
    '- _adminService / _logService',
    '+ InspectAsync() / RemoveAsync()',
    '+ PrepareAsync(iso, drive, progress)',
    '- CopyAsync() / InjectAutoStartAsync()'
) $col.Class

$applyTop = $row3
$applyBottom = Draw-ClassBox $g $col $x2 $row3 $w2 'ImageApplyService' '' @(
    '- _isoMounter : IIsoMounter',
    '- _bcdService : IBcdService',
    '- _processRunner : IProcessRunner',
    '- _adminService / _logService',
    '+ InspectAsync(isoPath)',
    '+ ApplyAsync(iso, drive, index, progress)',
    '- EnsureTargetVolume(drive)'
) $col.Class

$isoTop = $row3
$isoBottom = Draw-ClassBox $g $col $x3 $row3 $w3 'IsoMounter' '' @(
    '+ Mount(isoPath) : IMountedIso',
    '- OpenVirtualDisk / AttachVirtualDisk'
) $col.Class

# --- Вспомогательные классы и модели ---
$mediaTop = 720
$mediaBottom = Draw-ClassBox $g $col $x1 $mediaTop $w1 'WindowsMedia' 'статический' @(
    '+ FindInstallImage(rootPath) : string?',
    '+ EnsureCompatibleArchitecture(rootPath)'
) $col.Static

$wimParserTop = 720
$wimParserBottom = Draw-ClassBox $g $col $x2 $wimParserTop $w2 'WimInfoParser' 'статический' @(
    '+ Parse(output) : IReadOnlyList<WimEdition>'
) $col.Static

$progressTop = 620
$progressBottom = Draw-ClassBox $g $col $x3 $progressTop $w3 'InstallProgress' 'модель' @(
    '+ Stage : string',
    '+ Percent : int'
) $col.Model

$scannerTop = 860
$scannerBottom = Draw-ClassBox $g $col $x2 $scannerTop $w2 'InstallTargetScanner' 'статический' @(
    '+ ContainsWindows(rootPath) : bool',
    '+ FindUnexpectedRootEntries(rootPath)'
) $col.Static

$ibcdTop = 820
$ibcdBottom = Draw-ClassBox $g $col $x3 $ibcdTop $w3 'IBcdService' 'интерфейс' @(
    '+ CreateBackupAsync() : BcdChangeResult',
    '+ CreateWinPeEntryAsync(request)',
    '+ RemoveWinPeEntryAsync(identifier)'
) $col.Interface

$requestTop = 940
$requestBottom = Draw-ClassBox $g $col $x1 $requestTop $w1 'WinPeEntryRequest' 'модель' @(
    '+ Description : string',
    '+ DriveLetter : string',
    '+ WimPath / SdiPath : string',
    '+ Uefi : bool'
) $col.Model

$inspectionTop = 1010
$inspectionBottom = Draw-ClassBox $g $col $x2 $inspectionTop $w2 'ImageApplyInspection' 'модель' @(
    '+ WimFileName : string',
    '+ Editions : IReadOnlyList<WimEdition>',
    '+ RequiredFreeBytes : long'
) $col.Model

$editionTop = 1010
$editionBottom = Draw-ClassBox $g $col $x3 $editionTop $w3 'WimEdition' 'модель' @(
    '+ Index : int',
    '+ Name : string',
    '+ SizeBytes : long'
) $col.Model

# --- Связи ---
# Обобщение: InstallViewModel наследует PageViewModelBase
Draw-Polyline $g $col @(@(400, 120), @(520, 120)) $false '' 'triangle'

# Композиция: MainViewModel содержит коллекцию страниц
Draw-Polyline $g $col @(@(1020, 110), @(940, 110)) $false 'diamond' ''
Draw-Label $g $col 'pages' 952 94 14

# Реализации интерфейсов
Draw-Polyline $g $col @(@(220, $winPeTop), @(220, $iWinPeBottom)) $true '' 'triangle'
Draw-Polyline $g $col @(@(730, $applyTop), @(730, $iApplyBottom)) $true '' 'triangle'
Draw-Polyline $g $col @(@(1235, $isoTop), @(1235, $iIsoBottom)) $true '' 'triangle'

# InstallViewModel зависит от сервисов
Draw-Polyline $g $col @(@(120, $row1), @(120, 25), @(220, 25), @(220, $iWinPeTop)) $true '' 'open'
Draw-Polyline $g $col @(@(400, 160), @(475, 160), @(475, 300), @(520, 300)) $true '' 'open'

# Сервисы зависят от вспомогательных классов
Draw-Polyline $g $col @(@(220, $winPeBottom), @(220, $mediaTop)) $true '' 'open'
Draw-Label $g $col 'проверка образа' 232 ($winPeBottom + 22) 14

Draw-Polyline $g $col @(@(520, 580), @(480, 580), @(480, 760), @(400, 760)) $true '' 'open'

Draw-Polyline $g $col @(@(730, $applyBottom), @(730, $wimParserTop)) $true '' 'open'
Draw-Label $g $col 'разбор вывода DISM' 742 ($applyBottom + 18) 14

Draw-Polyline $g $col @(@(940, 580), @(970, 580), @(970, 902), @(940, 902)) $true '' 'open'

Draw-Polyline $g $col @(@(940, 540), @(1000, 540), @(1000, 800), @(1060, 800), @(1060, $ibcdTop)) $true '' 'open'

Draw-Polyline $g $col @(@(400, 600), @(470, 600), @(470, 975), @(1100, 975), @(1100, $ibcdBottom)) $true '' 'open'

# Композиция: ImageApplyInspection содержит редакции WimEdition
Draw-Polyline $g $col @(@(940, 1070), @(1020, 1070)) $false 'diamond' ''
Draw-Label $g $col '1' 950 1050 15
Draw-Label $g $col '1..*' 986 1050 15

Save-UmlCanvas $c (Join-Path $outDir 'fig-uml-class-install.png')
