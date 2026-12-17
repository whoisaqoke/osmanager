using OsBootManager.Models.Grub;

namespace OsBootManager.Services.Abstractions;

/// <summary>
/// Поиск загрузчиков GRUB/Linux на машине. Только чтение: ничего не изменяет.
/// </summary>
public interface IGrubDetectionService
{
    /// <summary>
    /// Ищет GRUB в записях UEFI NVRAM, в BCD и на EFI System Partition.
    /// Требует прав администратора; без них возвращает пояснение в <see cref="GrubScanResult.Note"/>.
    /// </summary>
    Task<GrubScanResult> ScanAsync(CancellationToken cancellationToken = default);
}
