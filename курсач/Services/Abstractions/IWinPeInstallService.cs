using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;

namespace OsBootManager.Services.Abstractions;

/// <summary>
/// Подготовка установки Windows без загрузочного носителя: копирование содержимого ISO
/// на локальный том и запись в BCD, которая грузит WinPE из образа в памяти (ramdisk).
/// </summary>
public interface IWinPeInstallService
{
    /// <summary>
    /// Проверяет, что образ является установочным образом Windows,
    /// и считает место, необходимое для его копии на диск.
    /// </summary>
    Task<WinPeImageInfo> InspectAsync(string isoPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Копирует образ на указанный том, готовит boot.wim к автозапуску установщика
    /// и добавляет запись в BCD. Перед изменением BCD создаётся обязательный экспорт.
    /// </summary>
    Task<BcdChangeResult> PrepareAsync(
        string isoPath,
        string driveLetter,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Удаляет запись WinPE из BCD и скопированные файлы установщика.
    /// Работает только с записями, созданными этим приложением.
    /// </summary>
    Task<BcdChangeResult> RemoveAsync(
        string identifier,
        string device,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
