using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using OsBootManager.Infrastructure.Formatting;
using OsBootManager.Infrastructure.Storage;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Install;

/// <summary>
/// Установка Windows на подготовленный раздел без запуска setup.exe:
/// образ распаковывается <c>dism /Apply-Image</c>, загрузочные файлы и запись
/// в меню загрузки создаёт <c>bcdboot</c>. Работающая система не изменяется.
/// </summary>
public sealed class ImageApplyService : IImageApplyService
{
    private const long Megabyte = 1024L * 1024;
    private const long Gigabyte = 1024L * Megabyte;

    /// <summary>Распакованный образ занимает примерно в 2,5 раза больше сжатого WIM.</summary>
    private const double ExpansionFactor = 2.5;

    private const long MinimumFreeBytes = 20L * Gigabyte;
    private const long SpaceHeadroomBytes = 2L * Gigabyte;

    private static readonly TimeSpan InspectTimeout = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ApplyTimeout = TimeSpan.FromMinutes(120);
    private static readonly TimeSpan BootFilesTimeout = TimeSpan.FromMinutes(5);

    private static readonly Regex DriveLetterPattern = new("^[A-Za-z]:$", RegexOptions.Compiled);

    private static readonly string DismPath = Path.Combine(Environment.SystemDirectory, "Dism.exe");
    private static readonly string BcdBootPath = Path.Combine(Environment.SystemDirectory, "bcdboot.exe");

    private readonly IIsoMounter _isoMounter;
    private readonly IBcdService _bcdService;
    private readonly IAdminService _adminService;
    private readonly IProcessRunner _processRunner;
    private readonly ILogService _logService;

    public ImageApplyService(
        IIsoMounter isoMounter,
        IBcdService bcdService,
        IAdminService adminService,
        IProcessRunner processRunner,
        ILogService logService)
    {
        _isoMounter = isoMounter ?? throw new ArgumentNullException(nameof(isoMounter));
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    public async Task<ImageApplyInspection> InspectAsync(
        string isoPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);
        EnsureElevated();

        var file = new FileInfo(isoPath);

        if (!file.Exists)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Файл образа не найден: {isoPath}");
        }

        if (!file.Extension.Equals(".iso", StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Поддерживаются только ISO-образы (.iso).");
        }

        // Монтирование и обход каталогов синхронные: уводим их с UI-потока.
        var (mount, wimPath) = await Task.Run(
                () => MountAndFindImage(isoPath),
                cancellationToken)
            .ConfigureAwait(false);

        using (mount)
        {
            var wimSize = new FileInfo(wimPath).Length;
            var editions = await ReadEditionsAsync(wimPath, cancellationToken).ConfigureAwait(false);

            return new ImageApplyInspection(
                isoPath,
                file.Name,
                file.Length,
                Path.GetFileName(wimPath),
                wimSize,
                CalculateRequiredBytes(wimSize),
                editions);
        }
    }

    public async Task<BcdChangeResult> ApplyAsync(
        string isoPath,
        string targetDriveLetter,
        int editionIndex,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);
        EnsureElevated();

        var drive = NormalizeDriveLetter(targetDriveLetter);

        if (editionIndex <= 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректный индекс редакции образа.");
        }

        progress?.Report(new InstallProgress("Проверка раздела", 2));
        EnsureTargetVolume(drive);

        var (mount, wimPath) = await Task.Run(
                () => MountAndFindImage(isoPath),
                cancellationToken)
            .ConfigureAwait(false);

        using (mount)
        {
            var wimSize = new FileInfo(wimPath).Length;
            var editions = await ReadEditionsAsync(wimPath, cancellationToken).ConfigureAwait(false);

            var edition = editions.FirstOrDefault(item => item.Index == editionIndex)
                          ?? throw new BcdOperationException(
                              BcdErrorKind.InvalidRequest,
                              $"В образе нет редакции с индексом {editionIndex}.");

            EnsureEnoughSpace(drive, CalculateRequiredBytes(wimSize));

            // bcdboot — единственный шаг, который меняет BCD. Копия нужна до него.
            var backup = await _bcdService.CreateBackupAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);

            _logService.Write(
                LogLevel.Info,
                "Install",
                $"Применение образа: «{edition.Name}» → {drive} ({Path.GetFileName(wimPath)}).");

            progress?.Report(new InstallProgress("Применение образа Windows (10–20 минут)", 5));

            var apply = await RunApplyAsync(wimPath, drive, editionIndex, wimSize, progress, cancellationToken)
                .ConfigureAwait(false);

