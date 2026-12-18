using System.Diagnostics;
using System.IO;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Bcd;

/// <summary>
/// Файловые операции с каталогом резервных копий BCD.
/// Не запускает bcdedit: экспорт и импорт выполняет <see cref="BcdService"/>.
/// </summary>
public sealed class BackupService : IBackupService
{
    private static readonly string ExplorerPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "explorer.exe");

    private readonly ILogService _logService;

    public BackupService(string backupDirectory, ILogService logService)
    {
        if (string.IsNullOrWhiteSpace(backupDirectory))
        {
            throw new ArgumentException("Каталог резервных копий не задан.", nameof(backupDirectory));
        }

        BackupDirectory = backupDirectory;
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));
    }

    public string BackupDirectory { get; }

    public IReadOnlyList<BcdBackupFile> GetBackups()
    {
        if (!Directory.Exists(BackupDirectory))
        {
            return Array.Empty<BcdBackupFile>();
        }

        try
        {
            return Directory
                .EnumerateFiles(BackupDirectory, "*.bcd", SearchOption.TopDirectoryOnly)
                .Select(CreateItem)
                .Where(item => item is not null)
                .Cast<BcdBackupFile>()
                .OrderByDescending(item => item.CreatedAt)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logService.Write(
                LogLevel.Error,
                "Backup",
                $"Не удалось прочитать каталог резервных копий: {ex.Message}");

            throw new BcdOperationException(
                BcdErrorKind.AccessDenied,
                $"Не удалось прочитать каталог резервных копий: {ex.Message}",
                BackupDirectory,
                ex);
        }
    }

    public void SaveCopy(BcdBackupFile backup, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(backup);

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Не указан файл для сохранения копии.");
        }

        var sourcePath = EnsureInsideBackupDirectory(backup.FilePath);
        var destination = NormalizePath(destinationPath);

        if (string.Equals(sourcePath, destination, StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Исходный и целевой файлы совпадают. Выберите другое имя.");
        }

        try
        {
            var directory = Path.GetDirectoryName(destination);

            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(sourcePath, destination, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logService.Write(
                LogLevel.Error,
                "Backup",
                $"Не удалось сохранить копию «{backup.FileName}»: {ex.Message}");

            throw new BcdOperationException(
                BcdErrorKind.AccessDenied,
                $"Не удалось сохранить копию: {ex.Message}",
                destination,
                ex);
        }

        _logService.Write(
            LogLevel.Success,
            "Backup",
            $"Копия «{backup.FileName}» сохранена в: {destination}");
    }

    public void DeleteBackup(BcdBackupFile backup)
    {
        ArgumentNullException.ThrowIfNull(backup);

        var path = EnsureInsideBackupDirectory(backup.FilePath);

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logService.Write(
                LogLevel.Error,
                "Backup",
                $"Не удалось удалить копию «{backup.FileName}»: {ex.Message}");

            throw new BcdOperationException(
                BcdErrorKind.AccessDenied,
                $"Не удалось удалить файл резервной копии: {ex.Message}",
                path,
                ex);
        }

        _logService.Write(LogLevel.Success, "Backup", $"Резервная копия удалена: {path}");
    }

    public void OpenBackupFolder()
    {
        try
        {
            Directory.CreateDirectory(BackupDirectory);

            var startInfo = new ProcessStartInfo
            {
                FileName = ExplorerPath,
                UseShellExecute = false
            };

            startInfo.ArgumentList.Add(BackupDirectory);
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _logService.Write(
                LogLevel.Error,
                "Backup",
                $"Не удалось открыть каталог резервных копий: {ex.Message}");

            throw new BcdOperationException(
                BcdErrorKind.FailedToStart,
                $"Не удалось открыть каталог резервных копий: {ex.Message}",
                BackupDirectory,
                ex);
        }
    }

    private static BcdBackupFile? CreateItem(string path)
    {
        var info = new FileInfo(path);

        if (!info.Exists)
        {
            return null;
        }

        return new BcdBackupFile(
            info.FullName,
            info.Name,
            new DateTimeOffset(info.LastWriteTime),
            info.Length,
            DetectKind(info.Name));
    }

    private static BcdBackupKind DetectKind(string fileName)
    {
        if (fileName.StartsWith("preimport-", StringComparison.OrdinalIgnoreCase))
        {
            return BcdBackupKind.PreImport;
        }

        return fileName.StartsWith("backup-", StringComparison.OrdinalIgnoreCase)
            ? BcdBackupKind.Manual
            : BcdBackupKind.Automatic;
    }

    private string EnsureInsideBackupDirectory(string path)
    {
        var fullPath = NormalizePath(path);
        var root = NormalizePath(BackupDirectory);

        if (!root.EndsWith(Path.DirectorySeparatorChar))
        {
            root += Path.DirectorySeparatorChar;
        }

        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Файл находится вне каталога резервных копий. Операция отменена.",
                fullPath);
        }

        return fullPath;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректный путь к файлу.",
                ex.Message,
                ex);
        }
    }
}
