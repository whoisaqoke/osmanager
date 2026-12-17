using System.Buffers;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using OsBootManager.Infrastructure.Formatting;
using OsBootManager.Infrastructure.Storage;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Install;

/// <summary>
/// Готовит установку Windows без загрузочного носителя:
/// копирует содержимое ISO на локальный том, добавляет в boot.wim автозапуск установщика
/// и создаёт запись BCD, которая грузит WinPE из WIM в памяти (ramdisk).
/// </summary>
public sealed class WinPeInstallService : IWinPeInstallService
{
    private const string InstallRootFolder = "OSBootManager";
    private const string SetupFolder = "Setup";
    private const string MarkerFileName = ".osbm-install";

    private const string BootWimRelativePath = @"\OSBootManager\Setup\sources\boot.wim";
    private const string SdiRelativePath = @"\OSBootManager\Setup\boot\boot.sdi";
    private const string SetupRootRelativePath = @"\OSBootManager\Setup\";

    private const int CopyBufferSize = 1024 * 1024;
    private const long SpaceHeadroomBytes = 256L * 1024 * 1024;

    private const string EntryDescription = "Установка Windows (без носителя)";

    private static readonly Regex RamdiskDevicePattern = new(
        @"^ramdisk=\[(?<drive>[A-Za-z]:)\](?<path>[^,]+),\{ramdiskoptions\}$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly TimeSpan DismTimeout = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DismUnmountTimeout = TimeSpan.FromMinutes(5);

    private static readonly string DismPath = Path.Combine(Environment.SystemDirectory, "Dism.exe");

    private readonly IBcdService _bcdService;
    private readonly IIsoMounter _isoMounter;
    private readonly ISystemInfoService _systemInfoService;
    private readonly IAdminService _adminService;
    private readonly IProcessRunner _processRunner;
    private readonly ILogService _logService;

    public WinPeInstallService(
        IBcdService bcdService,
        IIsoMounter isoMounter,
        ISystemInfoService systemInfoService,
        IAdminService adminService,
        IProcessRunner processRunner,
        ILogService logService)
    {
        _bcdService = bcdService ?? throw new ArgumentNullException(nameof(bcdService));
        _isoMounter = isoMounter ?? throw new ArgumentNullException(nameof(isoMounter));
        _systemInfoService = systemInfoService ?? throw new ArgumentNullException(nameof(systemInfoService));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    public Task<WinPeImageInfo> InspectAsync(string isoPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);

        return Task.Run(
            () =>
            {
                var info = ValidateIsoFile(isoPath);

                cancellationToken.ThrowIfCancellationRequested();

                using var mount = _isoMounter.Mount(isoPath);
                var plan = BuildCopyPlan(mount.RootPath);

                cancellationToken.ThrowIfCancellationRequested();

                return new WinPeImageInfo(
                    isoPath,
                    info.Name,
                    info.Length,
                    plan.TotalBytes + SpaceHeadroomBytes,
                    plan.Files.Count);
            },
            cancellationToken);
    }

    public async Task<BcdChangeResult> PrepareAsync(
        string isoPath,
        string driveLetter,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(isoPath);
        EnsureElevated();

        var drive = NormalizeDriveLetter(driveLetter);
        var setupRoot = GetSetupRoot(drive);

        progress?.Report(new InstallProgress("Проверка целевого тома", 2));
        EnsureTargetVolume(drive);

        cancellationToken.ThrowIfCancellationRequested();
        await EnsureNoPreparedEntryAsync(cancellationToken).ConfigureAwait(false);

        // Монтирование и обход каталогов ISO синхронные: уводим их с UI-потока.
        var (mount, plan) = await Task.Run(
                () =>
                {
                    var mounted = _isoMounter.Mount(isoPath);

                    try
                    {
                        return (mounted, BuildCopyPlan(mounted.RootPath));
                    }
                    catch
                    {
                        mounted.Dispose();
                        throw;
                    }
                },
                cancellationToken)
            .ConfigureAwait(false);

        using var mountedIso = mount;

        progress?.Report(new InstallProgress("Проверка свободного места", 4));
        EnsureEnoughSpace(drive, plan.TotalBytes);

        ResetTargetDirectory(setupRoot);

        try
        {
            _logService.Write(
                LogLevel.Info,
                "Install",
                $"Копирование образа «{Path.GetFileName(isoPath)}» на {drive} ({plan.Files.Count} файлов).");

            await CopyAsync(mount.RootPath, setupRoot, plan, progress, cancellationToken)
                .ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            progress?.Report(new InstallProgress("Подготовка WinPE", 78));
            await InjectAutoStartAsync(setupRoot, cancellationToken).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            progress?.Report(new InstallProgress("Запись в BCD", 92));

            var request = new WinPeEntryRequest(
                EntryDescription,
                drive,
                BootWimRelativePath,
                SdiRelativePath,
                await IsUefiAsync(cancellationToken).ConfigureAwait(false));

            var result = await _bcdService.CreateWinPeEntryAsync(request, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new InstallProgress("Готово", 100));

            _logService.Write(
                LogLevel.Success,
                "Install",
                $"Установщик без носителя подготовлен на {drive}. Запись: «{EntryDescription}».");

            return result;
        }
        catch (OperationCanceledException)
        {
            CleanupTargetDirectory(setupRoot);
            _logService.Write(LogLevel.Warning, "Install", "Подготовка установщика отменена пользователем.");
            throw;
        }
        catch (Exception)
        {
            // BCD-запись создаётся последней, поэтому при сбое достаточно убрать файлы.
            CleanupTargetDirectory(setupRoot);
            throw;
        }
    }

    public async Task<BcdChangeResult> RemoveAsync(
        string identifier,
        string device,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
        EnsureElevated();

        progress?.Report(new InstallProgress("Удаление записи BCD", 10));

        var result = await _bcdService.RemoveWinPeEntryAsync(identifier, cancellationToken)
            .ConfigureAwait(false);

        var setupRoot = TryGetSetupRoot(device);

        if (setupRoot is not null
            && File.Exists(Path.Combine(setupRoot, MarkerFileName)))
        {
            progress?.Report(new InstallProgress("Удаление скопированных файлов", 60));

            var freed = CleanupTargetDirectory(setupRoot);

            _logService.Write(
                LogLevel.Success,
                "Install",
                $"Файлы установщика удалены: {setupRoot} (освобождено {SizeFormatter.Format(freed)}).");
        }

        progress?.Report(new InstallProgress("Готово", 100));
        return result;
    }

    /// <summary>
    /// Не даёт создать вторую запись установщика: файлы всё равно одни и те же.
    /// </summary>
    private async Task EnsureNoPreparedEntryAsync(CancellationToken cancellationToken)
    {
        var store = await _bcdService.GetStoreAsync(cancellationToken).ConfigureAwait(false);

        var existing = store.Entries.FirstOrDefault(
            entry => entry.Device is { } device
                     && device.StartsWith("ramdisk=", StringComparison.OrdinalIgnoreCase)
                     && device.Contains(SetupRootRelativePath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Установщик уже добавлен в меню загрузки («{existing.Description}»). " +
                "Удалите существующую запись в этом разделе и повторите подготовку.");
        }
    }

    private static FileInfo ValidateIsoFile(string isoPath)
    {
        var info = new FileInfo(isoPath);

        if (!info.Exists)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Файл образа не найден: {isoPath}");
        }

        if (!info.Extension.Equals(".iso", StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Поддерживаются только ISO-образы (.iso).");
        }

        return info;
    }

    private static CopyPlan BuildCopyPlan(string rootPath)
    {
        var requiredFiles = new[]
        {
            "setup.exe",
            @"sources\boot.wim",
            @"boot\boot.sdi"
        };

        foreach (var relative in requiredFiles)
        {
            if (!File.Exists(Path.Combine(rootPath, relative)))
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidRequest,
                    "Образ не является установочным образом Windows: " +
                    $"в нём нет файла {relative}.",
                    rootPath);
            }
        }

