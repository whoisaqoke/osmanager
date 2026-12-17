using System.IO;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Bcd;

public sealed partial class BcdService
{
    public async Task<BcdChangeResult> CreateBackupAsync(
        string? destinationPath = null,
        CancellationToken cancellationToken = default)
    {
        EnsureElevated();

        string path;

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            path = BuildAutomaticBackupPath("backup");
        }
        else
        {
            path = NormalizeBackupPath(destinationPath);
            EnsureDirectoryFor(path);
        }

        await ExportToFileAsync(
                path,
                "ручная резервная копия BCD",
                "Не удалось создать резервную копию BCD.",
                cancellationToken)
            .ConfigureAwait(false);

        const string summary = "Резервная копия BCD создана.";
        _logService.Write(LogLevel.Success, "BCD", $"{summary} Файл: {path}");

        return new BcdChangeResult(summary, path);
    }

    public async Task<BcdImportResult> ImportStoreAsync(
        string sourceFilePath,
        CancellationToken cancellationToken = default)
    {
        EnsureElevated();

        if (string.IsNullOrWhiteSpace(sourceFilePath))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Файл резервной копии не выбран.");
        }

        var sourcePath = NormalizeBackupPath(sourceFilePath);

        if (!File.Exists(sourcePath))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Файл резервной копии не найден: {sourcePath}");
        }

        if (new FileInfo(sourcePath).Length == 0)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                "Файл резервной копии пуст. Импорт отменён.",
                sourcePath);
        }

        ValidateBackupHeader(sourcePath);

        _logService.Write(
            LogLevel.Info,
            "BCD",
            $"Восстановление хранилища BCD из файла: {sourcePath}");

        // Обязательная копия текущего хранилища до импорта.
        var preImportPath = BuildAutomaticBackupPath("preimport");

        await ExportToFileAsync(
                preImportPath,
                "обязательный экспорт перед импортом BCD",
                "Не удалось создать резервную копию перед импортом. Импорт отменён.",
                cancellationToken)
            .ConfigureAwait(false);

        try
        {
            var result = await RunBcdEditAsync(
                    new[] { "/import", sourcePath },
                    cancellationToken)
                .ConfigureAwait(false);

            ThrowIfFailed(result, "bcdedit /import");
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Импорт BCD не выполнен: {Path.GetFileName(sourcePath)}. {ex.Message}");

            throw new BcdOperationException(
                ex.Kind,
                $"{ex.Message} Текущее хранилище сохранено: {preImportPath}",
                ex.Details,
                ex);
        }

        string summary;

        try
        {
            var store = await GetStoreAsync(cancellationToken).ConfigureAwait(false);

            summary =
                $"Хранилище BCD восстановлено из файла «{Path.GetFileName(sourcePath)}». " +
                $"Загрузчиков ОС: {store.BootLoaderCount}.";
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Импорт выполнен, но хранилище не читается: {ex.Message}");

            throw new BcdOperationException(
                ex.Kind,
                $"Импорт выполнен, но хранилище BCD не удалось прочитать: {ex.Message} " +
                $"Копия до импорта: {preImportPath}",
                ex.Details,
                ex);
        }

        _logService.Write(
            LogLevel.Success,
            "BCD",
            $"{summary} Копия до импорта: {preImportPath}");

        return new BcdImportResult(summary, sourcePath, preImportPath);
    }

    private string BuildAutomaticBackupPath(string prefix)
    {
        try
        {
            Directory.CreateDirectory(BackupDirectory);

            var baseName = $"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss-fff}";
            var path = Path.Combine(BackupDirectory, baseName + ".bcd");

            var suffix = 1;

            while (File.Exists(path))
            {
                path = Path.Combine(BackupDirectory, $"{baseName}-{suffix++}.bcd");
            }

            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Не удалось подготовить каталог резервных копий: {ex.Message}");

            throw new BcdOperationException(
                BcdErrorKind.AccessDenied,
                "Не удалось создать каталог для резервных копий BCD. Операция отменена.",
                ex.Message,
                ex);
        }
    }

    private static string NormalizeBackupPath(string path)
    {
        try
        {
            var fullPath = Path.GetFullPath(path.Trim());

            if (string.IsNullOrWhiteSpace(fullPath))
            {
                throw new ArgumentException("Пустой путь.", nameof(path));
            }

            return fullPath;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректный путь к файлу резервной копии.",
                ex.Message,
                ex);
        }
    }

    private static void EnsureDirectoryFor(string path)
    {
        var directory = Path.GetDirectoryName(path);

        if (string.IsNullOrEmpty(directory))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Не удалось определить каталог для файла резервной копии.");
        }

        try
        {
            Directory.CreateDirectory(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BcdOperationException(
                BcdErrorKind.AccessDenied,
                $"Не удалось создать каталог для резервной копии: {directory}",
                ex.Message,
                ex);
        }
    }

    private static void ValidateBackupHeader(string path)
    {
        try
        {
            Span<byte> header = stackalloc byte[4];

            using var stream = File.OpenRead(path);

            var valid = stream.Read(header) == header.Length
                && header[0] == (byte)'r'
                && header[1] == (byte)'e'
                && header[2] == (byte)'g'
                && header[3] == (byte)'f';

            if (!valid)
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidOutput,
                    "Выбранный файл не является резервной копией BCD. " +
                    "Ожидается файл, созданный командой bcdedit /export. Импорт отменён.",
                    path);
            }
        }
        catch (BcdOperationException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                "Не удалось прочитать выбранный файл резервной копии. Импорт отменён.",
                ex.Message,
                ex);
        }
    }

    private async Task<string> ExportToFileAsync(
        string path,
        string purpose,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        _logService.Write(
            LogLevel.Info,
            "BCD",
            $"Экспорт BCD ({purpose}): {path}");

        ProcessResult result;

        try
        {
            result = await RunBcdEditAsync(new[] { "/export", path }, cancellationToken)
                .ConfigureAwait(false);

            ThrowIfFailed(result, "bcdedit /export");
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Экспорт BCD не выполнен: {ex.Message}");

            throw new BcdOperationException(
                ex.Kind,
                $"{failureMessage} {ex.Message}",
                ex.Details,
                ex);
        }

        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            _logService.Write(LogLevel.Error, "BCD", $"bcdedit /export не создал файл: {path}");
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                $"{failureMessage} bcdedit /export завершился без ошибки, но файл не создан.",
                path);
        }

        _logService.Write(LogLevel.Success, "BCD", $"Резервная копия BCD создана: {path}");
        return path;
    }

    private Task<string> ExportBeforeChangeAsync(
        string changeDescription,
        CancellationToken cancellationToken)
    {
        var path = BuildAutomaticBackupPath("bcd");

        return ExportToFileAsync(
            path,
            $"обязательный экспорт перед изменением ({changeDescription})",
            "Не удалось создать обязательный экспорт BCD. Изменение отменено.",
            cancellationToken);
    }
}
