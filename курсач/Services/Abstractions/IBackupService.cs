using OsBootManager.Models.Bcd;

namespace OsBootManager.Services.Abstractions;

/// <summary>
/// Каталог резервных копий BCD: список файлов, копирование, удаление.
/// Сами операции bcdedit выполняет <see cref="IBcdService"/>.
/// </summary>
public interface IBackupService
{
    /// <summary>Стандартный каталог резервных копий приложения.</summary>
    string BackupDirectory { get; }

    /// <summary>Возвращает копии из каталога, новые сверху.</summary>
    IReadOnlyList<BcdBackupFile> GetBackups();

    /// <summary>Копирует выбранную резервную копию в указанный файл.</summary>
    void SaveCopy(BcdBackupFile backup, string destinationPath);

    /// <summary>Удаляет файл резервной копии из стандартного каталога.</summary>
    void DeleteBackup(BcdBackupFile backup);

    /// <summary>Открывает каталог резервных копий в Проводнике.</summary>
    void OpenBackupFolder();
}
