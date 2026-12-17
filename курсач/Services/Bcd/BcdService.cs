using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using OsBootManager.Models.Bcd;
using OsBootManager.Models.System;
using OsBootManager.Services.Abstractions;

namespace OsBootManager.Services.Bcd;

/// <summary>
/// Работа с реальным хранилищем BCD через bcdedit.exe.
/// Любое изменение выполняется только после обязательного экспорта хранилища.
/// </summary>
public sealed partial class BcdService : IBcdService
{
    private const int MinTimeoutSeconds = 0;
    private const int MaxTimeoutSeconds = 999;

    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);
    private static readonly string BcdEditPath =
        Path.Combine(Environment.SystemDirectory, "bcdedit.exe");

    /// <summary>Идентификатор записи BCD: {guid} или {bootmgr}.</summary>
    private static readonly Regex IdentifierPattern = new(
        @"^\{[^{}\s]+\}$",
        RegexOptions.Compiled);

    /// <summary>Идентификатор, который bcdedit /create печатает в локализованном сообщении.</summary>
    private static readonly Regex CreatedIdentifierPattern = new(
        @"\{[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}",
        RegexOptions.Compiled);

    private static readonly Regex DriveLetterPattern = new(
        @"^[A-Za-z]:$",
        RegexOptions.Compiled);

    private readonly IProcessRunner _processRunner;
    private readonly IAdminService _adminService;
    private readonly ILogService _logService;

    public BcdService(
        IProcessRunner processRunner,
        IAdminService adminService,
        ILogService logService,
        string? backupDirectory = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _adminService = adminService ?? throw new ArgumentNullException(nameof(adminService));
        _logService = logService ?? throw new ArgumentNullException(nameof(logService));

        if (!string.IsNullOrWhiteSpace(backupDirectory))
        {
            BackupDirectory = backupDirectory;
            return;
        }

        var root = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            root = AppContext.BaseDirectory;
        }

        BackupDirectory = Path.Combine(root, "OsBootManager", "Backups");
    }

    public string BackupDirectory { get; }

    public async Task<BcdStore> GetStoreAsync(CancellationToken cancellationToken = default)
    {
        EnsureElevated();

        _logService.Write(LogLevel.Info, "BCD", "Чтение хранилища: bcdedit /enum");

        var result = await RunEnumAsync(cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            _logService.Write(LogLevel.Error, "BCD", "bcdedit вернул пустой вывод.");
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                "bcdedit не вернул данные хранилища BCD. Хранилище не изменялось.",
                result.StandardError.Trim());
        }

        var store = BcdParser.Parse(result.StandardOutput);

        if (store.Entries.Count == 0)
        {
            _logService.Write(LogLevel.Error, "BCD", "Не удалось разобрать ни одной записи BCD.");
            throw new BcdOperationException(
                BcdErrorKind.InvalidOutput,
                "Не удалось разобрать записи BCD. Формат вывода bcdedit отличается от ожидаемого.",
                Truncate(result.StandardOutput, 4000));
        }

        _logService.Write(
            LogLevel.Success,
            "BCD",
            $"Прочитано записей: {store.BootLoaderCount}, тайм-аут: {FormatTimeout(store.TimeoutSeconds)}.");

        return store;
    }

    public Task<BcdChangeResult> SetTimeoutAsync(
        int seconds,
        CancellationToken cancellationToken = default)
    {
        if (seconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Тайм-аут должен быть в диапазоне от {MinTimeoutSeconds} до {MaxTimeoutSeconds} секунд.");
        }

        return RunMutationAsync(
            $"timeout = {seconds} с",
            new[] { "/timeout", seconds.ToString(CultureInfo.InvariantCulture) },
            $"Тайм-аут меню загрузки установлен: {seconds} с.",
            cancellationToken);
    }

    public async Task<BcdChangeResult> SetDefaultEntryAsync(
        string identifier,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || !IdentifierPattern.IsMatch(identifier))
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "Некорректный идентификатор загрузочной записи.");
        }

        // Проверяем, что запись реально существует и является загрузчиком ОС.
        var store = await GetStoreAsync(cancellationToken).ConfigureAwait(false);
        var entry = store.Entries.FirstOrDefault(
            item => item.Identifier.Equals(identifier.Trim(), StringComparison.OrdinalIgnoreCase));

        if (entry is null)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Запись {identifier} не найдена в текущем хранилище BCD. Изменение отменено.");
        }

        if (entry.Kind != BcdEntryKind.BootLoader)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                $"Запись «{entry.Description}» не является загрузчиком ОС и не может быть назначена по умолчанию.");
        }

        return await RunMutationAsync(
                $"default = {entry.Description} ({entry.Identifier})",
                new[] { "/default", entry.Identifier },
                $"Запись по умолчанию: {entry.Description}.",
                cancellationToken)
            .ConfigureAwait(false);
    }

    public Task<BcdChangeResult> SetBootMenuVisibilityAsync(
        bool visible,
        CancellationToken cancellationToken = default)
    {
        var value = visible ? "yes" : "no";

        return RunMutationAsync(
            $"displaybootmenu = {value}",
            new[] { "/set", "{bootmgr}", "displaybootmenu", value },
            visible ? "Меню загрузки будет отображаться." : "Меню загрузки скрыто.",
            cancellationToken);
    }

    public async Task<BcdChangeResult> SetBootMenuPolicyAsync(
        BootMenuPolicy policy,
        CancellationToken cancellationToken = default)
    {
        var value = policy == BootMenuPolicy.Legacy ? "Legacy" : "Standard";
        var description = policy == BootMenuPolicy.Legacy
            ? "Политика меню загрузки: Legacy."
            : "Политика меню загрузки: Standard.";

        // bootmenupolicy — элемент загрузчика ОС (BcdOSLoaderInteger_BootMenuPolicy).
        // К {bootmgr} он не применяется, поэтому команда /set {bootmgr} завершается ошибкой.
        var store = await GetStoreAsync(cancellationToken).ConfigureAwait(false);
        var target = store.PolicyTargetEntry;

        if (target is null)
        {
            throw new BcdOperationException(
                BcdErrorKind.InvalidRequest,
                "В хранилище BCD не найдена загрузочная запись Windows, к которой можно применить политику меню. Изменение отменено.");
        }

        return await RunMutationAsync(
                $"bootmenupolicy = {value} ({target.Description})",
                new[] { "/set", target.Identifier, "bootmenupolicy", value },
                description,
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<BcdEntry>> GetFirmwareEntriesAsync(
        CancellationToken cancellationToken = default)
    {
        EnsureElevated();

        _logService.Write(LogLevel.Info, "BCD", "Чтение записей UEFI: bcdedit /enum firmware");

        var result = await RunBcdEditAsync(new[] { "/enum", "firmware" }, cancellationToken)
            .ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            // На BIOS-системах хранилища встроенного ПО нет — это штатная ситуация, а не сбой.
            _logService.Write(
                LogLevel.Info,
                "BCD",
                $"bcdedit /enum firmware завершился с кодом {result.ExitCode}: {result.StandardError.Trim()}");
            return Array.Empty<BcdEntry>();
        }

        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return Array.Empty<BcdEntry>();
        }

        return BcdParser.Parse(result.StandardOutput).Entries;
    }

    private async Task<BcdChangeResult> RunMutationAsync(
        string changeDescription,
        IReadOnlyList<string> arguments,
        string successMessage,
        CancellationToken cancellationToken)
    {
        EnsureElevated();

        var backupPath = await ExportBeforeChangeAsync(changeDescription, cancellationToken)
            .ConfigureAwait(false);

        _logService.Write(
            LogLevel.Info,
            "BCD",
            $"Изменение BCD: {changeDescription}. Резервная копия: {backupPath}");

        try
        {
            var result = await RunBcdEditAsync(arguments, cancellationToken).ConfigureAwait(false);
            ThrowIfFailed(result, $"bcdedit {string.Join(' ', arguments)}");
        }
        catch (BcdOperationException ex)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"Изменение не выполнено: {changeDescription}. {ex.Message}");

            throw new BcdOperationException(
                ex.Kind,
                $"{ex.Message} Резервная копия: {backupPath}",
                ex.Details,
                ex);
        }

        _logService.Write(
            LogLevel.Success,
            "BCD",
            $"{successMessage} Резервная копия: {backupPath}");

        return new BcdChangeResult(successMessage, backupPath);
    }

    private void EnsureElevated()
    {
        if (_adminService.IsElevated)
        {
            return;
        }

        const string message =
            "Для работы с BCD требуются права администратора. " +
            "Перезапустите приложение от имени администратора.";

        _logService.Write(LogLevel.Warning, "BCD", "Операция отменена: нет прав администратора.");
        throw new BcdOperationException(BcdErrorKind.AccessDenied, message);
    }

    private async Task<ProcessResult> RunEnumAsync(CancellationToken cancellationToken)
    {
        var result = await RunBcdEditAsync(new[] { "/enum" }, cancellationToken)
            .ConfigureAwait(false);

        ThrowIfFailed(result, "bcdedit");
        return result;
    }

    private async Task<ProcessResult> RunBcdEditAsync(
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ProcessResult result;

        try
        {
            result = await _processRunner
                .RunAsync(BcdEditPath, arguments, DefaultTimeout, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _logService.Write(LogLevel.Warning, "BCD", "Операция с BCD отменена.");
            throw;
        }
        catch (Exception ex)
        {
            _logService.Write(LogLevel.Error, "BCD", $"Не удалось запустить bcdedit: {ex.Message}");
            throw new BcdOperationException(
                BcdErrorKind.FailedToStart,
                "Не удалось запустить bcdedit.exe. Проверьте, что утилита доступна в системе.",
                ex.Message,
                ex);
        }

        if (result.TimedOut)
        {
            _logService.Write(
                LogLevel.Error,
                "BCD",
                $"bcdedit не ответил за {DefaultTimeout.TotalSeconds:0} с и был остановлен.");

            throw new BcdOperationException(
                BcdErrorKind.Timeout,
                "bcdedit не ответил за отведённое время. Проверьте текущие настройки BCD.");
        }

        return result;
    }

    private void ThrowIfFailed(ProcessResult result, string operation)
    {
        if (result.ExitCode == 0)
        {
            return;
        }

        var details = string.IsNullOrWhiteSpace(result.StandardError)
            ? result.StandardOutput
            : result.StandardError;

        details = details.Trim();

        _logService.Write(
            LogLevel.Error,
            "BCD",
            $"{operation} завершился с кодом {result.ExitCode}: {Truncate(details, 500)}");

        var message = string.IsNullOrWhiteSpace(details)
            ? $"{operation} завершился с кодом {result.ExitCode}."
            : $"{operation} завершился с кодом {result.ExitCode}: {Truncate(details, 300)}";

        throw new BcdOperationException(
            BcdErrorKind.CommandFailed,
            message,
            Truncate(details, 4000));
    }

    private static string FormatTimeout(int? seconds)
        => seconds is null ? "не задан" : $"{seconds} с";

    private static string Truncate(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..maxLength] + "…";
}