            if (apply.TimedOut)
            {
                throw new BcdOperationException(
                    BcdErrorKind.Timeout,
                    $"DISM не уложился в отведённое время. На разделе {drive} остались частично записанные " +
                    "файлы: отформатируйте раздел и повторите. Изменений в BCD не было.",
                    Truncate(CombineOutput(apply)));
            }

            if (apply.ExitCode != 0)
            {
                throw new BcdOperationException(
                    BcdErrorKind.CommandFailed,
                    $"DISM не смог применить образ (код {apply.ExitCode}). На разделе {drive} остались " +
                    "частично записанные файлы: отформатируйте раздел и повторите. Изменений в BCD не было.",
                    Truncate(CombineOutput(apply)));
            }

            cancellationToken.ThrowIfCancellationRequested();

            progress?.Report(new InstallProgress("Проверка применённой системы", 96));
            EnsureAppliedSystem(drive);

            progress?.Report(new InstallProgress("Загрузочные файлы и запись в BCD", 98));

            var result = await _processRunner.RunAsync(
                    BcdBootPath,
                    new[] { drive + @"\Windows" },
                    BootFilesTimeout,
                    cancellationToken)
                .ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                throw new BcdOperationException(
                    BcdErrorKind.CommandFailed,
                    $"Образ применён, но bcdboot не создал запись загрузки (код {result.ExitCode}). " +
                    $"Резервная копия BCD: {backup.BackupFilePath}",
                    Truncate(CombineOutput(result)));
            }

            _logService.Write(
                LogLevel.Success,
                "Install",
                $"Образ применён: «{edition.Name}» → {drive}. Запись в меню загрузки создана.");

            progress?.Report(new InstallProgress("Готово", 100));

            return new BcdChangeResult(
                $"Windows «{edition.Name}» применена на {drive}. В меню загрузки добавлена новая запись, " +
                "работающая система не изменена.",
                backup.BackupFilePath);
        }
    }

    private (IMountedIso Mount, string WimPath) MountAndFindImage(string isoPath)
    {
        var mount = _isoMounter.Mount(isoPath);

        try
        {
            WindowsMedia.EnsureCompatibleArchitecture(mount.RootPath);

            var wimPath = WindowsMedia.FindInstallImage(mount.RootPath)
                          ?? throw new BcdOperationException(
                              BcdErrorKind.InvalidRequest,
                              "В образе нет sources\\install.wim или sources\\install.esd — " +
                              "распаковывать нечего. Нужен установочный образ Windows 10/11.");

            return (mount, wimPath);
        }
        catch
        {
            mount.Dispose();
            throw;
        }
    }

    private async Task<IReadOnlyList<WimEdition>> ReadEditionsAsync(
        string wimPath,
        CancellationToken cancellationToken)
    {
        var result = await _processRunner.RunAsync(
                DismPath,
                new[] { "/Get-WimInfo", "/WimFile:" + wimPath },
                InspectTimeout,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.TimedOut || result.ExitCode != 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.CommandFailed,
                "Не удалось прочитать список редакций образа через DISM. " +
                "Проверьте, что образ не повреждён и приложение запущено от администратора.",
                Truncate(CombineOutput(result)));
        }

        var editions = WimInfoParser.Parse(result.StandardOutput);

        if (editions.Count == 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                "DISM не вернул ни одной редакции Windows: образ не похож на установочный.",
                Truncate(CombineOutput(result)));
        }

        return editions;
    }

    /// <summary>
    /// Запускает DISM и параллельно оценивает прогресс по свободному месту на разделе:
    /// DISM пишет вывод только в конце, поэтому проценты вывода недоступны.
    /// </summary>
    private async Task<ProcessResult> RunApplyAsync(
        string wimPath,
        string drive,
        int editionIndex,
        long wimSize,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var arguments = new[]
        {
            "/Apply-Image",
            "/ImageFile:" + wimPath,
            "/Index:" + editionIndex.ToString(CultureInfo.InvariantCulture),
            "/ApplyDir:" + drive + @"\"
        };

        var applyTask = _processRunner.RunAsync(DismPath, arguments, ApplyTimeout, cancellationToken);
        var estimate = (long)(wimSize * ExpansionFactor);

        using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var polling = PollProgressAsync(drive, estimate, applyTask, progress, pollCts.Token);

        try
        {
            return await applyTask.ConfigureAwait(false);
        }
        finally
        {
            pollCts.Cancel();

            try
            {
                await polling.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Опрос прогресса — вспомогательный, его отмена не является ошибкой.
            }
        }
    }

    private static async Task PollProgressAsync(
        string drive,
        long estimate,
        Task<ProcessResult> applyTask,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (progress is null)
        {
            return;
        }

        long startFree;

        try
        {
            startFree = new DriveInfo(drive).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return;
        }

        try
        {
            while (!applyTask.IsCompleted)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);

                if (applyTask.IsCompleted)
                {
                    break;
                }

                long free;

                try
                {
                    free = new DriveInfo(drive).AvailableFreeSpace;
                }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                {
                    continue;
                }

                var written = Math.Max(0, startFree - free);
                var ratio = estimate <= 0 ? 0d : Math.Min(1d, (double)written / estimate);
                var percent = 5 + (int)Math.Round(ratio * 90, MidpointRounding.AwayFromZero);

                progress.Report(new InstallProgress(
                    "Применение образа Windows",
                    Math.Clamp(percent, 5, 95)));
            }
        }
        catch (OperationCanceledException)
        {
            // Отмена опроса: операция уже завершилась или прервана пользователем.
        }
    }

    /// <summary>
    /// Проверяет, что раздел можно использовать как цель: внутренний диск, NTFS,
    /// не системный, без установленной Windows и без пользовательских файлов.
    /// </summary>
    private static void EnsureTargetVolume(string drive)
    {
        var root = drive + Path.DirectorySeparatorChar;
        var volume = new DriveInfo(drive);

        if (!volume.IsReady)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Раздел {drive} недоступен. Проверьте, что он не отключён и не зашифрован BitLocker.");
        }

        if (volume.DriveType != DriveType.Fixed)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Раздел {drive} не является внутренним диском. Для установки нужен раздел на внутреннем диске.");
        }

        if (!volume.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Раздел {drive} отформатирован в {volume.DriveFormat}. Нужен NTFS.");
        }

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";

        if (string.Equals(systemRoot, root, StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Раздел {drive} — это раздел с работающей Windows. Применение образа на него запрещено: " +
                "текущая система будет разрушена. Нужен отдельный пустой раздел.");
        }

        if (InstallTargetScanner.ContainsWindows(root))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"На разделе {drive} уже установлена Windows. Выберите пустой раздел или удалите старую систему.");
        }

        var leftovers = InstallTargetScanner.FindUnexpectedRootEntries(root);

        if (leftovers.Count > 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Раздел {drive} должен быть пустым. На нём найдено: {string.Join(", ", leftovers)}. " +
                "Освободите раздел или создайте новый — иначе данные будут испорчены.");
        }
    }

    private static void EnsureEnoughSpace(string drive, long requiredBytes)
    {
        var free = new DriveInfo(drive).AvailableFreeSpace;

        if (free >= requiredBytes)
        {
            return;
        }

        throw new BcdOperationException(
            BcdErrorKind.InvalidRequest,
            $"На разделе {drive} недостаточно места: нужно {SizeFormatter.Format(requiredBytes)}, " +
            $"свободно {SizeFormatter.Format(free)}.");
    }

    private static void EnsureAppliedSystem(string drive)
    {
        var root = drive + Path.DirectorySeparatorChar;

        foreach (var relative in new[] { @"Windows\System32\ntoskrnl.exe", @"Windows\System32\config\SYSTEM" })
        {
            if (!File.Exists(Path.Combine(root, relative)))
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidOutput,
                    $"DISM завершился без ошибки, но файлы системы не найдены: {relative}. " +
                    "Образ распакован не полностью — запись загрузки не создавалась.");
            }
        }
    }

    private static long CalculateRequiredBytes(long wimSizeBytes)
    {
        var estimate = (long)(wimSizeBytes * ExpansionFactor) + SpaceHeadroomBytes;
        return Math.Max(MinimumFreeBytes, estimate);
    }

    private static string NormalizeDriveLetter(string driveLetter)
    {
        var value = driveLetter.Trim().ToUpperInvariant();

        if (value.Length == 1)
        {
            value += ":";
        }

        if (!DriveLetterPattern.IsMatch(value))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректная буква целевого раздела. Ожидается вид D:.");
        }

        return value;
    }

    private void EnsureElevated()
    {
        if (_adminService.IsElevated)
        {
            return;
        }

        throw new BcdOperationException(
            BcdErrorKind.AccessDenied,
            "Для работы с образами нужны права администратора: DISM и bcdboot изменяют систему. " +
            "Перезапустите приложение от имени администратора.");
    }

    private static string CombineOutput(ProcessResult result)
    {
        return (result.StandardOutput + Environment.NewLine + result.StandardError).Trim();
    }

    private static string Truncate(string value)
    {
        const int limit = 2000;
        return value.Length <= limit ? value : value[..limit] + "…";
    }
}
