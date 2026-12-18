using System.IO;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Bcd;

public sealed partial class BcdService
{
    public async Task<BcdChangeResult> CreateWinPeEntryAsync(
        WinPeEntryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var description = request.Description.Trim();

        if (description.Length == 0 || description.Length > 80)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Описание записи должно содержать от 1 до 80 символов.");
        }

        if (!DriveLetterPattern.IsMatch(request.DriveLetter))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректная буква целевого тома. Ожидается вид C:.");
        }

        if (!IsRootedImagePath(request.WimPath, ".wim") || !IsRootedImagePath(request.SdiPath, ".sdi"))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректные пути к файлам WinPE. Ожидаются пути от корня тома.");
        }

        EnsureElevated();

        var ramdiskOptions = await GetRamdiskOptionsAsync(cancellationToken).ConfigureAwait(false);

        if (ramdiskOptions is not null
            && !ramdiskOptions.Contains(request.SdiPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "В BCD уже есть объект {ramdiskoptions}, привязанный к другому SDI (другой среде WinPE). " +
                "Добавление отменено, чтобы не сломать существующую запись. " +
                "Удалите старую запись WinPE и повторите подготовку.");
        }

        var changeDescription = $"добавление установщика Windows без носителя ({description})";

        var backupPath = await ExportBeforeChangeAsync(changeDescription, cancellationToken)
            .ConfigureAwait(false);

        var createdRamdiskOptions = false;
        string? createdIdentifier = null;

        try
        {
            if (ramdiskOptions is null)
            {
                await RunCommandAsync(
                        new[] { "/create", "{ramdiskoptions}" },
                        cancellationToken)
                    .ConfigureAwait(false);

                createdRamdiskOptions = true;
            }

            await RunCommandAsync(
                    new[] { "/set", "{ramdiskoptions}", "ramdisksdidevice", "partition=" + request.DriveLetter },
                    cancellationToken)
                .ConfigureAwait(false);

            await RunCommandAsync(
                    new[] { "/set", "{ramdiskoptions}", "ramdisksdipath", request.SdiPath },
                    cancellationToken)
                .ConfigureAwait(false);

            var createResult = await RunCommandAsync(
                    new[] { "/create", "/d", description, "/application", "osloader" },
                    cancellationToken)
                .ConfigureAwait(false);

            createdIdentifier = FindCreatedIdentifier(createResult.StandardOutput);

            if (createdIdentifier is null)
            {
                throw new BcdOperationException(
                    BcdErrorKind.InvalidOutput,
                    "bcdedit не вернул идентификатор созданной записи. Добавление отменено.",
                    Truncate(createResult.StandardOutput, 2000));
            }

            var loaderPath = request.Uefi
                ? @"\windows\system32\boot\winload.efi"
                : @"\windows\system32\boot\winload.exe";

            var ramdiskDevice =
                $"ramdisk=[{request.DriveLetter}]{request.WimPath},{{ramdiskoptions}}";

            var steps = new[]
            {
                new[] { "/set", createdIdentifier, "device", ramdiskDevice },
                new[] { "/set", createdIdentifier, "osdevice", ramdiskDevice },
                new[] { "/set", createdIdentifier, "path", loaderPath },
                new[] { "/set", createdIdentifier, "systemroot", @"\windows" },
                new[] { "/set", createdIdentifier, "winpe", "yes" },
                new[] { "/set", createdIdentifier, "detecthal", "yes" },
                new[] { "/displayorder", createdIdentifier, "/addlast" }
            };

            foreach (var step in steps)
            {
                await RunCommandAsync(step, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (BcdOperationException ex)
        {
            await RollbackWinPeEntryAsync(createdIdentifier, createdRamdiskOptions).ConfigureAwait(false);

            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Запись установщика без носителя не создана: {ex.Message}");

            throw new BcdOperationException(
                ex.Kind,
                $"{ex.Message} Изменения в BCD отменены. Резервная копия: {backupPath}",
                ex.Details,
                ex);
        }
        catch (OperationCanceledException)
        {
            // Отмена между командами bcdedit не должна оставлять недоделанную запись.
            await RollbackWinPeEntryAsync(createdIdentifier, createdRamdiskOptions).ConfigureAwait(false);

            _logService.Write(
                LogLevel.Warning,
                "BCD",
                $"Создание записи установщика без носителя отменено. Резервная копия: {backupPath}");

            throw;
        }

        var summary = $"Добавлена загрузка установщика Windows без носителя: {description}.";

        _logService.Write(LogLevel.Success, "BCD", $"{summary} Резервная копия: {backupPath}");

        return new BcdChangeResult(summary, backupPath);
    }

    public async Task<BcdChangeResult> RemoveWinPeEntryAsync(
        string identifier,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || !IdentifierPattern.IsMatch(identifier.Trim()))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректный идентификатор загрузочной записи.");
        }

        var store = await GetStoreAsync(cancellationToken).ConfigureAwait(false);

        var entry = store.Entries.FirstOrDefault(
            item => item.Identifier.Equals(identifier.Trim(), StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Запись {identifier} не найдена в текущем хранилище BCD. Удаление отменено.");
        }

        if (entry.Device is null
            || !entry.Device.StartsWith("ramdisk=", StringComparison.OrdinalIgnoreCase))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Запись «{entry.Description}» не является загрузкой WinPE из образа в памяти. " +
                "Удаление отменено.");
        }

        return await RunMutationAsync(
                $"удаление загрузки установщика без носителя ({entry.Description})",
                new[] { "/delete", entry.Identifier, "/f" },
                $"Запись «{entry.Description}» удалена из меню загрузки.",
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Возвращает вывод <c>/enum {ramdiskoptions}</c> или null, если объекта нет.
    /// Нужно, чтобы не перезаписать SDI чужой среды WinPE.
    /// </summary>
    private async Task<string?> GetRamdiskOptionsAsync(CancellationToken cancellationToken)
    {
        var result = await RunBcdEditAsync(new[] { "/enum", "{ramdiskoptions}" }, cancellationToken)
            .ConfigureAwait(false);

        return result.ExitCode == 0
               && result.StandardOutput.Contains("{ramdiskoptions}", StringComparison.OrdinalIgnoreCase)
            ? result.StandardOutput
            : null;
    }

    private async Task RollbackWinPeEntryAsync(string? identifier, bool createdRamdiskOptions)
    {
        if (identifier is not null)
        {
            await TryRunBcdEditAsync(new[] { "/delete", identifier, "/f" }).ConfigureAwait(false);
        }

        if (createdRamdiskOptions)
        {
            await TryRunBcdEditAsync(new[] { "/delete", "{ramdiskoptions}", "/f" }).ConfigureAwait(false);
        }
    }

    private async Task TryRunBcdEditAsync(IReadOnlyList<string> arguments)
    {
        var command = string.Join(' ', arguments);

        try
        {
            var result = await RunBcdEditAsync(arguments, CancellationToken.None).ConfigureAwait(false);

            if (result.ExitCode != 0)
            {
                _logService.Write(
                    LogLevel.Warning,
                    "BCD",
                    $"Откат: bcdedit {command} завершился с кодом {result.ExitCode}.");
            }
        }
        catch (Exception ex)
        {
            _logService.Write(LogLevel.Warning, "BCD", $"Откат не выполнен: bcdedit {command}: {ex.Message}");
        }
    }

    private async Task<ProcessResult> RunCommandAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var result = await RunBcdEditAsync(arguments, cancellationToken).ConfigureAwait(false);
        ThrowIfFailed(result, $"bcdedit {arguments[0]}");
        return result;
    }

    private static string? FindCreatedIdentifier(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return null;
        }

        var match = CreatedIdentifierPattern.Match(output);
        return match.Success ? match.Value : null;
    }

    private static bool IsRootedImagePath(string path, string extension)
    {
        return !string.IsNullOrWhiteSpace(path)
               && path[0] == '\\'
               && path.Length > extension.Length
               && path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
               && !path.Contains('"', StringComparison.Ordinal)
               && !path.Contains(',', StringComparison.Ordinal);
    }
}
