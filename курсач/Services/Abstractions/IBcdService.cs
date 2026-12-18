using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;

namespace OsBootManager.Services.Abstractions;

public interface IBcdService
{
    /// <summary>Читает и разбирает реальное хранилище BCD через bcdedit /enum.</summary>
    Task<BcdStore> GetStoreAsync(CancellationToken cancellationToken = default);

    /// <summary>Каталог, в который сохраняются обязательные экспорты BCD перед изменениями.</summary>
    string BackupDirectory { get; }

    /// <summary>
    /// Создаёт резервную копию BCD через bcdedit /export.
    /// Если путь не задан, файл сохраняется в <see cref="BackupDirectory"/>.
    /// </summary>
    Task<BcdChangeResult> CreateBackupAsync(
        string? destinationPath = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Восстанавливает BCD из файла через bcdedit /import.
    /// Перед импортом обязательно создаётся резервная копия текущего хранилища.
    /// </summary>
    Task<BcdImportResult> ImportStoreAsync(
        string sourceFilePath,
        CancellationToken cancellationToken = default);

    /// <summary>Устанавливает тайм-аут меню загрузки (bcdedit /timeout).</summary>
    Task<BcdChangeResult> SetTimeoutAsync(
        int seconds,
        CancellationToken cancellationToken = default);

    /// <summary>Назначает запись по умолчанию (bcdedit /default).</summary>
    Task<BcdChangeResult> SetDefaultEntryAsync(
        string identifier,
        CancellationToken cancellationToken = default);

    /// <summary>Включает или скрывает меню загрузки (displaybootmenu).</summary>
    Task<BcdChangeResult> SetBootMenuVisibilityAsync(
        bool visible,
        CancellationToken cancellationToken = default);

    /// <summary>Задаёт политику меню загрузки Standard/Legacy (bootmenupolicy).</summary>
    Task<BcdChangeResult> SetBootMenuPolicyAsync(
        BootMenuPolicy policy,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Читает записи UEFI NVRAM (bcdedit /enum firmware).
    /// На BIOS-системах возвращает пустой список — это не ошибка.
    /// </summary>
    Task<IReadOnlyList<BcdEntry>> GetFirmwareEntriesAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Создаёт запись, которая загружает winload с WIM-образа в памяти (ramdisk).
    /// Так установщик Windows запускается из ISO без загрузочного носителя.
    /// </summary>
    Task<BcdChangeResult> CreateWinPeEntryAsync(
        WinPeEntryRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Удаляет запись WinPE из BCD. Разрешено только для ramdisk-записей,
    /// чтобы нельзя было удалить обычный загрузчик системы.
    /// </summary>
    Task<BcdChangeResult> RemoveWinPeEntryAsync(
        string identifier,
        CancellationToken cancellationToken = default);
}
