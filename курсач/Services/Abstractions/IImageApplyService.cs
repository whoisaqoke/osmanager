using OsBootManager.Models.Bcd;
using OsBootManager.Models.Install;

namespace OsBootManager.Services.Abstractions;

/// <summary>
/// Режим «применить образ»: установка Windows на подготовленный пустой раздел
/// без запуска setup.exe. Образ распаковывается DISM, загрузочная запись создаётся bcdboot.
/// </summary>
public interface IImageApplyService
{
    /// <summary>
    /// Проверяет ISO, находит install.wim/install.esd и читает список редакций через DISM.
    /// Требует прав администратора: DISM не работает от имени обычного пользователя.
    /// </summary>
    Task<ImageApplyInspection> InspectAsync(string isoPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Распаковывает выбранную редакцию на пустой NTFS-раздел и создаёт запись
    /// в меню загрузки через bcdboot. Перед изменением BCD создаётся обязательный экспорт.
    /// Работающая Windows и её раздел не затрагиваются.
    /// </summary>
    Task<BcdChangeResult> ApplyAsync(
        string isoPath,
        string targetDriveLetter,
        int editionIndex,
        IProgress<InstallProgress>? progress = null,
        CancellationToken cancellationToken = default);
}