        var hasInstallImage = WindowsMedia.FindInstallImage(rootPath) is not null;

        if (!hasInstallImage)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "В образе нет sources\\install.wim или sources\\install.esd — " +
                "устанавливать систему не из чего.",
                rootPath);
        }

        WindowsMedia.EnsureCompatibleArchitecture(rootPath);

        var files = new List<PlannedFile>();
        long total = 0;

        foreach (var path in Directory.EnumerateFiles(rootPath, "*", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(rootPath, path);
            var length = new FileInfo(path).Length;

            files.Add(new PlannedFile(relativePath, length));
            total += length;
        }

        if (files.Count == 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Образ пуст или не читается.",
                rootPath);
        }

        return new CopyPlan(files, total);
    }

    private async Task CopyAsync(
        string sourceRoot,
        string setupRoot,
        CopyPlan plan,
        IProgress<InstallProgress>? progress,
        CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferSize);

        try
        {
            long copied = 0;
            var lastPercent = -1;

            foreach (var file in plan.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var destinationPath = Path.Combine(setupRoot, file.RelativePath);
                var directory = Path.GetDirectoryName(destinationPath);

                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                await using (var source = new FileStream(
                                 Path.Combine(sourceRoot, file.RelativePath),
                                 FileMode.Open,
                                 FileAccess.Read,
                                 FileShare.Read,
                                 CopyBufferSize,
                                 FileOptions.Asynchronous | FileOptions.SequentialScan))
                await using (var destination = new FileStream(
                                 destinationPath,
                                 FileMode.Create,
                                 FileAccess.Write,
                                 FileShare.None,
                                 CopyBufferSize,
                                 FileOptions.Asynchronous | FileOptions.SequentialScan))
                {
                    int read;

                    while ((read = await source.ReadAsync(buffer.AsMemory(0, CopyBufferSize), cancellationToken)
                               .ConfigureAwait(false)) > 0)
                    {
                        await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken)
                            .ConfigureAwait(false);

                        copied += read;

                        var percent = plan.TotalBytes == 0
                            ? 70
                            : 6 + (int)(72L * copied / plan.TotalBytes);

                        if (percent != lastPercent)
                        {
                            lastPercent = percent;
                            progress?.Report(new InstallProgress("Копирование образа", percent));
                        }
                    }
                }

                // Файлы на ISO помечены «только для чтения»; DISM не смонтирует такой boot.wim.
                File.SetAttributes(destinationPath, FileAttributes.Normal);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private async Task InjectAutoStartAsync(string setupRoot, CancellationToken cancellationToken)
    {
        var wimPath = Path.Combine(setupRoot, "sources", "boot.wim");
        var mountDirectory = Path.Combine(
            Path.GetTempPath(),
            "osbm-wim-" + Guid.NewGuid().ToString("N")[..8]);

        Directory.CreateDirectory(mountDirectory);

        try
        {
            await RunDismAsync(
                    new[] { "/Mount-Wim", "/WimFile:" + wimPath, "/Index:1", "/MountDir:" + mountDirectory, "/Quiet" },
                    DismTimeout,
                    cancellationToken)
                .ConfigureAwait(false);

            var system32 = Path.Combine(mountDirectory, "Windows", "System32");

            if (!Directory.Exists(system32))
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidOutput,
                    "В boot.wim не найден каталог Windows\\System32: образ не похож на WinPE.",
                    wimPath);
            }

            await File.WriteAllTextAsync(
                    Path.Combine(system32, "winpeshl.ini"),
                    WinPeScripts.WinPeshIni,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
                    cancellationToken)
                .ConfigureAwait(false);

            await File.WriteAllTextAsync(
                    Path.Combine(system32, "osbm-setup.cmd"),
                    WinPeScripts.SetupScript,
                    Encoding.ASCII,
                    cancellationToken)
                .ConfigureAwait(false);

            await RunDismAsync(
                    new[] { "/Unmount-Wim", "/MountDir:" + mountDirectory, "/Commit", "/Quiet" },
                    DismTimeout,
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            await TryUnmountAsync(mountDirectory).ConfigureAwait(false);
            throw;
        }
        finally
        {
            TryDeleteDirectory(mountDirectory);
        }
    }

    private async Task RunDismAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ProcessResult result;

        try
        {
            result = await _processRunner
                .RunAsync(DismPath, arguments, timeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BcdOperationException(
                BcdErrorKind.FailedToStart,
                "Не удалось запустить DISM. Проверьте, что утилита доступна в системе.",
                ex.Message,
                ex);
        }

        // 0 — успех, 3010 — успех с требованием перезагрузки.
        if (result.ExitCode is 0 or 3010)
        {
            return;
        }

        var details = string.IsNullOrWhiteSpace(result.StandardError)
            ? result.StandardOutput
            : result.StandardError;

        _logService.Write(
            LogLevel.Error,
            "Install",
            $"dism {arguments[0]} завершился с кодом {result.ExitCode}: {details.Trim()}");

        throw new BcdOperationException(
            BcdErrorKind.CommandFailed,
            $"DISM {arguments[0]} завершился с кодом {result.ExitCode}. " +
            "Образ не удалось изменить, установщик не подготовлен.",
            details.Trim());
    }

    private async Task TryUnmountAsync(string mountDirectory)
    {
        try
        {
            var result = await _processRunner
                .RunAsync(
                    DismPath,
                    new[] { "/Unmount-Wim", "/MountDir:" + mountDirectory, "/Discard", "/Quiet" },
                    DismUnmountTimeout,
                    CancellationToken.None)
                .ConfigureAwait(false);

            if (result.ExitCode == 0)
            {
                return;
            }
        }
        catch (Exception)
        {
            // Ниже выполняется общая очистка.
        }

        try
        {
            await _processRunner
                .RunAsync(
                    DismPath,
                    new[] { "/Cleanup-Wim" },
                    DismUnmountTimeout,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Очистка не критична для результата операции.
        }
    }

    private async Task<bool> IsUefiAsync(CancellationToken cancellationToken)
    {
        try
        {
            var overview = await _systemInfoService.GetOverviewAsync(cancellationToken).ConfigureAwait(false);

            if (overview.Firmware == FirmwareKind.Uefi)
            {
                return true;
            }

            if (overview.Firmware == FirmwareKind.Bios)
            {
                return false;
            }
        }
        catch (Exception)
        {
            // Ниже используется структурная проверка BCD.
        }

        try
        {
            var store = await _bcdService.GetStoreAsync(cancellationToken).ConfigureAwait(false);

            return store.BootManagerPath?.EndsWith(".efi", StringComparison.OrdinalIgnoreCase) == true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void EnsureElevated()
    {
        if (_adminService.IsElevated)
        {
            return;
        }

        throw new BcdOperationException(
            BcdErrorKind.AccessDenied,
            "Для подготовки установщика и записи BCD нужны права администратора. " +
            "Перезапустите приложение от имени администратора.");
    }

    private static string NormalizeDriveLetter(string driveLetter)
    {
        if (string.IsNullOrWhiteSpace(driveLetter))
        {
            throw new BcdOperationException(BcdErrorKind.InvalidRequest, "Не выбран целевой том.");
        }

        var value = driveLetter.Trim().TrimEnd('\\');

        if (value.Length != 2 || value[1] != ':' || !char.IsAsciiLetter(value[0]))
        {
            throw new BcdOperationException(BcdErrorKind.InvalidRequest, "Некорректная буква целевого тома.");
        }

        return char.ToUpperInvariant(value[0]) + ":";
    }

    private static void EnsureTargetVolume(string drive)
    {
        DriveInfo info;

        try
        {
            info = new DriveInfo(drive + "\\");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Том {drive} недоступен. Выберите другой том.",
                ex.Message,
                ex);
        }

        if (!info.IsReady)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Том {drive} не готов. Выберите другой том.");
        }

        if (info.DriveType != DriveType.Fixed)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Установщик можно разместить только на локальном диске.");
        }

        if (!info.DriveFormat.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Том {drive} отформатирован в {info.DriveFormat}. " +
                "Нужен NTFS: загрузка WIM и установщик Windows не работают с FAT32 или exFAT.");
        }
    }

    private static void EnsureEnoughSpace(string drive, long requiredBytes)
    {
        var info = new DriveInfo(drive + "\\");
        var needed = requiredBytes + SpaceHeadroomBytes;

        if (info.AvailableFreeSpace >= needed)
        {
            return;
        }

        throw new BcdOperationException(
            BcdErrorKind.InvalidRequest,
            $"На томе {drive} недостаточно места: нужно {SizeFormatter.Format(needed)}, " +
            $"свободно {SizeFormatter.Format(info.AvailableFreeSpace)}.");
    }

    private static string GetSetupRoot(string drive)
        => Path.Combine(drive + "\\", InstallRootFolder, SetupFolder);

    private void ResetTargetDirectory(string setupRoot)
    {
        if (Directory.Exists(setupRoot))
        {
            var marker = Path.Combine(setupRoot, MarkerFileName);

            if (!File.Exists(marker))
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidRequest,
                    $"Каталог {setupRoot} уже существует и создан не этим приложением. " +
                    "Удалите его вручную или выберите другой том.",
                    setupRoot);
            }

            TryDeleteDirectory(setupRoot);
        }

        Directory.CreateDirectory(setupRoot);

        File.WriteAllText(
            Path.Combine(setupRoot, MarkerFileName),
            "Каталог создан OS Boot Manager для установки Windows без носителя.\n");
    }

    private long CleanupTargetDirectory(string setupRoot)
    {
        var marker = Path.Combine(setupRoot, MarkerFileName);

        if (!File.Exists(marker))
        {
            return 0;
        }

        var freed = MeasureDirectory(setupRoot);

        TryDeleteDirectory(setupRoot);

        var installRoot = Path.GetDirectoryName(setupRoot);

        try
        {
            if (installRoot is not null
                && Directory.Exists(installRoot)
                && !Directory.EnumerateFileSystemEntries(installRoot).Any())
            {
                Directory.Delete(installRoot);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Пустой служебный каталог можно оставить.
        }

        return freed;
    }

    /// <summary>
    /// Проверяет, что ramdisk-запись указывает на каталог, созданный приложением,
    /// и возвращает путь к нему. Чужие записи не удаляются.
    /// </summary>
    private static string? TryGetSetupRoot(string device)
    {
        if (string.IsNullOrWhiteSpace(device))
        {
            return null;
        }

        var match = RamdiskDevicePattern.Match(device.Trim());

        if (!match.Success)
        {
            return null;
        }

        var relativePath = match.Groups["path"].Value;

        if (!relativePath.StartsWith(SetupRootRelativePath, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var drive = match.Groups["drive"].Value.ToUpperInvariant();
        return GetSetupRoot(drive);
    }

    private static long MeasureDirectory(string path)
    {
        try
        {
            return Directory
                .EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logService.Write(LogLevel.Warning, "Install", $"Не удалось удалить каталог {path}: {ex.Message}");
        }
    }

    private sealed record PlannedFile(string RelativePath, long Length);

    private sealed record CopyPlan(IReadOnlyList<PlannedFile> Files, long TotalBytes);
}

