using OsBootManager.Models.Grub;

namespace OsBootManager.Services.Abstractions;

/// <summary>
/// Чтение EFI System Partition. Отдельный компонент, чтобы логику поиска GRUB
/// можно было проверить без реального диска.
/// </summary>
public interface IEfiFileScanner
{
    /// <summary>EFI-загрузчики GRUB/shim во всех каталогах \EFI\*\.</summary>
    IReadOnlyList<EfiFile> ScanEfiFiles();

    /// <summary>Есть ли на каком-либо томе файл \grldr (признак BIOS-загрузчика GRUB).</summary>
    bool HasBiosGrub();
}
